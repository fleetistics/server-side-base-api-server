using api_server.Notifications;
using api_server.Inventory;
using api_server.AccountManagement;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IPurchaseSigningService
	{
		/// <summary><paramref name="userId"/>: whose saved delivery locations to answer with.</summary>
		Task<SalesResult<SalesSigningDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken, int userId = 0);
		Task<SalesResult<SalesSigningDto>> SignAsync(int companyId, int userId, int id, SalesSignDto request, string? ipAddress, CancellationToken cancellationToken, string? userAgent = null);
		Task<SalesResult<SalesSigningDto>> DeclineAsync(int companyId, int userId, int id, SalesDeclineDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The buyer's side of a sales quote. Every query filters by the caller's company as the BUYER and by <see cref="PurchaseRules.QuoteVisible"/>; any member may sign or decline.
	/// A quote keeps the prices it was sent with: a code turned off or ended afterwards does not stop the signature.
	/// </summary>
	public sealed class PurchaseSigningService : IPurchaseSigningService
	{
		public const string ConsentText = "I agree to do this transaction electronically: to sign with an electronic signature and to receive the signed agreement as a copy that I can print or save.";

		private static readonly string[] StepIds = ["quote-opened", "terms-opened", "consent", "agreed", "check-opened"];

		public PurchaseSigningService(IRepository repository, IOrdersService orders, IDiscountRuleService discounts, TimeProvider time, IInvoicesService invoices)
		{
			mInvoices = invoices;
			mRepository = repository;
			mOrders = orders;
			mDiscounts = discounts;
			mTime = time;
		}

		public async Task<SalesResult<SalesSigningDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken, int userId = 0)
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
			var (siteMode, asksInstallDate) = await OrderSites.ModeAsync(mRepository, id, cancellationToken);
			var poAllowed = await mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == doc.SellerCompanyId && a.CompanyId == companyId && a.PurchaseOrdersAllowed).AnyAsync(cancellationToken);
			return SalesResult<SalesSigningDto>.Ok(new SalesSigningDto
			{
				PaymentMethods = QuotePayments.Offered(sales.PaymentMethods, poAllowed),
				ConsentText = ConsentText, SiteMode = siteMode, AsksInstallDate = asksInstallDate, Today = today,
				SavedLocations = userId > 0 && siteMode != OrderSites.None ? await OrderSites.SavedAsync(mRepository, userId, companyId, cancellationToken) : [],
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

		public async Task<SalesResult<SalesSigningDto>> SignAsync(int companyId, int userId, int id, SalesSignDto request, string? ipAddress, CancellationToken cancellationToken, string? userAgent = null)
		{
			var name = QuoteRules.Normalize(request.Name);
			var errors = new Dictionary<string, string[]>();
			if (!request.Agreed) errors["Agreed"] = ["Tick I agree."];
			if (name == null || name.Length < SalesQuoteLimits.SignerNameMin || name.Length > SalesQuoteLimits.SignerName) errors["Name"] = [$"Type your full name ({SalesQuoteLimits.SignerNameMin} to {SalesQuoteLimits.SignerName} characters)."];
			if (!request.Consented) errors["Consented"] = ["Tick the box to agree to sign electronically."];
			var title = QuoteRules.Normalize(request.Title);
			if (title?.Length > OrderCareLimits.SignerTitle) errors["Title"] = [$"At most {OrderCareLimits.SignerTitle} characters."];
			// The delivery details depend on the lines; the revision and version checked under the lock make sure they are the ones signed.
			SalesSiteDto? site = null;
			var visible = await Visible(companyId, id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (visible != null)
			{
				var (mode, asksInstallDate) = await OrderSites.ModeAsync(mRepository, id, cancellationToken);
				site = OrderSites.Check(request.Site, mode, asksInstallDate, await mDiscounts.TodayAsync(visible.SellerCompanyId, cancellationToken), null, errors);
			}
			var method = request.PaymentMethodId;
			if (method == null || !QuotePayments.IsKnown(method.Value)) errors["PaymentMethodId"] = ["Choose how you want to pay."];
			var byOrder = method == QuotePayMethod.PurchaseOrder;
			var poNumber = byOrder ? QuoteRules.Normalize(request.PurchaseOrderNumber) : null;
			if (byOrder)
			{
				if (poNumber == null || poNumber.Length > QuotePayMethod.PurchaseOrderNumber) errors["PurchaseOrderNumber"] = [$"Enter the purchase order number (at most {QuotePayMethod.PurchaseOrderNumber} characters)."];
				else if (CardNumberRule.Holds(poNumber)) errors["PurchaseOrderNumber"] = [CardNumberRule.Message];
				if (request.PurchaseOrderLimit is { } entered && (entered <= 0 || entered > 9_999_999_999.99m || decimal.Round(entered, 2) != entered)) errors["PurchaseOrderLimit"] = ["Enter an amount above 0."];
				if (request.PurchaseOrderExpiry is { } until && visible != null && until < await mDiscounts.TodayAsync(visible.SellerCompanyId, cancellationToken)) errors["PurchaseOrderExpiry"] = ["This date has passed."];
			}
			if (errors.Count > 0) return SalesResult<SalesSigningDto>.Fail(SalesOutcome.Invalid, errors: errors);
			Dictionary<string, string[]>? refused = null;
			var browser = Cut(QuoteRules.Normalize(userAgent), OrderCareLimits.UserAgent);
			var timeZone = Cut(QuoteRules.Normalize(request.TimeZone), 64);
			var screen = Cut(QuoteRules.Normalize(request.Screen), 20);
			var ip = ipAddress is { Length: > SalesQuoteLimits.IpAddress } ? ipAddress[..SalesQuoteLimits.IpAddress] : ipAddress;
			var userName = await UserNameAsync(userId, cancellationToken);

			var result = await RunAsync(companyId, id, async () =>
			{
				refused = null;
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

				// The account row, locked after the credits and before the invoice number: its permission and its fee start are decided here.
				var buyer = doc.BuyerCompanyId;
				var account = (await mRepository.DbContext.Set<CompanyAccount>().FromSql($"SELECT * FROM account_company_account WHERE \"OwnerCompanyId\" = {sellerId} AND \"CompanyId\" = {buyer} FOR UPDATE")
					.AsTracking().ToListAsync(cancellationToken)).SingleOrDefault();
				var allowed = account?.PurchaseOrdersAllowed ?? false;
				if (!QuotePayments.Offered(sales.PaymentMethods, allowed).Contains(method!.Value))
				{
					refused = new() { ["PaymentMethodId"] = [byOrder && !allowed ? "Purchase orders are no longer accepted for your account. Choose another payment method." : "This payment method is not offered for this quote."] };
					return SalesOutcome.Invalid;
				}

				var revision = await RevisionAsync(id, cancellationToken);
				if (revision == null || TermsRules.Sha256(revision.Content) != revision.Sha256) return SalesOutcome.ContentChanged;
				var quote = SalesContent.Read<SalesSnapshot>(revision.Content);
				if (byOrder && request.PurchaseOrderLimit is { } limit && limit < quote.Due)
				{
					refused = new() { ["PurchaseOrderLimit"] = ["The limit must cover the amount due on this quote."] };
					return SalesOutcome.Invalid;
				}
				var payment = new SalesSignPayment(method.Value, QuotePayments.Name(method.Value), poNumber, byOrder ? request.PurchaseOrderDate : null, byOrder ? request.PurchaseOrderLimit : null,
					byOrder ? request.PurchaseOrderExpiry : null);
				var now = mTime.GetUtcNow().UtcDateTime;
				var agreement = $"I agree to {quote.TermsTitle}, version {quote.TermsVersion}, and accept quote {quote.Number}, revision {quote.RevisionNo}, from {quote.SellerName}.";
				var content = SalesContent.Write(new SalesSignedCopy(quote, agreement, name!, userId, userName, now, ip, ConsentText, title, browser, timeZone, screen, Steps(request.Steps, now), site, payment));
				mRepository.Create(new BillingQuoteSignature
				{
					DocumentId = id, RevisionNo = quote.RevisionNo, UserId = userId, SignerName = name!, SignedAt = now, IpAddress = ip, SignerTitle = title, UserAgent = browser, TermsVersionId = quote.TermsVersionId, Content = content, Sha256 = TermsRules.Sha256(content),
					PaymentMethodId = payment.MethodId, PurchaseOrderNumber = payment.PurchaseOrderNumber, PurchaseOrderDate = payment.PurchaseOrderDate, PurchaseOrderLimit = payment.PurchaseOrderLimit,
					PurchaseOrderExpiry = payment.PurchaseOrderExpiry,
				});
				// A new account's fee starts with this quote when it names the fee and nothing is billed to it monthly yet.
				if (account is { FeeStartsWithQuote: true } && quote.Lines.Any(l => l.IsRecurring))
				{
					if (quote.AccessFeeNote != null && account.FeeEnabled && account.FeeStartMonth == null
						&& !await mRepository.GetQueryable<BillingRecurringCharge>(c => c.SellerCompanyId == sellerId && c.BuyerCompanyId == buyer).AnyAsync(cancellationToken))
					{
						account.FeeStartMonth = DocumentRules.FirstOfMonth(today);
						PaymentSettings.Log(mRepository, sellerId, buyer, AccountPaymentLogKind.FeeStart, null, PaymentSettings.MonthText(account.FeeStartMonth), userId, now, $"signed quote {quote.Number}");
					}
					account.FeeStartsWithQuote = false;
				}
				doc.StatusId = BillingDocumentStatus.Accepted;
				await mRepository.SaveAsync(cancellationToken);

				var order = await mOrders.CreateFromSignedQuoteAsync(doc, sales, userId, today, now, cancellationToken);
				if (poNumber != null)
				{
					order.PurchaseOrderNumber = poNumber;
					await mRepository.SaveAsync(cancellationToken);
				}
				if (site != null)
				{
					var row = new BillingOrderSite { OrderId = order.Id };
					OrderSites.Set(row, site, userId);
					mRepository.Create(row);
					// The order is delivered where the customer said; the seller's address stays on the quote.
					if (OrderSites.Address(site) is { } address) order.ShipToAddress = address;
					if (request.SaveSiteAsDefault) await OrderSites.RememberAsync(mRepository, userId, companyId, site, cancellationToken);
					await mRepository.SaveAsync(cancellationToken);
				}
				await SalesProgress.ApplyAsync(mRepository, order, await SalesProgress.ItemsAsync(mRepository, order.Id, cancellationToken), userId, now, cancellationToken);
				await PageNotices.TellAsync(mRepository, NoticePage.SellerQuotes, doc.SellerCompanyId, userId, $"Quote {doc.Number} signed",
					[$"Customer {await PageNotices.CompanyAsync(mRepository, companyId, cancellationToken)}", PageNotices.Total(doc.Total)], NoticePage.SellerQuotes.Record("open", doc.Id), now, cancellationToken);
				// Last: the invoice number's counter row is the last lock a signing takes.
				await mInvoices.AddSignedOrderDraftAsync(userId, order, today, now, cancellationToken);
				return SalesOutcome.Done;
			}, cancellationToken, userId);
			return refused == null ? result : SalesResult<SalesSigningDto>.Fail(SalesOutcome.Invalid, errors: refused);
		}

		/// <summary>The known steps of the customer's device, without times in the future or older than 30 days, then "signed" at the server's time.</summary>
		private static List<SalesSignStep> Steps(List<SalesSignStep>? given, DateTime now) =>
			(given ?? []).Where(s => s != null && StepIds.Contains(s.Id)).Select(s => s with { At = s.At.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(s.At, DateTimeKind.Utc) : s.At.ToUniversalTime() })
				.Where(s => s.At <= now && s.At >= now.AddDays(-30)).Take(20).Append(new SalesSignStep("signed", DateTime.SpecifyKind(now, DateTimeKind.Utc))).ToList();

		private static string? Cut(string? value, int max) => value?.Length > max ? value[..max] : value;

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
			}, cancellationToken, userId);
		}

		/// <summary>One transaction, committed only on success; a refusal writes nothing. Answers the quote as it now is.</summary>
		private async Task<SalesResult<SalesSigningDto>> RunAsync(int companyId, int id, Func<Task<SalesOutcome>> work, CancellationToken cancellationToken, int userId)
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
			return outcome == SalesOutcome.Done ? await GetAsync(companyId, id, cancellationToken, userId) : SalesResult<SalesSigningDto>.Fail(outcome);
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
