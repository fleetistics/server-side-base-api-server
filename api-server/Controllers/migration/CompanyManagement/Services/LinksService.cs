using db_model.Companies;
using db_model.CompanyManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanyManagement
{
	public interface ILinksService
	{
		/// <summary>The company's links, newest first. Empty for the public company.</summary>
		Task<List<LinkDto>> ListAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>NoCompany on failure.</summary>
		Task<CompanyManagementResult<LinkDto>> CreateAsync(int companyId, LinkCreateDto request, CancellationToken cancellationToken);

		/// <summary>NoCompany, LinkNotFound or LinkChanged on failure. An empty body answers the unchanged row and writes nothing.</summary>
		Task<CompanyManagementResult<LinkDto>> PatchAsync(int companyId, int id, LinkPatchDto request, CancellationToken cancellationToken);

		/// <summary>NoCompany or LinkNotFound (also a repeated delete).</summary>
		Task<CompanyManagementOutcome> DeleteAsync(int companyId, int id, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The company's links. They are stored and listed only: an expired link (ExpirationDate before the company's today, decided in the portal) is not disabled, hidden or deleted,
	/// and nothing runs outside a request. A past date is accepted. There is no uniqueness, so a repeated create makes a second row.
	/// </summary>
	public sealed class LinksService : ILinksService
	{
		public LinksService(IRepository repository, TimeProvider time)
		{
			mRepository = repository;
			mTime = time;
		}

		public async Task<List<LinkDto>> ListAsync(int companyId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return [];
			var rows = await mRepository.GetQueryable<Link>(l => l.CompanyId == companyId).AsNoTracking().OrderByDescending(l => l.Id).ToListAsync(cancellationToken);
			return rows.Select(LinkRules.ToDto).ToList();
		}

		public async Task<CompanyManagementResult<LinkDto>> CreateAsync(int companyId, LinkCreateDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return CompanyManagementResult<LinkDto>.Fail(CompanyManagementOutcome.NoCompany);
			var row = new Link
			{
				CompanyId = companyId,
				Name = CompanyText.Normalize(request.Name)!,
				Url = CompanyText.Normalize(request.Url)!,
				Description = CompanyText.NormalizeOptional(request.Description),
				ExpirationDate = request.ExpirationDate,
				CreationDate = mTime.GetUtcNow().UtcDateTime,
			};
			mRepository.Create(row);
			await mRepository.SaveAsync(cancellationToken);
			return CompanyManagementResult<LinkDto>.Ok(LinkRules.ToDto(row));
		}

		public async Task<CompanyManagementResult<LinkDto>> PatchAsync(int companyId, int id, LinkPatchDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return CompanyManagementResult<LinkDto>.Fail(CompanyManagementOutcome.NoCompany);
			var row = await mRepository.GetQueryable<Link>(l => l.Id == id && l.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return CompanyManagementResult<LinkDto>.Fail(CompanyManagementOutcome.LinkNotFound);

			// A value equal to the stored one is not a change, so EF issues no UPDATE (nothing is written for an empty or no-op body).
			if (request.Name.IsSet) row.Name = CompanyText.Normalize(request.Name.Value)!;
			if (request.Url.IsSet) row.Url = CompanyText.Normalize(request.Url.Value)!;
			if (request.Description.IsSet) row.Description = CompanyText.NormalizeOptional(request.Description.Value);
			if (request.ExpirationDate.IsSet) row.ExpirationDate = request.ExpirationDate.Value;
			try
			{
				await mRepository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return CompanyManagementResult<LinkDto>.Fail(CompanyManagementOutcome.LinkChanged);
			}
			return CompanyManagementResult<LinkDto>.Ok(LinkRules.ToDto(row));
		}

		public async Task<CompanyManagementOutcome> DeleteAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return CompanyManagementOutcome.NoCompany;
			var deleted = await mRepository.GetQueryable<Link>(l => l.Id == id && l.CompanyId == companyId).ExecuteDeleteAsync(cancellationToken);
			return deleted == 0 ? CompanyManagementOutcome.LinkNotFound : CompanyManagementOutcome.Done;
		}

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
	}
}
