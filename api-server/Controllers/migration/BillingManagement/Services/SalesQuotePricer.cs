using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>One calculated line with what goes into <c>bill_document_line</c> and into <c>bill_sales_line</c>.</summary>
	public sealed record SalesPricedLine(BillingDocumentLine Line, BillingSalesLine Sales);

	/// <summary>Everything the server calculates and checks for one quote body.</summary>
	public sealed class SalesPricing
	{
		public Dictionary<string, string[]> Errors { get; } = [];
		public List<SalesPricedLine> Lines { get; } = [];
		public DocumentRules.DocumentTotals Totals { get; set; }
		public decimal TaxRate { get; set; }
		public bool TaxLater { get; set; }
		public decimal Credit { get; set; }
		public decimal CreditLeft { get; set; }
		public decimal Due => Totals.Total - Credit;
		/// <summary>The code the body names, stored with the quote also when it is refused.</summary>
		public BillingPromotionCode? NamedCode { get; set; }
		/// <summary>The code the prices use.</summary>
		public string? Code { get; set; }
		public string? CodeProblem { get; set; }
		public decimal AccountDiscount { get; set; }
		public List<string> Problems { get; } = [];
		public List<string> Warnings { get; } = [];
		public DateOnly Today { get; set; }
		public string SellerName { get; set; } = "";
		public string BuyerName { get; set; } = "";
		public string ContactName { get; set; } = "";
		public string? ContactEmail { get; set; }
		public string PaymentTermName { get; set; } = "";
		/// <summary>The chosen version, else the newest; null when the company has none.</summary>
		public BillingTermsVersion? Terms { get; set; }
		/// <summary>The fee text of this buyer; <see cref="AccessFeeNote"/> says it only for a quote with monthly plans.</summary>
		public string? BuyerFeeNote { get; set; }
		public string? AccessFeeNote => Lines.Any(p => p.Line.IsRecurring) ? BuyerFeeNote : null;

		public SalesSnapshot Snapshot(string number, int revisionNo, DateOnly issueDate, SalesQuoteWriteDto input) => new(number, revisionNo, SellerName, BuyerName, ContactName,
			Lines.Select(p => new SalesSnapshotLine(p.Line.ProductId!.Value, p.Line.Sku, p.Sales.PartNumber, p.Line.Name, p.Line.Description, p.Line.Unit, p.Sales.SectionName, (int)p.Line.Quantity, p.Line.UnitPrice,
				p.Sales.ListPrice, p.Line.LineAmount, p.Line.IsRecurring, p.Sales.Taxable, p.Sales.TierFromQty, p.Sales.IsManualPrice, p.Sales.Reduction, p.Sales.DeliveryId, p.Sales.StartDays)).ToList(),
			Totals.Subtotal, TaxRate, Totals.TaxAmount, Totals.Total, Credit, Due, Totals.RecurringMonthly, PaymentTermName, QuoteRules.Normalize(input.ShipToAddress), QuoteRules.Normalize(input.CustomerNotes),
			issueDate, input.ExpiryDate!.Value, Code, Terms?.Id ?? 0, Terms?.Title ?? "", Terms?.Version ?? "", Terms?.Sha256 ?? "", AccessFeeNote, TaxLater);
	}

	public interface ISalesQuotePricer
	{
		/// <summary>
		/// Checks and calculates a quote body; stores nothing. <paramref name="documentId"/>: the quote being written, whose own code use and credit do not count.
		/// <paramref name="forSending"/>: inside the caller's transaction, lock the code row and then the account's credit rows before they are checked.
		/// </summary>
		Task<SalesPricing> PriceAsync(int sellerId, int userId, SalesQuoteWriteDto input, int? documentId, bool forSending, CancellationToken cancellationToken);
	}

	public sealed class SalesQuotePricer : ISalesQuotePricer
	{
		public SalesQuotePricer(IRepository repository, IDiscountRuleService discounts)
		{
			mRepository = repository;
			mDiscounts = discounts;
		}

		public async Task<SalesPricing> PriceAsync(int sellerId, int userId, SalesQuoteWriteDto input, int? documentId, bool forSending, CancellationToken cancellationToken)
		{
			var result = new SalesPricing { Today = await mDiscounts.TodayAsync(sellerId, cancellationToken) };
			var errors = result.Errors;
			Check(input, errors);
			if (errors.Count > 0) return result;
			var lines = input.Lines!;
			var buyerId = input.BuyerCompanyId;

			// The buyer: an account of the seller's book, and a person of it from the seller's Contacts that the caller can see.
			var account = await (from a in mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == sellerId && a.CompanyId == buyerId && a.CompanyId != sellerId).AsNoTracking()
								 join c in mRepository.GetQueryable<Company>(c => c.StatusId != CompanyStatus.Suspended && c.StatusId != CompanyStatus.Archived).AsNoTracking() on a.CompanyId equals c.Id
								 select new { c.Name, a.TaxExempt, a.DiscountPercent, a.PurchaseOrdersAllowed, a.FeeEnabled, a.FeeRate }).FirstOrDefaultAsync(cancellationToken);
			if (account == null) { errors["BuyerCompanyId"] = ["Choose one of your customer accounts."]; return result; }
			var contact = await (from l in mRepository.GetQueryable<CompanyUserContact>(l => l.OwnerCompanyId == sellerId && l.ContactCompanyId == buyerId && l.ContactUserId == input.BuyerContactUserId
									 && (l.OwnerUserId == null || l.OwnerUserId == userId)).AsNoTracking()
								 join u in mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking() on l.ContactUserId equals u.Id
								 join i0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i0.UserId into infos
								 from i in infos.DefaultIfEmpty()
								 select new { u.Email, u.DisplayName, u.FirstName, u.LastName, u.UserName, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName }).FirstOrDefaultAsync(cancellationToken);
			if (contact == null) { errors["BuyerContactUserId"] = ["Choose a contact of this account."]; return result; }
			result.BuyerName = account.Name;
			result.ContactName = QuoteRules.PersonName(contact.InfoFirst, contact.InfoLast, contact.DisplayName, contact.FirstName, contact.LastName, contact.UserName);
			result.ContactEmail = QuoteRules.Normalize(contact.Email);
			result.AccountDiscount = account.DiscountPercent;
			if (input.PaymentMethods is { } methods)
			{
				if (methods.Count == 0 || methods.Any(m => !QuotePayments.IsKnown(m))) errors["PaymentMethods"] = ["Tick at least one payment method."];
				else if (!account.PurchaseOrdersAllowed && methods.Contains(QuotePayMethod.PurchaseOrder)) errors["PaymentMethods"] = ["Purchase orders are not allowed for this account."];
			}
			result.BuyerFeeNote = await QuotePayments.FeeNoteAsync(mRepository, sellerId, account.FeeEnabled, account.FeeRate, cancellationToken);
			result.SellerName = await mRepository.GetQueryable<Company>(c => c.Id == sellerId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken) ?? "";
			result.PaymentTermName = await mRepository.GetQueryable<BillingPaymentTerm>(t => t.Id == input.PaymentTermId).AsNoTracking().Select(t => t.Name).FirstOrDefaultAsync(cancellationToken) ?? "";
			if (result.PaymentTermName.Length == 0) errors["PaymentTermId"] = ["Choose a payment term."];

			var versions = mRepository.GetQueryable<BillingTermsVersion>(v => v.SellerCompanyId == sellerId).AsNoTracking();
			if (input.TermsVersionId is { } chosen)
			{
				result.Terms = await versions.FirstOrDefaultAsync(v => v.Id == chosen, cancellationToken);
				if (result.Terms == null) errors["TermsVersionId"] = ["Choose one of your Terms of Sale versions."];
			}
			else result.Terms = await versions.OrderByDescending(v => v.Id).FirstOrDefaultAsync(cancellationToken);

			// The products of the lines, their catalog details and their volume prices.
			var ids = lines.Select(l => l.ProductId).Distinct().ToList();
			var products = await mRepository.GetQueryable<Product>(p => p.SellerCompanyId == sellerId && ids.Contains(p.Id) && p.IsActive).AsNoTracking().ToDictionaryAsync(p => p.Id, cancellationToken);
			for (var i = 0; i < lines.Count; i++)
				if (!products.ContainsKey(lines[i].ProductId)) errors[$"Lines[{i}].ProductId"] = ["Choose an active product of your catalog."];
			if (errors.Count > 0) return result;
			var categoryIds = products.Values.Select(p => p.CategoryId).Distinct().ToList();
			var recurringCategories = (await mRepository.GetQueryable<ProductCategory>(c => categoryIds.Contains(c.Id) && c.IsRecurring).AsNoTracking().Select(c => c.Id).ToListAsync(cancellationToken)).ToHashSet();
			var details = await mRepository.GetQueryable<BillingProductDetail>(d => ids.Contains(d.ProductId)).AsNoTracking().ToDictionaryAsync(d => d.ProductId, cancellationToken);
			var sectionIds = details.Values.Where(d => d.SectionId != null).Select(d => d.SectionId!.Value).Distinct().ToList();
			var sections = await mRepository.GetQueryable<BillingCatalogSection>(s => s.SellerCompanyId == sellerId && sectionIds.Contains(s.Id)).AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
			var tiers = (await mRepository.GetQueryable<PriceTier>(t => ids.Contains(t.ProductId)).AsNoTracking().ToListAsync(cancellationToken))
				.GroupBy(t => t.ProductId).ToDictionary(g => g.Key, g => g.Select(t => new DocumentRules.TierInfo(t.Id, t.PricingUnitId, t.FromQty, t.ToQty, t.RetailPrice)).ToList());

			// The code. Lock order: the quote (held by the caller), the code, the credits in Id order; then the checks.
			SalesRules.Code? code = null;
			if (PromotionRules.NormalizeCode(input.PromotionCode) is { Length: > 0 } name)
			{
				result.NamedCode = await mRepository.GetQueryable<BillingPromotionCode>(c => c.SellerCompanyId == sellerId && c.Code == name).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
				if (result.NamedCode != null && forSending)
				{
					var codeId = result.NamedCode.Id;
					await mRepository.DbContext.Set<BillingPromotionCode>().FromSql($"SELECT * FROM bill_promotion_code WHERE \"Id\" = {codeId} FOR UPDATE").AsNoTracking().ToListAsync(cancellationToken);
				}
			}
			if (forSending && input.UseCredit)
				await mRepository.DbContext.Set<BillingAccountCredit>().FromSql($"SELECT * FROM bill_account_credit WHERE \"SellerCompanyId\" = {sellerId} AND \"BuyerCompanyId\" = {buyerId} AND \"VoidedAt\" IS NULL ORDER BY \"Id\" FOR UPDATE").AsNoTracking().ToListAsync(cancellationToken);
			if (PromotionRules.NormalizeCode(input.PromotionCode).Length > 0)
			{
				var check = await mDiscounts.CheckCodeAsync(sellerId, input.PromotionCode, buyerId, documentId, cancellationToken);
				result.CodeProblem = check.Reason;
				// A code that does not exist cannot be stored with a draft.
				if (result.NamedCode == null) errors["PromotionCode"] = [check.Reason!];
				if (check.Code is { } accepted)
				{
					var limited = await mRepository.GetQueryable<BillingPromotionCodeSection>(s => s.PromotionCodeId == accepted.Id).AsNoTracking().Select(s => s.SectionId).ToListAsync(cancellationToken);
					code = new SalesRules.Code(accepted.Code, accepted.KindId, accepted.Value, accepted.AppliesToId, limited.ToHashSet());
					result.Code = accepted.Code;
				}
			}
			if (errors.Count > 0) return result;

			var units = lines.GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => (int)g.Sum(l => l.Quantity));
			var unpriced = new List<string>();
			for (var i = 0; i < lines.Count; i++)
			{
				var l = lines[i];
				var product = products[l.ProductId];
				var detail = details.GetValueOrDefault(l.ProductId);
				var recurring = DocumentRules.IsRecurringLine(recurringCategories.Contains(product.CategoryId), product.Unit);
				var price = SalesRules.Price(product.Price, tiers.GetValueOrDefault(l.ProductId) ?? [], units[l.ProductId], recurring, detail?.SectionId, l.ManualPrice, code, account.DiscountPercent);
				if (detail?.PriceNotSet == true && !unpriced.Contains(product.Name)) unpriced.Add(product.Name);
				var amount = DocumentRules.LineAmount(l.Quantity, price.UnitPrice);
				result.Lines.Add(new SalesPricedLine(
					new BillingDocumentLine
					{
						Position = i + 1, ProductId = product.Id, Sku = product.Sku, Name = product.Name, Description = QuoteRules.Normalize(product.Description), Unit = product.Unit,
						Quantity = l.Quantity, UnitPrice = price.UnitPrice, LineAmount = amount, IsRecurring = recurring,
					},
					new BillingSalesLine
					{
						CategoryId = product.CategoryId, SectionId = detail?.SectionId, SectionName = detail?.SectionId is { } sid ? sections.GetValueOrDefault(sid) : null, Group = detail?.Group, PartNumber = detail?.PartNumber,
						Taxable = detail?.Taxable ?? !CatalogRules.IsSubscription(product.CategoryId), DeliveryId = detail?.DeliveryId, RequiredProductId = detail?.RequiredProductId,
						StartDays = detail?.StartDays ?? CatalogLimits.DefaultStartDays, ListPrice = price.ListPrice, TierFromQty = price.TierFromQty, IsManualPrice = l.ManualPrice != null, Reduction = price.Reduction,
					}));
			}

			(result.TaxRate, result.TaxLater) = await InvoiceTaxes.QuoteRateAsync(mRepository, sellerId, account.TaxExempt, cancellationToken);
			result.Totals = SalesRules.Totals(result.Lines.Select(p => new SalesRules.MoneyLine(p.Line.LineAmount, p.Line.IsRecurring, p.Sales.Taxable, p.Line.Unit)).ToList(), result.TaxRate);
			result.CreditLeft = await mDiscounts.CreditLeftAsync(sellerId, buyerId, documentId, cancellationToken);
			result.Credit = input.UseCredit ? Math.Max(0m, Math.Min(result.CreditLeft, result.Totals.Total)) : 0m;

			foreach (var n in unpriced) result.Problems.Add($"{n}: {CatalogRules.NoPriceYet}");
			if (result.Terms == null) result.Problems.Add("Add your Terms of Sale before you send a quote.");
			if (result.ContactEmail == null) result.Problems.Add($"{result.ContactName} has no email address.");
			if (input.ExpiryDate < result.Today) result.Problems.Add("The expiry date has passed. Pick a later one.");
			if (result.CodeProblem != null) result.Problems.Add(result.CodeProblem);

			var required = result.Lines.Where(p => p.Sales.RequiredProductId != null).Select(p => p.Sales.RequiredProductId!.Value).Distinct().ToList();
			var planNames = required.Count == 0 ? [] : await mRepository.GetQueryable<Product>(p => p.SellerCompanyId == sellerId && required.Contains(p.Id)).AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
			result.Warnings.AddRange(SalesRules.PlanWarnings(result.Lines.Select(p => new SalesRules.PlanLine(p.Line.ProductId!.Value, p.Line.Name, (int)p.Line.Quantity, p.Sales.RequiredProductId,
				p.Sales.CategoryId == ProductCategory.Hardware)).ToList(), planNames));
			return result;
		}

		/// <summary>The field errors of the body, before anything is read.</summary>
		private static void Check(SalesQuoteWriteDto d, Dictionary<string, string[]> errors)
		{
			void Bad(string key, string message) => errors.TryAdd(key, [message]);
			if (d.BuyerCompanyId <= 0) Bad("BuyerCompanyId", "Choose the customer account.");
			if (d.BuyerContactUserId <= 0) Bad("BuyerContactUserId", "Choose the contact.");
			if (d.ExpiryDate is not { } expiry || expiry.Year < QuoteLimits.FirstYear || expiry.Year > QuoteLimits.LastYear) Bad("ExpiryDate", "Enter the last day the quote is valid.");
			if (d.CustomerNotes?.Trim().Length > QuoteLimits.Notes) Bad("CustomerNotes", $"At most {QuoteLimits.Notes} characters.");
			if (d.InternalNotes?.Trim().Length > QuoteLimits.Notes) Bad("InternalNotes", $"At most {QuoteLimits.Notes} characters.");
			if (d.ShipToAddress?.Trim().Length > OrderLimits.ShipToAddress) Bad("ShipToAddress", $"At most {OrderLimits.ShipToAddress} characters.");
			if (d.PromotionCode?.Trim().Length > DiscountLimits.Code) Bad("PromotionCode", $"At most {DiscountLimits.Code} characters.");
			if (d.Lines is not { Count: > 0 } lines) { Bad("Lines", "Add at least one item."); return; }
			if (lines.Count > QuoteLimits.MaxLines) { Bad("Lines", $"A quote may have at most {QuoteLimits.MaxLines} lines."); return; }
			for (var i = 0; i < lines.Count; i++)
			{
				var l = lines[i];
				if (l == null) { Bad($"Lines[{i}]", "A line must not be empty."); continue; }
				if (l.ProductId <= 0) Bad($"Lines[{i}].ProductId", "Choose an item.");
				if (l.Quantity < 1 || l.Quantity > QuoteLimits.MaxQuantity || decimal.Truncate(l.Quantity) != l.Quantity) Bad($"Lines[{i}].Quantity", "Enter a whole number from 1.");
				if (l.ManualPrice is { } price && (price < 0 || price > QuoteLimits.MaxPrice || decimal.Round(price, 2) != price)) Bad($"Lines[{i}].ManualPrice", "From 0 to 1,000,000.00 with at most 2 decimals.");
			}
		}

		private readonly IRepository mRepository;
		private readonly IDiscountRuleService mDiscounts;
	}
}
