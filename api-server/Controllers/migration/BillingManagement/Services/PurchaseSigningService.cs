using api_server.Inventory;
using db_model.BillingManagement;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IPurchaseSigningService
	{
		Task<SalesResult<SalesSigningDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken);
		Task<SalesResult<SalesSigningDto>> SignAsync(int companyId, int userId, int id, SalesSignDto request, string? ipAddress, CancellationToken cancellationToken);
		Task<SalesResult<SalesSigningDto>> DeclineAsync(int companyId, int userId, int id, SalesDeclineDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The buyer's side of a sales quote. Every query filters by the caller's company as the BUYER and by <see cref="PurchaseRules.QuoteVisible"/>; any member may sign or decline.
	/// A quote keeps the prices it was sent with: a code turned off or ended afterwards does not stop the signature.
	/// </summary>
	public sealed class PurchaseSigningService : IPurchaseSigningService
	{
		public PurchaseSigningService(IRepository repository, IOrdersService orders, IDiscountRuleService discounts, TimeProvider time, IInvoicesService invoices)
		{
			mInvoices = invoices;
			mRepository = repository;
			mOrders = orders;
			mDiscounts = discounts;
			mTime = time;
		}

		public async Task<SalesResult<SalesSigningDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var doc = await Visible(companyId, id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			var sales = doc == null ? null : await mRepository.GetQueryable<BillingSalesQuote>(s => s.DocumentId == id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			var revision = sales == null ? null : await RevisionAsync(id, cancellationToken);
			if (doc == null || sales == null || revision == null) return SalesResult<SalesSigningDto>.Fail(SalesOutcome.QuoteNotFound);
			if (TermsRules.Sha256(revision.Content) != revision.Sha256) return SalesResult<SalesSigningDto>.Fail(SalesOutcome.ContentChanged);
			var signature = await mRepository.GetQueryable<BillingQuoteSignature>(s => s.DocumentId == id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (signature != null && TermsRules.Sha256(signature.Content) != signature.Sha256) return SalesResult<SalesSigningDto>.Fail(SalesOutcome.ContentChanged);

			var today = await mDiscounts.TodayAsync(doc.SellerCompanyId, cancellationToken);
			var expired = DocumentRules.IsExpired(doc.StatusId, doc.ExpiryDate, today);
			var state = doc.StatusId switch
			{
				BillingDocumentStatus.Accepted => "accepted",
				BillingDocumentStatus.Declined => sales.IsWithdrawn ? "withdrawn" : "declined",
				_ => expired ? "expired" : "sent",
			};
			var whyNot = state switch
			{
				"accepted" => "This quote is already signed.",
				"declined" => "This quote was declined.",
				"withdrawn" => "The seller withdrew this quote.",
				"expired" => $"This quote expired on {SalesRules.Day(doc.ExpiryDate!.Value)} and can't be signed.",
				_ => null,
			};
			var signedCopy = signature == null ? null : SalesContent.Read<SalesSignedCopy>(signature.Content);
			var lineIds = mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == doc.Id && !l.IsRecurring).Select(l => l.Id);
			var hasHardware = await mRepository.GetQueryable<BillingSalesLine>(s => lineIds.Contains(s.LineId) && s.CategoryId == ProductCategory.Hardware).AsNoTracking().AnyAsync(cancellationToken);
			return SalesResult<SalesSigningDto>.Ok(new SalesSigningDto
			{
				// After signing the screen shows what was signed, from the stored copy only.
				Quote = signedCopy?.Quote ?? SalesContent.Read<SalesSnapshot>(revision.Content),
				HasHardware = hasHardware, State = state, Version = DocumentRules.VersionOf(doc.LatestUpdate), CanSign = whyNot == null, WhyNot = whyNot,
				Changes = SalesContent.Read<List<string>>(revision.Changes), Message = revision.Message,
				Signature = signature == null ? null : new SalesSignatureDto
				{
					SignerName = signature.SignerName, UserName = signedCopy!.UserName, SignedAt = DateTime.SpecifyKind(signature.SignedAt, DateTimeKind.Utc), IpAddress = signature.IpAddress, Sha256 = signature.Sha256, Copy = signedCopy,
				},
			});
		}

		public async Task<SalesResult<SalesSigningDto>> SignAsync(int companyId, int userId, int id, SalesSignDto request, string? ipAddress, CancellationToken cancellationToken)
		{
			var name = QuoteRules.Normalize(request.Name);
			var errors = new Dictionary<string, string[]>();
			if (!request.Agreed) errors["Agreed"] = ["Tick I agree."];
			if (name == null || name.Length < SalesQuoteLimits.SignerNameMin || name.Length > SalesQuoteLimits.SignerName) errors["Name"] = [$"Type your full name ({SalesQuoteLimits.SignerNameMin} to {SalesQuoteLimits.SignerName} characters)."];
			if (errors.Count > 0) return SalesResult<SalesSigningDto>.Fail(SalesOutcome.Invalid, errors: errors);
			var ip = ipAddress is { Length: > SalesQuoteLimits.IpAddress } ? ipAddress[..SalesQuoteLimits.IpAddress] : ipAddress;
			var userName = await UserNameAsync(userId, cancellationToken);

			return await RunAsync(companyId, id, async () =>
			{
				var doc = await LockAsync(companyId, id, cancellationToken);
				var sales = doc == null ? null : await mRepository.GetQueryable<BillingSalesQuote>(s => s.DocumentId == id).SingleOrDefaultAsync(cancellationToken);
				if (doc == null || sales == null) return SalesOutcome.QuoteNotFound;
				if (doc.StatusId == BillingDocumentStatus.Declined) return sales.IsWithdrawn ? SalesOutcome.Withdrawn : SalesOutcome.AlreadyAnswered;
				if (doc.StatusId == BillingDocumentStatus.Accepted) return SalesOutcome.AlreadyAnswered;
				if (doc.StatusId != BillingDocumentStatus.Sent) return SalesOutcome.QuoteNotFound;
				if (request.RevisionNo != sales.RevisionNo || request.Version != DocumentRules.VersionOf(doc.LatestUpdate)) return SalesOutcome.Revised;
				var today = await mDiscounts.TodayAsync(doc.SellerCompanyId, cancellationToken);
				if (doc.ExpiryDate < today) return SalesOutcome.Expired;

				// The code row, then the credit rows in Id order, as a send takes them.
				var sellerId = doc.SellerCompanyId;
				var codeId = await mRepository.GetQueryable<BillingDocumentPromotion>(l => l.DocumentId == id).AsNoTracking().Select(l => (int?)l.PromotionCodeId).FirstOrDefaultAsync(cancellationToken);
				if (codeId is { } code) await mRepository.DbContext.Set<BillingPromotionCode>().FromSql($"SELECT * FROM bill_promotion_code WHERE \"Id\" = {code} FOR UPDATE").AsNoTracking().ToListAsync(cancellationToken);
				if (sales.CreditAmount > 0)
				{
					var buyerId = doc.BuyerCompanyId;
					await mRepository.DbContext.Set<BillingAccountCredit>().FromSql($"SELECT * FROM bill_account_credit WHERE \"SellerCompanyId\" = {sellerId} AND \"BuyerCompanyId\" = {buyerId} ORDER BY \"Id\" FOR UPDATE").AsNoTracking().ToListAsync(cancellationToken);
					var live = mRepository.GetQueryable<BillingAccountCredit>(c => c.SellerCompanyId == sellerId && c.VoidedAt == null);
					var held = await mRepository.GetQueryable<BillingAccountCreditEntry>(e => e.DocumentId == id && e.KindId == CreditEntryKind.SetAside && e.ReleasedAt == null && live.Any(c => c.Id == e.CreditId))
						.SumAsync(e => (decimal?)e.Amount, cancellationToken) ?? 0m;
					if (held < sales.CreditAmount) return SalesOutcome.CreditUnavailable;
				}

				var revision = await RevisionAsync(id, cancellationToken);
				if (revision == null || TermsRules.Sha256(revision.Content) != revision.Sha256) return SalesOutcome.ContentChanged;
				var quote = SalesContent.Read<SalesSnapshot>(revision.Content);
				var now = mTime.GetUtcNow().UtcDateTime;
				var agreement = $"I agree to {quote.TermsTitle}, version {quote.TermsVersion}, and accept quote {quote.Number}, revision {quote.RevisionNo}, from {quote.SellerName}.";
				var content = SalesContent.Write(new SalesSignedCopy(quote, agreement, name!, userId, userName, now, ip));
				mRepository.Create(new BillingQuoteSignature
				{
					DocumentId = id, RevisionNo = quote.RevisionNo, UserId = userId, SignerName = name!, SignedAt = now, IpAddress = ip, TermsVersionId = quote.TermsVersionId, Content = content, Sha256 = TermsRules.Sha256(content),
				});
				doc.StatusId = BillingDocumentStatus.Accepted;
				await mRepository.SaveAsync(cancellationToken);

				var order = await mOrders.CreateFromSignedQuoteAsync(doc, sales, userId, today, now, cancellationToken);
				await SalesProgress.ApplyAsync(mRepository, order, await SalesProgress.ItemsAsync(mRepository, order.Id, cancellationToken), userId, now, cancellationToken);
				// Last: the invoice number's counter row is the last lock a signing takes.
				await mInvoices.AddSignedOrderDraftAsync(userId, order, today, now, cancellationToken);
				return SalesOutcome.Done;
			}, cancellationToken);
		}

		public async Task<SalesResult<SalesSigningDto>> DeclineAsync(int companyId, int userId, int id, SalesDeclineDto request, CancellationToken cancellationToken)
		{
			var reason = QuoteRules.Normalize(request.Reason);
			if (reason?.Length > SalesQuoteLimits.CloseReason)
				return SalesResult<SalesSigningDto>.Fail(SalesOutcome.Invalid, errors: new Dictionary<string, string[]> { ["Reason"] = [$"At most {SalesQuoteLimits.CloseReason} characters."] });
			return await RunAsync(companyId, id, async () =>
			{
				var doc = await LockAsync(companyId, id, cancellationToken);
				var sales = doc == null ? null : await mRepository.GetQueryable<BillingSalesQuote>(s => s.DocumentId == id).SingleOrDefaultAsync(cancellationToken);
				if (doc == null || sales == null) return SalesOutcome.QuoteNotFound;
				if (doc.StatusId == BillingDocumentStatus.Declined) return sales.IsWithdrawn ? SalesOutcome.Withdrawn : SalesOutcome.AlreadyAnswered;
				if (doc.StatusId == BillingDocumentStatus.Accepted) return SalesOutcome.AlreadyAnswered;
				if (doc.StatusId != BillingDocumentStatus.Sent) return SalesOutcome.QuoteNotFound;
				if (request.RevisionNo != sales.RevisionNo || request.Version != DocumentRules.VersionOf(doc.LatestUpdate)) return SalesOutcome.Revised;
				var now = mTime.GetUtcNow().UtcDateTime;
				doc.StatusId = BillingDocumentStatus.Declined;
				sales.ClosedAt = now;
				sales.ClosedByUserId = userId;
				sales.CloseReason = reason;
				await mRepository.GetQueryable<BillingAccountCreditEntry>(e => e.DocumentId == id && e.KindId == CreditEntryKind.SetAside && e.ReleasedAt == null)
					.ExecuteUpdateAsync(s => s.SetProperty(e => e.ReleasedAt, (DateTime?)now), cancellationToken);
				await mRepository.SaveAsync(cancellationToken);
				return SalesOutcome.Done;
			}, cancellationToken);
		}

		/// <summary>One transaction, committed only on success; a refusal writes nothing. Answers the quote as it now is.</summary>
		private async Task<SalesResult<SalesSigningDto>> RunAsync(int companyId, int id, Func<Task<SalesOutcome>> work, CancellationToken cancellationToken)
		{
			SalesOutcome outcome;
			try
			{
				outcome = await StockTransactions.RunAsync<SalesOutcome>(mRepository, async () =>
				{
					var result = await work();
					return (result, result == SalesOutcome.Done);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException) { outcome = SalesOutcome.Revised; }
			finally { mRepository.DbContext.ChangeTracker.Clear(); }
			return outcome == SalesOutcome.Done ? await GetAsync(companyId, id, cancellationToken) : SalesResult<SalesSigningDto>.Fail(outcome);
		}

		private IQueryable<BillingDocument> Visible(int companyId, int id) =>
			mRepository.GetQueryable<BillingDocument>(d => d.Id == id && d.BuyerCompanyId == companyId).Where(PurchaseRules.QuoteVisible);

		/// <summary>The quote row, locked, when the caller's company is its buyer.</summary>
		private async Task<BillingDocument?> LockAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var quoteType = BillingDocumentType.Quote;
			var platform = BillingDocumentContext.Platform;
			return (await mRepository.DbContext.Set<BillingDocument>()
				.FromSql($"SELECT * FROM bill_document WHERE \"Id\" = {id} AND \"BuyerCompanyId\" = {companyId} AND \"DocumentTypeId\" = {quoteType} AND \"ContextId\" = {platform} FOR UPDATE")
				.ToListAsync(cancellationToken)).SingleOrDefault();
		}

		private async Task<BillingQuoteRevision?> RevisionAsync(int documentId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<BillingQuoteRevision>(r => r.DocumentId == documentId).AsNoTracking().OrderByDescending(r => r.RevisionNo).FirstOrDefaultAsync(cancellationToken);

		private async Task<string> UserNameAsync(int userId, CancellationToken cancellationToken)
		{
			var u = await mRepository.GetQueryable<User>(u => u.Id == userId).AsNoTracking().Select(u => new { u.DisplayName, u.FirstName, u.LastName, u.UserName }).FirstOrDefaultAsync(cancellationToken);
			return u == null ? "" : QuoteRules.PersonName(null, null, u.DisplayName, u.FirstName, u.LastName, u.UserName);
		}

		private readonly IRepository mRepository;
		private readonly IOrdersService mOrders;
		private readonly IInvoicesService mInvoices;
		private readonly IDiscountRuleService mDiscounts;
		private readonly TimeProvider mTime;
	}
}
