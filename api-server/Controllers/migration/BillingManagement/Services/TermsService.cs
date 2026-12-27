using api_server.FleetManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.BillingManagement
{
	public enum TermsOutcome
	{
		Done,
		/// <summary>400 <c>ValidationFailed</c> with field errors.</summary>
		Invalid,
		/// <summary>404 <c>TermsNotFound</c>: no such version, or one the caller may not read.</summary>
		TermsNotFound,
		/// <summary>404 <c>FileNotFound</c>: the version is pasted text.</summary>
		FileNotFound,
		/// <summary>404 <c>FileMissing</c>: the version is listed but its file is gone.</summary>
		FileMissing,
		/// <summary>409 <c>VersionTaken</c>.</summary>
		VersionTaken,
		/// <summary>409 <c>TermsChanged</c>: the content no longer matches its SHA-256.</summary>
		TermsChanged,
		/// <summary>503 <c>FileStorageUnavailable</c>.</summary>
		FileStorageUnavailable,
	}

	public sealed record TermsResult<T>(TermsOutcome Outcome, T? Value = default, Dictionary<string, string[]>? Errors = null, string? Version = null)
	{
		public static TermsResult<T> Ok(T value) => new(TermsOutcome.Done, value);
		public static TermsResult<T> Fail(TermsOutcome outcome) => new(outcome);
		public static TermsResult<T> Invalid(Dictionary<string, string[]> errors) => new(TermsOutcome.Invalid, Errors: errors);
		public static TermsResult<T> Taken(string version) => new(TermsOutcome.VersionTaken, Version: version);
	}

	public sealed record TermsFile(byte[] Content, string Name);

	/// <summary>The terms a company's customers agree to. Versions are only added.</summary>
	public interface ITermsService
	{
		/// <summary>The company's versions, newest first, without their content.</summary>
		Task<List<TermsVersionRowDto>> ListAsync(int companyId, CancellationToken cancellationToken);
		Task<TermsResult<TermsVersionDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken);
		Task<TermsResult<TermsFile>> OpenFileAsync(int companyId, int id, CancellationToken cancellationToken);
		Task<TermsResult<TermsVersionRowDto>> AddTextAsync(int companyId, int userId, TermsTextCreateDto request, CancellationToken cancellationToken);
		Task<TermsResult<TermsVersionRowDto>> AddPdfAsync(int companyId, int userId, TermsPdfCreateRequest request, CancellationToken cancellationToken);
	}

	public sealed class TermsService : ITermsService
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): adding terms. The second key is the company id.</summary>
		private const int LockClass = 0x5445524D;

		public TermsService(IRepository repository, IIncidentFileStore store, TimeProvider time, ILogger<TermsService> logger)
		{
			mRepository = repository;
			mStore = store;
			mTime = time;
			mLogger = logger;
		}

		public Task<List<TermsVersionRowDto>> ListAsync(int companyId, CancellationToken cancellationToken) => RowsAsync(companyId, null, cancellationToken);

		public async Task<TermsResult<TermsVersionDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var row = await FindReadableAsync(companyId, id, cancellationToken);
			if (row == null) return TermsResult<TermsVersionDto>.Fail(TermsOutcome.TermsNotFound);
			// A PDF's content is read and checked by the file endpoint.
			if (row.SourceId == TermsSource.Text && TermsRules.Sha256(row.Text!) != row.Sha256) return TermsResult<TermsVersionDto>.Fail(Changed(row.Id));
			var seller = await mRepository.GetQueryable<Company>(c => c.Id == row.SellerCompanyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);
			return TermsResult<TermsVersionDto>.Ok(new TermsVersionDto
			{
				Id = row.Id, SellerName = seller ?? "", Title = row.Title, Version = row.Version, SourceId = row.SourceId, SizeBytes = row.SizeBytes,
				CreationDate = DateTime.SpecifyKind(row.CreationDate, DateTimeKind.Utc), Text = row.Text,
			});
		}

		public async Task<TermsResult<TermsFile>> OpenFileAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var row = await FindReadableAsync(companyId, id, cancellationToken);
			if (row == null) return TermsResult<TermsFile>.Fail(TermsOutcome.TermsNotFound);
			if (row.SourceId != TermsSource.Pdf) return TermsResult<TermsFile>.Fail(TermsOutcome.FileNotFound);
			if (!mStore.Available) return TermsResult<TermsFile>.Fail(TermsOutcome.FileStorageUnavailable);
			await using var stream = mStore.OpenRead(row.FileName!);
			if (stream == null) return TermsResult<TermsFile>.Fail(TermsOutcome.FileMissing);
			// The whole file is checked before the answer starts; one that grew is not read into memory.
			if (stream.Length != row.SizeBytes) return TermsResult<TermsFile>.Fail(Changed(row.Id));
			var content = new byte[stream.Length];
			await stream.ReadExactlyAsync(content, cancellationToken);
			if (TermsRules.Sha256(content) != row.Sha256) return TermsResult<TermsFile>.Fail(Changed(row.Id));
			return TermsResult<TermsFile>.Ok(new TermsFile(content, $"Terms-of-Sale_{row.Version}.pdf"));
		}

		public async Task<TermsResult<TermsVersionRowDto>> AddTextAsync(int companyId, int userId, TermsTextCreateDto request, CancellationToken cancellationToken)
		{
			var errors = TermsRules.Check(request.Title, request.Version, request.Note);
			var text = TermsRules.NormalizeText(request.Text);
			if (TermsRules.CheckText(text) is { } problem) errors["Text"] = [problem];
			if (errors.Count > 0) return TermsResult<TermsVersionRowDto>.Invalid(errors);
			var row = NewRow(companyId, userId, request.Title!, request.Version!, request.Note);
			row.SourceId = TermsSource.Text;
			row.Text = text;
			row.SizeBytes = System.Text.Encoding.UTF8.GetByteCount(text);
			row.Sha256 = TermsRules.Sha256(text);
			return await SaveAsync(row, cancellationToken);
		}

		public async Task<TermsResult<TermsVersionRowDto>> AddPdfAsync(int companyId, int userId, TermsPdfCreateRequest request, CancellationToken cancellationToken)
		{
			var errors = TermsRules.Check(request.Title, request.Version, request.Note);
			byte[]? content = null;
			if (request.File is not { Length: > 0 } file) errors["File"] = [TermsRules.NoFile];
			else if (file.Length > TermsLimits.MaxPdfBytes) errors["File"] = [TermsRules.TooLarge];
			else
			{
				using var memory = new MemoryStream();
				await file.CopyToAsync(memory, cancellationToken);
				content = memory.ToArray();
				// The first bytes say what it is; the sent name and type are never believed.
				if (IncidentFileTypes.Detect(content.AsSpan(0, Math.Min(content.Length, IncidentFileTypes.HeadLength)))?.Kind != db_model.FleetManagement.IncidentFileKind.Pdf)
					errors["File"] = [TermsRules.NotAPdf];
			}
			if (errors.Count > 0) return TermsResult<TermsVersionRowDto>.Invalid(errors);
			if (!mStore.Available) return TermsResult<TermsVersionRowDto>.Fail(TermsOutcome.FileStorageUnavailable);
			var row = NewRow(companyId, userId, request.Title!, request.Version!, request.Note);
			// Asked before the file is written, and again under the lock, which decides.
			if (await TakenAsync(companyId, row.Version, cancellationToken)) return TermsResult<TermsVersionRowDto>.Taken(row.Version);
			row.SourceId = TermsSource.Pdf;
			row.FileName = Guid.NewGuid().ToString("N") + ".pdf";
			row.SizeBytes = content!.Length;
			row.Sha256 = TermsRules.Sha256(content);
			// The file first, then the row: a row never points to a file that was not written.
			if (await mStore.WriteAsync(row.FileName, content, Stream.Null, TermsLimits.MaxPdfBytes, cancellationToken) == null)
				return TermsResult<TermsVersionRowDto>.Invalid(new() { ["File"] = [TermsRules.TooLarge] });
			return await SaveAsync(row, cancellationToken);
		}

		private BillingTermsVersion NewRow(int companyId, int userId, string title, string version, string? note) => new()
		{
			SellerCompanyId = companyId, Title = title.Trim(), Version = version.Trim(), Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
			CreatedByUserId = userId, CreationDate = mTime.GetUtcNow().UtcDateTime,
		};

		/// <summary>Inserts under the company's lock. A refused add deletes the file; when it is unknown whether the commit succeeded, the file is kept.</summary>
		private async Task<TermsResult<TermsVersionRowDto>> SaveAsync(BillingTermsVersion row, CancellationToken cancellationToken)
		{
			var keepFile = false;
			var commitStarted = false;
			var db = mRepository.DbContext;
			try
			{
				var taken = false;
				try
				{
					await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
					{
						db.ChangeTracker.Clear();
						await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
						await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {row.SellerCompanyId})", cancellationToken);
						// A run after a commit whose answer was lost must find its own row, not add a second one.
						if (commitStarted && await OwnIdAsync(row, cancellationToken) is var earlier && earlier != 0)
						{
							row.Id = earlier;
							return;
						}
						taken = await TakenAsync(row.SellerCompanyId, row.Version, cancellationToken);
						if (taken) return;
						row.Id = 0;
						mRepository.Create(row);
						await mRepository.SaveAsync(cancellationToken);
						// Not cancelled with the request: a commit that was sent may succeed although the call throws.
						commitStarted = true;
						await transaction.CommitAsync(CancellationToken.None);
					});
				}
				catch (DbUpdateException ex) when (!commitStarted && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "UX_bill_terms_version_version" })
				{
					taken = true;
				}
				catch (Exception e) when (commitStarted)
				{
					// Only a row that is certainly absent lets the file go: an unreachable file is better than a row without one.
					int id;
					try
					{
						db.ChangeTracker.Clear();
						id = await OwnIdAsync(row, CancellationToken.None);
					}
					catch (Exception check)
					{
						keepFile = true;
						mLogger.LogError(check, "Unknown whether a terms version of company {CompanyId} was saved; its file is kept", row.SellerCompanyId);
						throw;
					}
					if (id == 0) throw;
					mLogger.LogWarning(e, "Terms version {Id} was saved although saving reported an error", id);
					row.Id = id;
				}
				db.ChangeTracker.Clear();
				if (taken) return TermsResult<TermsVersionRowDto>.Taken(row.Version);
				keepFile = true;
				return TermsResult<TermsVersionRowDto>.Ok((await RowsAsync(row.SellerCompanyId, row.Id, cancellationToken)).Single());
			}
			finally
			{
				if (!keepFile) TryDelete(row);
			}
		}

		/// <summary>The one read rule: the version's seller, or the buyer of a quote linked to this version who may see that quote.</summary>
		private async Task<BillingTermsVersion?> FindReadableAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var quotes = mRepository.GetQueryable<BillingDocument>(d => d.BuyerCompanyId == companyId).Where(PurchaseRules.QuoteVisible);
			var links = mRepository.GetQueryable<BillingDocumentTerms>();
			return await mRepository.GetQueryable<BillingTermsVersion>(v => v.Id == id)
				.Where(v => v.SellerCompanyId == companyId || links.Any(l => l.TermsVersionId == v.Id && quotes.Any(q => q.Id == l.DocumentId)))
				.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
		}

		/// <summary>The company's versions (or the one), newest first; the content is not read.</summary>
		private async Task<List<TermsVersionRowDto>> RowsAsync(int companyId, int? id, CancellationToken cancellationToken)
		{
			var versions = mRepository.GetQueryable<BillingTermsVersion>(v => v.SellerCompanyId == companyId).AsNoTracking();
			var current = await versions.MaxAsync(v => (int?)v.Id, cancellationToken);
			if (id is { } one) versions = versions.Where(v => v.Id == one);
			var rows = await (from v in versions
							  join u0 in mRepository.GetQueryable<User>().AsNoTracking() on v.CreatedByUserId equals u0.Id into users
							  from u in users.DefaultIfEmpty()
							  orderby v.Id descending
							  select new { v.Id, v.Title, v.Version, v.Note, v.SourceId, v.SizeBytes, v.CreationDate, u.DisplayName, u.FirstName, u.LastName, u.UserName }).ToListAsync(cancellationToken);
			var versionIds = rows.Select(r => r.Id).ToList();
			var signed = await mRepository.GetQueryable<BillingQuoteSignature>(s => versionIds.Contains(s.TermsVersionId)).GroupBy(s => s.TermsVersionId).Select(g => new { g.Key, Count = g.Count() })
				.ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
			return rows.Select(r => new TermsVersionRowDto
			{
				Id = r.Id, Title = r.Title, Version = r.Version, Note = r.Note, SourceId = r.SourceId, SizeBytes = r.SizeBytes, CreationDate = DateTime.SpecifyKind(r.CreationDate, DateTimeKind.Utc),
				AuthorName = QuoteRules.PersonName(null, null, r.DisplayName, r.FirstName, r.LastName, r.UserName), IsCurrent = r.Id == current, OrdersSigned = signed.GetValueOrDefault(r.Id),
			}).ToList();
		}

		private Task<bool> TakenAsync(int companyId, string version, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<BillingTermsVersion>(v => v.SellerCompanyId == companyId && v.Version == version).AnyAsync(cancellationToken);

		private Task<int> OwnIdAsync(BillingTermsVersion row, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<BillingTermsVersion>(v => v.SellerCompanyId == row.SellerCompanyId && v.Version == row.Version && v.Sha256 == row.Sha256 && v.CreatedByUserId == row.CreatedByUserId)
				.AsNoTracking().Select(v => v.Id).SingleOrDefaultAsync(cancellationToken);

		/// <summary>The content is never logged.</summary>
		private TermsOutcome Changed(int id)
		{
			mLogger.LogError("Terms version {Id} no longer matches its SHA-256", id);
			return TermsOutcome.TermsChanged;
		}

		private void TryDelete(BillingTermsVersion row)
		{
			if (row.FileName == null) return;
			try
			{
				mStore.Delete(row.FileName);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				// The exception text holds the path, so only its type is logged.
				mLogger.LogError("Could not delete an unsaved terms file of company {CompanyId}: {Error}", row.SellerCompanyId, e.GetType().Name);
			}
		}

		private readonly IRepository mRepository;
		private readonly IIncidentFileStore mStore;
		private readonly TimeProvider mTime;
		private readonly ILogger<TermsService> mLogger;
	}
}
