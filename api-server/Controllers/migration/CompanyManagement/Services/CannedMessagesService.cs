using db_model.Companies;
using db_model.CompanyManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.CompanyManagement
{
	public interface ICannedMessagesService
	{
		/// <summary>The company's canned messages in creation order. Empty for the public company.</summary>
		Task<List<CannedMessageDto>> ListAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>NoCompany or CannedTitleTaken (field Title) on failure.</summary>
		Task<CompanyManagementResult<CannedMessageDto>> CreateAsync(int companyId, CannedMessageCreateDto request, CancellationToken cancellationToken);

		/// <summary>NoCompany, CannedMessageNotFound, CannedTitleTaken or CannedMessageChanged on failure. An empty body answers the unchanged row and writes nothing.</summary>
		Task<CompanyManagementResult<CannedMessageDto>> PatchAsync(int companyId, int id, CannedMessagePatchDto request, CancellationToken cancellationToken);

		/// <summary>NoCompany or CannedMessageNotFound (also a repeated delete).</summary>
		Task<CompanyManagementOutcome> DeleteAsync(int companyId, int id, CancellationToken cancellationToken);

		/// <summary>Adds the six suggested messages whose title the company lacks (case-insensitive), in one save; a second call adds none.</summary>
		Task<CompanyManagementResult<CannedMessageSuggestionsDto>> AddSuggestedAsync(int companyId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The company's canned messages. The unique title index (case-insensitive collation) is the rule: there is no pre-check query, the violation is mapped, so two
	/// parallel creates of one title give one row and one 409.
	/// </summary>
	public sealed class CannedMessagesService : ICannedMessagesService
	{
		public CannedMessagesService(IRepository repository, TimeProvider time)
		{
			mRepository = repository;
			mTime = time;
		}

		public async Task<List<CannedMessageDto>> ListAsync(int companyId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return [];
			var rows = await mRepository.GetQueryable<CannedMessage>(m => m.CompanyId == companyId).AsNoTracking().OrderBy(m => m.Id).ToListAsync(cancellationToken);
			return rows.Select(CannedMessageRules.ToDto).ToList();
		}

		public async Task<CompanyManagementResult<CannedMessageDto>> CreateAsync(int companyId, CannedMessageCreateDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return CompanyManagementResult<CannedMessageDto>.Fail(CompanyManagementOutcome.NoCompany);
			var row = new CannedMessage
			{
				CompanyId = companyId,
				Title = CompanyText.Normalize(request.Title)!,
				Message = CompanyText.Normalize(request.Message)!,
				CreationDate = mTime.GetUtcNow().UtcDateTime,
			};
			mRepository.Create(row);
			var failed = await TrySaveAsync(cancellationToken);
			return failed == null ? CompanyManagementResult<CannedMessageDto>.Ok(CannedMessageRules.ToDto(row)) : CompanyManagementResult<CannedMessageDto>.Fail(failed.Value);
		}

		public async Task<CompanyManagementResult<CannedMessageDto>> PatchAsync(int companyId, int id, CannedMessagePatchDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return CompanyManagementResult<CannedMessageDto>.Fail(CompanyManagementOutcome.NoCompany);
			var row = await mRepository.GetQueryable<CannedMessage>(m => m.Id == id && m.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return CompanyManagementResult<CannedMessageDto>.Fail(CompanyManagementOutcome.CannedMessageNotFound);

			// A value equal to the stored one is not a change, so EF issues no UPDATE (nothing is written for an empty or no-op body).
			if (request.Title.IsSet) row.Title = CompanyText.Normalize(request.Title.Value)!;
			if (request.Message.IsSet) row.Message = CompanyText.Normalize(request.Message.Value)!;
			var failed = await TrySaveAsync(cancellationToken);
			return failed == null ? CompanyManagementResult<CannedMessageDto>.Ok(CannedMessageRules.ToDto(row)) : CompanyManagementResult<CannedMessageDto>.Fail(failed.Value);
		}

		public async Task<CompanyManagementOutcome> DeleteAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return CompanyManagementOutcome.NoCompany;
			var deleted = await mRepository.GetQueryable<CannedMessage>(m => m.Id == id && m.CompanyId == companyId).ExecuteDeleteAsync(cancellationToken);
			return deleted == 0 ? CompanyManagementOutcome.CannedMessageNotFound : CompanyManagementOutcome.Done;
		}

		public async Task<CompanyManagementResult<CannedMessageSuggestionsDto>> AddSuggestedAsync(int companyId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return CompanyManagementResult<CannedMessageSuggestionsDto>.Fail(CompanyManagementOutcome.NoCompany);
			var db = mRepository.DbContext;
			var added = 0;
			// A parallel call can win the unique index for the same title: then re-read and add what is still missing (once more), so the caller never sees a conflict.
			for (var attempt = 0; attempt < 2; attempt++)
			{
				var titles = await mRepository.GetQueryable<CannedMessage>(m => m.CompanyId == companyId).AsNoTracking().Select(m => m.Title).ToListAsync(cancellationToken);
				var have = new HashSet<string>(titles, StringComparer.OrdinalIgnoreCase);
				var now = mTime.GetUtcNow().UtcDateTime;
				var missing = CannedMessageRules.Defaults.Where(d => !have.Contains(d.Title)).ToList();
				foreach (var d in missing)
					mRepository.Create(new CannedMessage { CompanyId = companyId, Title = d.Title, Message = d.Message, CreationDate = now });
				if (missing.Count == 0) { added = 0; break; }
				try
				{
					await mRepository.SaveAsync(cancellationToken);
					added = missing.Count;
					break;
				}
				catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && CannedMessageRules.MapConstraint(pg) == CompanyManagementOutcome.CannedTitleTaken)
				{
					db.ChangeTracker.Clear();
					added = 0;
				}
			}
			var items = await ListAsync(companyId, cancellationToken);
			return CompanyManagementResult<CannedMessageSuggestionsDto>.Ok(new CannedMessageSuggestionsDto { Added = added, Items = items });
		}

		/// <summary>Saves; null when it worked, otherwise the outcome of a concurrent change or a violated constraint. The tracker is cleared on failure.</summary>
		private async Task<CompanyManagementOutcome?> TrySaveAsync(CancellationToken cancellationToken)
		{
			try
			{
				await mRepository.SaveAsync(cancellationToken);
				return null;
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return CompanyManagementOutcome.CannedMessageChanged;
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && CannedMessageRules.MapConstraint(pg) is { } mapped)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return mapped;
			}
		}

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
	}
}
