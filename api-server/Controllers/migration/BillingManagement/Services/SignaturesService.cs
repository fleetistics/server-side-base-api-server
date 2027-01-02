using api_server.CompanySettings;
using db_model.CompanySettings;
using api_server.FleetManagement;
using api_server.Inventory;
using api_server.Training;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.notifications_service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public enum SignatureOutcome
	{
		Done, Invalid, DocumentNotFound, FileMissing, FileChanged, ContentChanged, DocumentSigned, DocumentDeclined, DocumentWithdrawn, DocumentClosed, NotSigner, SignerUnavailable,
		NotOpened, ConsentChanged, ReminderTooSoon, NotSigned, FileStorageUnavailable, EmailNotAvailable,
	}

	public sealed record SignatureResult<T>(SignatureOutcome Outcome, T? Value = default, Dictionary<string, string[]>? Errors = null, string? Message = null)
	{
		public static SignatureResult<T> Ok(T value) => new(SignatureOutcome.Done, value);
		public static SignatureResult<T> Fail(SignatureOutcome outcome, string? message = null) => new(outcome, Message: message);
		public static SignatureResult<T> Invalid(Dictionary<string, string[]> errors) => new(SignatureOutcome.Invalid, Errors: errors);
	}

	public sealed record SignatureFile(byte[] Content, string Name);

	/// <summary>What was signed and by whom; the properties are stored in the order they are declared, and the SHA-256 is over that text.</summary>
	public sealed record SignatureContent(string Number, string Name, string Type, string? Note, string SenderCompany, string SenderName, string SignerCompany, DateTime SentAt, DateTime OpenedAt,
		string FileSha256, long SizeBytes, string ConsentText, string SignerName, string UserName, DateTime SignedAt, string? IpAddress);

	public interface ISignaturesService
	{
		Task<List<SignatureSignerDto>> SignersAsync(int companyId, int userId, string? search, CancellationToken cancellationToken);
		Task<SignatureResult<SignatureSentDto>> SendAsync(int companyId, int userId, SignatureSendRequest request, string? portalUrl, CancellationToken cancellationToken);
		Task<SignatureResult<SignatureListDto>> ListAsync(int companyId, int userId, SignatureQuery query, CancellationToken cancellationToken);
		Task<SignatureResult<SignatureDetailDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<SignatureResult<SignatureFile>> OpenFileAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<SignatureResult<SignatureDetailDto>> SignAsync(int companyId, int userId, int id, SignatureSignDto request, string? ipAddress, string? portalUrl, CancellationToken cancellationToken);
		Task<SignatureResult<SignatureDetailDto>> DeclineAsync(int companyId, int userId, int id, SignatureDeclineDto request, string? portalUrl, CancellationToken cancellationToken);
		Task<SignatureResult<SignatureDetailDto>> WithdrawAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<SignatureResult<SignatureDetailDto>> RemindAsync(int companyId, int userId, int id, string? portalUrl, CancellationToken cancellationToken);
		Task<SignatureResult<SignatureRecordDto>> RecordAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Documents sent for signature. The sender's company reads every document it sent; the named signer reads theirs while working in the company named on it. Open, sign, decline,
	/// withdraw and remind lock the document row and check the state again, so one answer wins. A file or a note is never logged.
	/// </summary>
	public sealed class SignaturesService : ISignaturesService
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): numbering a company's documents. The second key is the company id.</summary>
		private const int LockClass = 0x45534947;
		private const int PageSize = 25;
		private const int MaxPage = 10000;
		private const int MaxSigners = 50;
		private static readonly TimeSpan ReminderPause = TimeSpan.FromHours(24);
		private static readonly string[] TypeNames = ["Contract", "Addendum", "DQF", "Finance", "Legal", "Operations"];

		public SignaturesService(IRepository repository, IIncidentFileStore store, INotificationSender sender, TimeProvider time, ILogger<SignaturesService> logger)
		{
			mRepository = repository;
			mStore = store;
			mSender = sender;
			mTime = time;
			mLogger = logger;
		}

		// ---------------------------------------------------------------- signers

		public async Task<List<SignatureSignerDto>> SignersAsync(int companyId, int userId, string? search, CancellationToken cancellationToken)
		{
			var members = await TrainingMembers.ListAsync(mRepository, companyId, cancellationToken);
			var memberIds = members.Select(m => m.UserId).ToList();
			var active = (await mRepository.GetQueryable<User>(u => memberIds.Contains(u.Id) && u.StatusId == UserStatus.Active).AsNoTracking().Select(u => u.Id).ToListAsync(cancellationToken)).ToHashSet();
			var found = members.Where(m => active.Contains(m.UserId))
				.Select(m => new SignatureSignerDto { UserId = m.UserId, CompanyId = companyId, Name = m.Name.Length > 0 ? m.Name : m.Email ?? "", Detail = m.Role, IsOwnCompany = true });
			var contacts = await ContactsAsync(companyId, userId, null, null, cancellationToken);
			var all = found.Concat(contacts.Select(c => new SignatureSignerDto { UserId = c.UserId, CompanyId = c.CompanyId, Name = c.Name, Detail = c.CompanyName }));
			var term = search?.Trim();
			if (!string.IsNullOrEmpty(term)) all = all.Where(s => s.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || s.Detail.Contains(term, StringComparison.OrdinalIgnoreCase));
			return all.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.UserId).ThenBy(s => s.CompanyId).Take(MaxSigners).ToList();
		}

		private sealed record Signer(int UserId, int CompanyId, string Name, string? Role, string CompanyName);

		/// <summary>The people of other companies the caller may ask: a visible contact of an account of the caller's company who is an active member of that account.</summary>
		private async Task<List<Signer>> ContactsAsync(int companyId, int userId, int? signerUserId, int? signerCompanyId, CancellationToken cancellationToken)
		{
			var links = mRepository.GetQueryable<CompanyUserContact>(l => l.OwnerCompanyId == companyId && (l.OwnerUserId == null || l.OwnerUserId == userId) && l.ContactCompanyId != companyId).AsNoTracking();
			if (signerUserId is { } person) links = links.Where(l => l.ContactUserId == person && l.ContactCompanyId == signerCompanyId);
			var accounts = mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId);
			var members = mRepository.GetQueryable<User2Company>(m => m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany);
			var rows = await (from l in links
							  join a in accounts on l.ContactCompanyId equals (int?)a.CompanyId
							  join m in members on new { UserId = l.ContactUserId, a.CompanyId } equals new { m.UserId, m.CompanyId }
							  join u in mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active) on l.ContactUserId equals u.Id
							  join c in mRepository.GetQueryable<Company>() on a.CompanyId equals c.Id
							  select new { u.Id, a.CompanyId, CompanyName = c.Name, u.DisplayName, u.FirstName, u.LastName, u.UserName }).Distinct().ToListAsync(cancellationToken);
			return rows.Select(r => new Signer(r.Id, r.CompanyId, QuoteRules.PersonName(null, null, r.DisplayName, r.FirstName, r.LastName, r.UserName), null, r.CompanyName ?? "")).ToList();
		}

		private async Task<Signer?> FindSignerAsync(int companyId, int userId, int signerUserId, int signerCompanyId, CancellationToken cancellationToken)
		{
			if (signerCompanyId != companyId) return (await ContactsAsync(companyId, userId, signerUserId, signerCompanyId, cancellationToken)).FirstOrDefault();
			var member = (await TrainingMembers.ListAsync(mRepository, companyId, cancellationToken)).FirstOrDefault(m => m.UserId == signerUserId);
			if (member == null || !await mRepository.GetQueryable<User>(u => u.Id == signerUserId && u.StatusId == UserStatus.Active).AnyAsync(cancellationToken)) return null;
			return new Signer(member.UserId, companyId, member.Name.Length > 0 ? member.Name : member.Email ?? "", member.Role, "");
		}

		/// <summary>An active user who is still a member of the company.</summary>
		private Task<bool> ActiveMemberAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			var members = mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany));
			return mRepository.GetQueryable<User>(u => u.Id == userId && u.StatusId == UserStatus.Active && members.Any(m => m.UserId == u.Id)).AnyAsync(cancellationToken);
		}

		// ---------------------------------------------------------------- send

		public async Task<SignatureResult<SignatureSentDto>> SendAsync(int companyId, int userId, SignatureSendRequest request, string? portalUrl, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var name = IncidentRules.Line(request.Name);
			var note = QuoteRules.Normalize(request.Note);
			if (name == null) errors["Name"] = ["Enter a name."];
			else if (name.Length > SignatureLimits.Name) errors["Name"] = [$"Use at most {SignatureLimits.Name} characters."];
			if (request.TypeId < SignatureLimits.FirstType || request.TypeId > SignatureLimits.LastType) errors["TypeId"] = ["Choose a type."];
			if (note?.Length > SignatureLimits.Note) errors["Note"] = [$"Use at most {SignatureLimits.Note} characters."];
			byte[]? content = null;
			if (request.File is not { Length: > 0 } file) errors["File"] = ["Choose a PDF file."];
			else if (file.Length > SignatureLimits.MaxPdfBytes) errors["File"] = ["The file is larger than 10 MB."];
			else
			{
				using var memory = new MemoryStream();
				await file.CopyToAsync(memory, cancellationToken);
				content = memory.ToArray();
				// The first bytes say what it is; the sent name and type are never believed.
				if (IncidentFileTypes.Detect(content.AsSpan(0, Math.Min(content.Length, IncidentFileTypes.HeadLength)))?.Kind != db_model.FleetManagement.IncidentFileKind.Pdf)
					errors["File"] = ["The file is not a PDF."];
			}
			var signer = await FindSignerAsync(companyId, userId, request.SignerUserId, request.SignerCompanyId, cancellationToken);
			if (signer == null) errors["SignerUserId"] = ["Choose a person who can sign."];
			if (errors.Count > 0) return SignatureResult<SignatureSentDto>.Invalid(errors);
			if (!mStore.Available) return SignatureResult<SignatureSentDto>.Fail(SignatureOutcome.FileStorageUnavailable);

			var row = new BillingSignatureDocument
			{
				CompanyId = companyId, Name = name!, TypeId = request.TypeId, Note = note, SignerUserId = signer!.UserId, SignerCompanyId = signer.CompanyId,
				SignerName = InvoiceRules.Cut(signer.Name, SignatureLimits.SignerName) ?? "", SignerRole = InvoiceRules.Cut(signer.Role, SignatureLimits.SignerRole),
				FileName = Guid.NewGuid().ToString("N") + ".pdf", SizeBytes = content!.Length, Sha256 = TermsRules.Sha256(content), StatusId = SignatureStatus.Awaiting,
				SentByUserId = userId, SentAt = mTime.GetUtcNow().UtcDateTime,
			};
			// The file first, then the row: a row never points to a file that was not written.
			if (await mStore.WriteAsync(row.FileName, content, Stream.Null, SignatureLimits.MaxPdfBytes, cancellationToken) == null)
				return SignatureResult<SignatureSentDto>.Invalid(new() { ["File"] = ["The file is larger than 10 MB."] });
			var emailed = await SaveNewAsync(row, userId, portalUrl, cancellationToken);
			return SignatureResult<SignatureSentDto>.Ok(new SignatureSentDto { Id = row.Id, Number = Code(row.Number), EmailSent = emailed });
		}

		/// <summary>Numbers and inserts under the company's lock, with the signer's email. The file is removed only when the row is certainly absent.</summary>
		private async Task<bool> SaveNewAsync(BillingSignatureDocument row, int userId, string? portalUrl, CancellationToken cancellationToken)
		{
			var keepFile = false;
			var commitStarted = false;
			var emailed = false;
			var db = mRepository.DbContext;
			try
			{
				try
				{
					await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
					{
						db.ChangeTracker.Clear();
						await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
						await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {row.CompanyId})", cancellationToken);
						// A run after a commit whose answer was lost must find its own row, not add a second one.
						if (commitStarted && await OwnRowAsync(row, cancellationToken) is { } earlier)
						{
							(row.Id, row.Number) = (earlier.Id, earlier.Number);
							return;
						}
						row.Id = 0;
						row.Number = 1 + (await mRepository.GetQueryable<BillingSignatureDocument>(d => d.CompanyId == row.CompanyId).MaxAsync(d => (int?)d.Number, cancellationToken) ?? 0);
						mRepository.Create(row);
						await mRepository.SaveAsync(cancellationToken);
						// The link needs the id, so the email is a second save of the same transaction.
						emailed = await EmailSignerAsync(row, userId, false, portalUrl, cancellationToken);
						if (emailed) await mRepository.SaveAsync(cancellationToken);
						// Not cancelled with the request: a commit that was sent may succeed although the call throws.
						commitStarted = true;
						await transaction.CommitAsync(CancellationToken.None);
					});
				}
				catch (Exception e) when (commitStarted)
				{
					(int Id, int Number)? own;
					try
					{
						db.ChangeTracker.Clear();
						own = await OwnRowAsync(row, CancellationToken.None);
					}
					catch (Exception check)
					{
						keepFile = true;
						mLogger.LogError(check, "Unknown whether a signature document of company {CompanyId} was saved; its file is kept", row.CompanyId);
						throw;
					}
					if (own is not { } saved) throw;
					mLogger.LogWarning(e, "Signature document {Id} was saved although saving reported an error", saved.Id);
					(row.Id, row.Number) = (saved.Id, saved.Number);
				}
				db.ChangeTracker.Clear();
				keepFile = true;
				return emailed;
			}
			finally
			{
				if (!keepFile) TryDelete(row);
			}
		}

		private async Task<(int Id, int Number)?> OwnRowAsync(BillingSignatureDocument row, CancellationToken cancellationToken)
		{
			var own = await mRepository.GetQueryable<BillingSignatureDocument>(d => d.CompanyId == row.CompanyId && d.FileName == row.FileName).AsNoTracking().Select(d => new { d.Id, d.Number }).FirstOrDefaultAsync(cancellationToken);
			return own == null ? null : (own.Id, own.Number);
		}

		private void TryDelete(BillingSignatureDocument row)
		{
			try
			{
				mStore.Delete(row.FileName);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				// The exception text holds the path, so only its type is logged.
				mLogger.LogError("Could not delete an unsaved signature file of company {CompanyId}: {Error}", row.CompanyId, e.GetType().Name);
			}
		}

		// ---------------------------------------------------------------- list

		private sealed record Key(DateTime Date, bool IsQuote, int Id);

		public async Task<SignatureResult<SignatureListDto>> ListAsync(int companyId, int userId, SignatureQuery query, CancellationToken cancellationToken)
		{
			var status = string.IsNullOrEmpty(query.Status) ? "all" : query.Status;
			if (status is not ("all" or "pending" or "signed" or "declined")) return SignatureResult<SignatureListDto>.Invalid(new() { ["Status"] = ["Status must be all, pending, signed or declined."] });
			if (query.Page is < 1 or > MaxPage) return SignatureResult<SignatureListDto>.Invalid(new() { ["Page"] = [$"Page must be between 1 and {MaxPage}."] });

			var documents = mRepository.GetQueryable<BillingSignatureDocument>(d => d.CompanyId == companyId || (d.SignerUserId == userId && d.SignerCompanyId == companyId)).AsNoTracking();
			var signatures = mRepository.GetQueryable<BillingQuoteSignature>().AsNoTracking();
			var billing = mRepository.GetQueryable<BillingDocument>().AsNoTracking();
			var bought = billing.Where(d => d.BuyerCompanyId == companyId).Where(PurchaseRules.QuoteVisible);
			var quotes = from s in signatures
						 join d in billing on s.DocumentId equals d.Id
						 where d.SellerCompanyId == companyId || bought.Any(b => b.Id == d.Id)
						 select new { s.DocumentId, s.SignedAt, s.SignerName, d.Number, d.SellerCompanyId, d.BuyerCompanyId };

			var counts = await documents.GroupBy(d => d.StatusId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
			var quoteCount = await quotes.CountAsync(cancellationToken);
			var total = counts.Values.Sum() + quoteCount;
			var pending = counts.GetValueOrDefault(SignatureStatus.Awaiting) + counts.GetValueOrDefault(SignatureStatus.Viewed);
			var signed = counts.GetValueOrDefault(SignatureStatus.Signed) + quoteCount;
			var declined = counts.GetValueOrDefault(SignatureStatus.Declined);

			var matching = status switch
			{
				"pending" => documents.Where(d => d.StatusId == SignatureStatus.Awaiting || d.StatusId == SignatureStatus.Viewed),
				"signed" => documents.Where(d => d.StatusId == SignatureStatus.Signed),
				"declined" => documents.Where(d => d.StatusId == SignatureStatus.Declined),
				_ => documents,
			};
			var withQuotes = status is "all" or "signed";
			// Two sources in one page: the newest keys of each up to the page's end, merged here.
			var take = query.Page * PageSize;
			var keys = (await matching.OrderByDescending(d => d.SentAt).ThenByDescending(d => d.Id).Take(take).Select(d => new { d.SentAt, d.Id }).ToListAsync(cancellationToken))
				.Select(d => new Key(d.SentAt, false, d.Id)).ToList();
			if (withQuotes)
				keys.AddRange((await quotes.OrderByDescending(q => q.SignedAt).ThenByDescending(q => q.DocumentId).Take(take).Select(q => new { q.SignedAt, q.DocumentId }).ToListAsync(cancellationToken))
					.Select(q => new Key(q.SignedAt, true, q.DocumentId)));
			var page = keys.OrderByDescending(k => k.Date).ThenBy(k => k.IsQuote).ThenByDescending(k => k.Id).Skip((query.Page - 1) * PageSize).Take(PageSize).ToList();

			var documentIds = page.Where(k => !k.IsQuote).Select(k => k.Id).ToList();
			var quoteIds = page.Where(k => k.IsQuote).Select(k => k.Id).ToList();
			var rows = documentIds.Count == 0 ? [] : await documents.Where(d => documentIds.Contains(d.Id)).ToListAsync(cancellationToken);
			var quoteRows = quoteIds.Count == 0 ? [] : await quotes.Where(q => quoteIds.Contains(q.DocumentId)).ToListAsync(cancellationToken);
			var documentSignedAt = documentIds.Count == 0 ? [] : await mRepository.GetQueryable<BillingDocumentSignature>(s => documentIds.Contains(s.DocumentId)).AsNoTracking()
				.ToDictionaryAsync(s => s.DocumentId, s => s.SignedAt, cancellationToken);
			var companyNames = await CompanyNamesAsync(rows.Where(r => r.SignerRole == null).Select(r => r.SignerCompanyId).Concat(quoteRows.Select(q => q.BuyerCompanyId)), cancellationToken);

			var now = mTime.GetUtcNow().UtcDateTime;
			var items = new List<SignatureRowDto>();
			foreach (var key in page)
			{
				if (key.IsQuote)
				{
					var q = quoteRows.First(r => r.DocumentId == key.Id);
					items.Add(new SignatureRowDto
					{
						Kind = "quote", Id = q.DocumentId, Number = q.Number, Name = $"Quote {q.Number}", SignerName = q.SignerName, SignerDetail = companyNames.GetValueOrDefault(q.BuyerCompanyId) ?? "",
						SentAt = Utc(q.SignedAt), SignedAt = Utc(q.SignedAt), StatusId = SignatureStatus.Signed, QuoteSide = q.SellerCompanyId == companyId ? "seller" : "buyer",
					});
					continue;
				}
				var d = rows.First(r => r.Id == key.Id);
				var rights = RightsOf(d, companyId, userId);
				items.Add(new SignatureRowDto
				{
					Kind = "document", Id = d.Id, Number = Code(d.Number), Name = d.Name, TypeId = d.TypeId, SignerName = d.SignerName,
					SignerDetail = d.SignerRole ?? companyNames.GetValueOrDefault(d.SignerCompanyId) ?? "", SentAt = Utc(d.SentAt),
					SignedAt = documentSignedAt.TryGetValue(d.Id, out var at) ? Utc(at) : null, StatusId = d.StatusId,
					CanSign = rights.CanSign, CanRemind = rights.CanRemind && !(d.LastReminderAt + ReminderPause > now), CanWithdraw = rights.CanWithdraw, CanOpenFile = rights.CanOpenFile, CanOpenRecord = rights.CanOpenRecord,
				});
			}

			return SignatureResult<SignatureListDto>.Ok(new SignatureListDto
			{
				Items = items, PageSize = PageSize, Total = total, Pending = pending, Signed = signed, Declined = declined,
				TotalMatching = status switch { "pending" => pending, "signed" => signed, "declined" => declined, _ => total },
			});
		}

		// ---------------------------------------------------------------- read

		private sealed record Rights(bool IsSigner, bool CanSign, bool CanRemind, bool CanWithdraw, bool CanOpenFile, bool CanOpenRecord);

		private static bool IsOpen(short statusId) => statusId is SignatureStatus.Awaiting or SignatureStatus.Viewed;

		/// <summary>The signer of a declined or withdrawn document no longer opens the file; the sender's company opens it in every state.</summary>
		private static Rights RightsOf(BillingSignatureDocument d, int companyId, int userId)
		{
			var sender = d.CompanyId == companyId;
			var signer = d.SignerUserId == userId && d.SignerCompanyId == companyId;
			var open = IsOpen(d.StatusId);
			return new Rights(signer, signer && open, sender && open, sender && open,
				sender || (signer && d.StatusId is not (SignatureStatus.Declined or SignatureStatus.Withdrawn)), d.StatusId == SignatureStatus.Signed);
		}

		/// <summary>The document, when the caller may see it.</summary>
		private Task<BillingSignatureDocument?> FindAsync(int companyId, int userId, int id, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<BillingSignatureDocument>(d => d.Id == id && (d.CompanyId == companyId || (d.SignerUserId == userId && d.SignerCompanyId == companyId)))
				.AsNoTracking().FirstOrDefaultAsync(cancellationToken);

		public async Task<SignatureResult<SignatureDetailDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var d = await FindAsync(companyId, userId, id, cancellationToken);
			if (d == null) return SignatureResult<SignatureDetailDto>.Fail(SignatureOutcome.DocumentNotFound);
			var names = await CompanyNamesAsync([d.CompanyId, d.SignerCompanyId], cancellationToken);
			var sender = names.GetValueOrDefault(d.CompanyId) ?? "";
			var rights = RightsOf(d, companyId, userId);
			var now = mTime.GetUtcNow().UtcDateTime;
			var next = d.LastReminderAt is { } last && last + ReminderPause > now ? Utc(last + ReminderPause) : (DateTime?)null;
			return SignatureResult<SignatureDetailDto>.Ok(new SignatureDetailDto
			{
				Id = d.Id, Number = Code(d.Number), Name = d.Name, TypeId = d.TypeId, Note = d.Note, StatusId = d.StatusId, SenderCompany = sender,
				SenderName = await UserNameAsync(d.SentByUserId, cancellationToken), SignerName = d.SignerName, SignerDetail = d.SignerRole ?? names.GetValueOrDefault(d.SignerCompanyId) ?? "",
				SizeBytes = d.SizeBytes, SentAt = Utc(d.SentAt), OpenedAt = Utc(d.OpenedAt), ClosedAt = Utc(d.ClosedAt), DeclineReason = d.CloseReason,
				LastReminderAt = Utc(d.LastReminderAt), NextReminderAt = next, IsSigner = rights.IsSigner, CanSign = rights.CanSign, CanRemind = rights.CanRemind, CanWithdraw = rights.CanWithdraw,
				CanOpenFile = rights.CanOpenFile, CanOpenRecord = rights.CanOpenRecord, ConsentText = rights.CanSign ? ConsentText(d, sender) : null,
			});
		}

		/// <summary>The one consent text; the client shows it and sends it back.</summary>
		private static string ConsentText(BillingSignatureDocument d, string sender) =>
			$"I agree to sign \"{d.Name}\" ({Code(d.Number)}) from {IncidentRules.Line(sender)} electronically. Signing it electronically has the same effect as signing it by hand.";

		private static SignatureOutcome Closed(short statusId) => statusId switch
		{
			SignatureStatus.Signed => SignatureOutcome.DocumentSigned,
			SignatureStatus.Declined => SignatureOutcome.DocumentDeclined,
			_ => SignatureOutcome.DocumentWithdrawn,
		};

		/// <summary>The stored file, checked against its SHA-256 before anything is done with it.</summary>
		private async Task<(SignatureOutcome Outcome, byte[] Content)> ReadFileAsync(BillingSignatureDocument d, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return (SignatureOutcome.FileStorageUnavailable, []);
			await using var stream = mStore.OpenRead(d.FileName);
			if (stream == null) return (SignatureOutcome.FileMissing, []);
			// One that grew is not read into memory.
			if (stream.Length == d.SizeBytes)
			{
				var content = new byte[stream.Length];
				await stream.ReadExactlyAsync(content, cancellationToken);
				if (TermsRules.Sha256(content) == d.Sha256) return (SignatureOutcome.Done, content);
			}
			mLogger.LogError("Signature document {Id} no longer matches its SHA-256", d.Id);
			return (SignatureOutcome.FileChanged, []);
		}

		public async Task<SignatureResult<SignatureFile>> OpenFileAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var d = await FindAsync(companyId, userId, id, cancellationToken);
			if (d == null) return SignatureResult<SignatureFile>.Fail(SignatureOutcome.DocumentNotFound);
			var (outcome, content) = await ReadFileAsync(d, cancellationToken);
			if (outcome != SignatureOutcome.Done) return SignatureResult<SignatureFile>.Fail(outcome);

			// The signer's view is decided under the lock: a withdrawal that came first wins, and the first view is recorded here and only here.
			var rights = RightsOf(d, companyId, userId);
			if (rights.IsSigner && (d.CompanyId != companyId || d.StatusId == SignatureStatus.Awaiting))
			{
				string? closed = null;
				var result = await RunAsync(async () =>
				{
					var row = await LockAsync(companyId, userId, id, cancellationToken);
					if (row == null) return SignatureOutcome.DocumentNotFound;
					if (!RightsOf(row, companyId, userId).CanOpenFile)
					{
						closed = row.StatusId == SignatureStatus.Declined ? "This document was declined." : "This document was withdrawn.";
						return SignatureOutcome.DocumentClosed;
					}
					if (row.StatusId != SignatureStatus.Awaiting) return SignatureOutcome.Done;
					row.StatusId = SignatureStatus.Viewed;
					row.OpenedAt = mTime.GetUtcNow().UtcDateTime;
					await mRepository.SaveAsync(cancellationToken);
					return SignatureOutcome.Done;
				}, cancellationToken);
				if (result != SignatureOutcome.Done) return SignatureResult<SignatureFile>.Fail(result, closed);
			}
			return SignatureResult<SignatureFile>.Ok(new SignatureFile(content, $"{Code(d.Number)}.pdf"));
		}

		// ---------------------------------------------------------------- answers

		/// <summary>One transaction, committed when the work is done.</summary>
		private async Task<SignatureOutcome> RunAsync(Func<Task<SignatureOutcome>> work, CancellationToken cancellationToken)
		{
			try
			{
				return await StockTransactions.RunAsync<SignatureOutcome>(mRepository, async () =>
				{
					var result = await work();
					return (result, result == SignatureOutcome.Done);
				}, cancellationToken);
			}
			finally { mRepository.DbContext.ChangeTracker.Clear(); }
		}

		/// <summary>The document row, locked, when the caller may see it.</summary>
		private async Task<BillingSignatureDocument?> LockAsync(int companyId, int userId, int id, CancellationToken cancellationToken) =>
			(await mRepository.DbContext.Set<BillingSignatureDocument>()
				.FromSql($"SELECT * FROM bill_signature_document WHERE \"Id\" = {id} AND (\"CompanyId\" = {companyId} OR (\"SignerUserId\" = {userId} AND \"SignerCompanyId\" = {companyId})) FOR UPDATE")
				.ToListAsync(cancellationToken)).SingleOrDefault();

		private async Task<SignatureResult<SignatureDetailDto>> AnswerAsync(SignatureOutcome outcome, int companyId, int userId, int id, CancellationToken cancellationToken, string? message = null) =>
			outcome == SignatureOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : SignatureResult<SignatureDetailDto>.Fail(outcome, message);

		/// <summary>The state checks of sign and decline, in this order.</summary>
		private async Task<SignatureOutcome> CheckSignerAsync(BillingSignatureDocument? row, int companyId, int userId, CancellationToken cancellationToken)
		{
			if (row == null) return SignatureOutcome.DocumentNotFound;
			if (row.SignerUserId != userId || row.SignerCompanyId != companyId) return SignatureOutcome.NotSigner;
			if (!await ActiveMemberAsync(userId, companyId, cancellationToken)) return SignatureOutcome.SignerUnavailable;
			return IsOpen(row.StatusId) ? SignatureOutcome.Done : Closed(row.StatusId);
		}

		public async Task<SignatureResult<SignatureDetailDto>> SignAsync(int companyId, int userId, int id, SignatureSignDto request, string? ipAddress, string? portalUrl, CancellationToken cancellationToken)
		{
			var name = QuoteRules.Normalize(request.Name);
			var errors = new Dictionary<string, string[]>();
			if (!request.Agreed) errors["Agreed"] = ["Tick I agree."];
			if (name == null || name.Length < SalesQuoteLimits.SignerNameMin || name.Length > SalesQuoteLimits.SignerName) errors["Name"] = [$"Type your full name ({SalesQuoteLimits.SignerNameMin} to {SalesQuoteLimits.SignerName} characters)."];
			if (errors.Count > 0) return SignatureResult<SignatureDetailDto>.Invalid(errors);
			var ip = ipAddress is { Length: > SalesQuoteLimits.IpAddress } ? ipAddress[..SalesQuoteLimits.IpAddress] : ipAddress;

			// The file is checked before the transaction: nothing is signed over a file that changed or is gone.
			var seen = await FindAsync(companyId, userId, id, cancellationToken);
			if (seen == null) return SignatureResult<SignatureDetailDto>.Fail(SignatureOutcome.DocumentNotFound);
			var (file, _) = await ReadFileAsync(seen, cancellationToken);
			if (file != SignatureOutcome.Done) return SignatureResult<SignatureDetailDto>.Fail(file);
			var userName = await UserNameAsync(userId, cancellationToken);

			var outcome = await RunAsync(async () =>
			{
				var row = await LockAsync(companyId, userId, id, cancellationToken);
				var check = await CheckSignerAsync(row, companyId, userId, cancellationToken);
				if (check != SignatureOutcome.Done) return check;
				if (row!.OpenedAt is not { } opened) return SignatureOutcome.NotOpened;
				var names = await CompanyNamesAsync([row.CompanyId, row.SignerCompanyId], cancellationToken);
				var sender = names.GetValueOrDefault(row.CompanyId) ?? "";
				var consent = ConsentText(row, sender);
				if (request.ConsentText != consent) return SignatureOutcome.ConsentChanged;
				var now = mTime.GetUtcNow().UtcDateTime;
				var content = SalesContent.Write(new SignatureContent(Code(row.Number), row.Name, TypeNames[row.TypeId - 1], row.Note, sender, await UserNameAsync(row.SentByUserId, cancellationToken),
					names.GetValueOrDefault(row.SignerCompanyId) ?? "", Utc(row.SentAt), Utc(opened), row.Sha256, row.SizeBytes, consent, name!, userName, now, ip));
				mRepository.Create(new BillingDocumentSignature { DocumentId = row.Id, UserId = userId, SignerName = name!, SignedAt = now, IpAddress = ip, Content = content, Sha256 = TermsRules.Sha256(content) });
				row.StatusId = SignatureStatus.Signed;
				row.ClosedAt = now;
				row.ClosedByUserId = userId;
				await EmailSenderAsync(row, "signed", portalUrl, cancellationToken);
				await mRepository.SaveAsync(cancellationToken);
				return SignatureOutcome.Done;
			}, cancellationToken);
			return await AnswerAsync(outcome, companyId, userId, id, cancellationToken);
		}

		public async Task<SignatureResult<SignatureDetailDto>> DeclineAsync(int companyId, int userId, int id, SignatureDeclineDto request, string? portalUrl, CancellationToken cancellationToken)
		{
			var reason = QuoteRules.Normalize(request.Reason);
			if (reason == null || reason.Length > SignatureLimits.Reason)
				return SignatureResult<SignatureDetailDto>.Invalid(new() { ["Reason"] = [$"Enter a reason of at most {SignatureLimits.Reason} characters."] });
			var outcome = await RunAsync(async () =>
			{
				var row = await LockAsync(companyId, userId, id, cancellationToken);
				var check = await CheckSignerAsync(row, companyId, userId, cancellationToken);
				if (check != SignatureOutcome.Done) return check;
				row!.StatusId = SignatureStatus.Declined;
				row.ClosedAt = mTime.GetUtcNow().UtcDateTime;
				row.ClosedByUserId = userId;
				row.CloseReason = reason;
				await EmailSenderAsync(row, "declined", portalUrl, cancellationToken);
				await mRepository.SaveAsync(cancellationToken);
				return SignatureOutcome.Done;
			}, cancellationToken);
			return await AnswerAsync(outcome, companyId, userId, id, cancellationToken);
		}

		public async Task<SignatureResult<SignatureDetailDto>> WithdrawAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var outcome = await RunAsync(async () =>
			{
				var row = await LockAsync(companyId, userId, id, cancellationToken);
				// Only the sender's company: a signer of another company gets the same answer as a stranger.
				if (row == null || row.CompanyId != companyId) return SignatureOutcome.DocumentNotFound;
				if (!IsOpen(row.StatusId)) return Closed(row.StatusId);
				row.StatusId = SignatureStatus.Withdrawn;
				row.ClosedAt = mTime.GetUtcNow().UtcDateTime;
				row.ClosedByUserId = userId;
				await mRepository.SaveAsync(cancellationToken);
				return SignatureOutcome.Done;
			}, cancellationToken);
			return await AnswerAsync(outcome, companyId, userId, id, cancellationToken);
		}

		public async Task<SignatureResult<SignatureDetailDto>> RemindAsync(int companyId, int userId, int id, string? portalUrl, CancellationToken cancellationToken)
		{
			string? tooSoon = null;
			var outcome = await RunAsync(async () =>
			{
				var row = await LockAsync(companyId, userId, id, cancellationToken);
				if (row == null || row.CompanyId != companyId) return SignatureOutcome.DocumentNotFound;
				if (!IsOpen(row.StatusId)) return Closed(row.StatusId);
				var now = mTime.GetUtcNow().UtcDateTime;
				if (row.LastReminderAt is { } last && last + ReminderPause > now)
				{
					tooSoon = $"A reminder was sent less than 24 hours ago. The next one is possible after {Utc(last + ReminderPause):yyyy-MM-dd HH:mm} UTC.";
					return SignatureOutcome.ReminderTooSoon;
				}
				if (!await ActiveMemberAsync(row.SignerUserId, row.SignerCompanyId, cancellationToken)) return SignatureOutcome.SignerUnavailable;
				// The time is saved only together with the email.
				if (!await EmailSignerAsync(row, userId, true, portalUrl, cancellationToken)) return SignatureOutcome.EmailNotAvailable;
				row.LastReminderAt = now;
				await mRepository.SaveAsync(cancellationToken);
				return SignatureOutcome.Done;
			}, cancellationToken);
			return await AnswerAsync(outcome, companyId, userId, id, cancellationToken, tooSoon);
		}

		// ---------------------------------------------------------------- record

		public async Task<SignatureResult<SignatureRecordDto>> RecordAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var d = await FindAsync(companyId, userId, id, cancellationToken);
			if (d == null) return SignatureResult<SignatureRecordDto>.Fail(SignatureOutcome.DocumentNotFound);
			var signature = await mRepository.GetQueryable<BillingDocumentSignature>(s => s.DocumentId == id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (signature == null) return SignatureResult<SignatureRecordDto>.Fail(SignatureOutcome.NotSigned);
			if (TermsRules.Sha256(signature.Content) != signature.Sha256)
			{
				mLogger.LogError("The record of signature document {Id} no longer matches its SHA-256", id);
				return SignatureResult<SignatureRecordDto>.Fail(SignatureOutcome.ContentChanged);
			}
			var c = SalesContent.Read<SignatureContent>(signature.Content);
			return SignatureResult<SignatureRecordDto>.Ok(new SignatureRecordDto
			{
				Number = c.Number, Name = c.Name, Type = c.Type, Note = c.Note, SenderCompany = c.SenderCompany, SenderName = c.SenderName, SignerCompany = c.SignerCompany,
				SentAt = Utc(c.SentAt), OpenedAt = Utc(c.OpenedAt), FileSha256 = c.FileSha256, SizeBytes = c.SizeBytes, ConsentText = c.ConsentText, SignerName = c.SignerName,
				UserName = c.UserName, SignedAt = Utc(c.SignedAt), IpAddress = c.IpAddress, RecordSha256 = signature.Sha256,
			});
		}

		// ---------------------------------------------------------------- emails

		// Name and number of the document, who it is from and the link; never the note, a reason, a hash, an address or the file.
		private async Task<bool> EmailSignerAsync(BillingSignatureDocument row, int userId, bool reminder, string? portalUrl, CancellationToken cancellationToken)
		{
			var user = await mRepository.GetQueryable<User>(u => u.Id == row.SignerUserId).AsNoTracking().Select(u => u.Email).FirstOrDefaultAsync(cancellationToken);
			var names = await CompanyNamesAsync([row.CompanyId, row.SignerCompanyId], cancellationToken);
			var company = IncidentRules.Line(names.GetValueOrDefault(row.CompanyId)) ?? "";
			var person = IncidentRules.Line(await UserNameAsync(userId, cancellationToken)) ?? "A colleague";
			var wording = await EmailTemplates.ForAsync(mRepository, row.CompanyId, reminder ? EmailTemplateKind.SignReminder : EmailTemplateKind.DocumentToSign,
				row.SignerName, company, Code(row.Number), cancellationToken);
			// A company's own text is followed by the facts the standard sentence holds.
			var first = wording.Opening is { } opening
				? $"{opening}\n\nFrom: {person}, {company}\nDocument: \"{row.Name}\" ({Code(row.Number)})"
				: reminder ? $"Reminder: {person} from {company} asked you to sign \"{row.Name}\" ({Code(row.Number)})." : $"{person} from {company} sent you \"{row.Name}\" ({Code(row.Number)}) to sign.";
			return TryEmail(row, user, row.SignerName, wording.Subject ?? (reminder ? $"Reminder to sign {Code(row.Number)}" : $"{Code(row.Number)} to sign from {company}"),
				link => $"{first}\n\nBe signed in to {IncidentRules.Line(names.GetValueOrDefault(row.SignerCompanyId))} to open it:\n{link}\n", portalUrl, wording.ReplyTo);
		}

		private async Task EmailSenderAsync(BillingSignatureDocument row, string what, string? portalUrl, CancellationToken cancellationToken)
		{
			if (!await ActiveMemberAsync(row.SentByUserId, row.CompanyId, cancellationToken)) return;
			var email = await mRepository.GetQueryable<User>(u => u.Id == row.SentByUserId).AsNoTracking().Select(u => u.Email).FirstOrDefaultAsync(cancellationToken);
			var names = await CompanyNamesAsync([row.SignerCompanyId], cancellationToken);
			var signer = IncidentRules.Line(row.SignerName) ?? "The signer";
			TryEmail(row, email, await UserNameAsync(row.SentByUserId, cancellationToken), $"{Code(row.Number)} was {what}",
				link => $"{signer} from {IncidentRules.Line(names.GetValueOrDefault(row.SignerCompanyId))} {what} \"{row.Name}\" ({Code(row.Number)}).\n\nOpen it:\n{link}\n", portalUrl);
		}

		/// <summary>Adds the email to the current save; false when there is none (email off, no portal address, an unusable recipient).</summary>
		private bool TryEmail(BillingSignatureDocument row, string? address, string toName, string subject, Func<string, string> text, string? portalUrl, string? replyTo = null)
		{
			if (address == null || portalUrl == null || !IncidentRules.IsBareAddress(address)) return false;
			try
			{
				mSender.CreateEmail(mRepository, new EmailMessage
				{
					To = address, ToName = IncidentRules.Line(toName), Subject = IncidentRules.Line(subject)!, ReplyTo = replyTo,
					Text = text($"{portalUrl}/admin/billing/e-signature?open={row.Id}"), Ref = "es-" + Guid.NewGuid().ToString("N"),
				});
				return true;
			}
			// The message may hold the address, so only the kind of error is logged.
			catch (Exception e) when (e is InvalidOperationException or ArgumentException or FormatException)
			{
				mLogger.LogWarning("No email for signature document {Id}: {Error}", row.Id, e.GetType().Name);
				return false;
			}
		}

		// ---------------------------------------------------------------- small reads

		private async Task<Dictionary<int, string?>> CompanyNamesAsync(IEnumerable<int> ids, CancellationToken cancellationToken)
		{
			var list = ids.Distinct().ToList();
			if (list.Count == 0) return [];
			return await mRepository.GetQueryable<Company>(c => list.Contains(c.Id)).AsNoTracking().ToDictionaryAsync(c => c.Id, c => (string?)c.Name, cancellationToken);
		}

		private async Task<string> UserNameAsync(int userId, CancellationToken cancellationToken)
		{
			var u = await mRepository.GetQueryable<User>(u => u.Id == userId).AsNoTracking().Select(u => new { u.DisplayName, u.FirstName, u.LastName, u.UserName }).FirstOrDefaultAsync(cancellationToken);
			return u == null ? "" : QuoteRules.PersonName(null, null, u.DisplayName, u.FirstName, u.LastName, u.UserName);
		}

		private static string Code(int number) => $"DOC-{number}";

		private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

		private static DateTime? Utc(DateTime? value) => value is { } v ? Utc(v) : null;

		private readonly IRepository mRepository;
		private readonly IIncidentFileStore mStore;
		private readonly INotificationSender mSender;
		private readonly TimeProvider mTime;
		private readonly ILogger<SignaturesService> mLogger;
	}
}
