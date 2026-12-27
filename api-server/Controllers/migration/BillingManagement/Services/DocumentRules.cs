using System.Globalization;

namespace api_server.BillingManagement
{
	/// <summary>Rules shared by every billing document type: money rounding, totals, the tax rate setting, number format, the stale-edit token. Pure.</summary>
	public static class DocumentRules
	{
		/// <summary>Two decimals, half away from zero (the same rule as PostgreSQL's round(numeric, 2)).</summary>
		public static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

		public static decimal LineAmount(decimal quantity, decimal unitPrice) => Round2(quantity * unitPrice);

		/// <summary>Tax of a subtotal; <paramref name="ratePercent"/> is a percent (7.5 means 7.5 %). The one place that divides by 100.</summary>
		public static decimal TaxOf(decimal subtotal, decimal ratePercent) => Round2(subtotal * ratePercent / 100m);

		/// <summary>One document line for the money rules: its rounded amount, whether it is recurring and its unit text (to tell /yr from /mo).</summary>
		public readonly record struct MoneyLine(decimal Amount, bool IsRecurring, string Unit);

		/// <summary>The figures of a document, every type. Quotes have no discount (stored null) and no shipping.</summary>
		public readonly record struct DocumentTotals(decimal Subtotal, decimal DiscountAmount, decimal TaxAmount, decimal Total, decimal RecurringMonthly);

		/// <summary>
		/// Subtotal = sum of the one-time lines; discount = round(subtotal x percent / 100); taxable = subtotal - discount + shipping (exact); tax = round(taxable x rate / 100); total = taxable + tax.
		/// Recurring lines are outside all of it and add up to <c>RecurringMonthly</c> (<see cref="MonthlyOf"/>).
		/// </summary>
		public static DocumentTotals Totals(IReadOnlyCollection<MoneyLine> lines, decimal discountPercent, decimal shippingCost, decimal ratePercent)
		{
			var subtotal = lines.Where(l => !l.IsRecurring).Sum(l => l.Amount);
			var discount = Round2(subtotal * discountPercent / 100m);
			var taxable = subtotal - discount + shippingCost;
			var tax = TaxOf(taxable, ratePercent);
			var monthly = lines.Where(l => l.IsRecurring).Sum(l => MonthlyOf(l.Amount, l.Unit));
			return new DocumentTotals(subtotal, discount, tax, taxable + tax, monthly);
		}

		/// <summary>A line is recurring when its category is, or its unit (trimmed, case-insensitive) ends with /mo or /yr. Decided once, when the line is made from a product; copied afterwards.</summary>
		public static bool IsRecurringLine(bool categoryIsRecurring, string? unit)
		{
			if (categoryIsRecurring) return true;
			var u = unit?.Trim() ?? "";
			return u.EndsWith("/mo", StringComparison.OrdinalIgnoreCase) || u.EndsWith("/yr", StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>The monthly amount of a recurring line: a yearly unit (/yr) divides by 12 and rounds, anything else is already monthly.</summary>
		public static decimal MonthlyOf(decimal lineAmount, string? unit) =>
			(unit?.Trim() ?? "").EndsWith("/yr", StringComparison.OrdinalIgnoreCase) ? Round2(lineAmount / 12m) : lineAmount;

		/// <summary>One retail tier of a product, as the price rule reads it.</summary>
		public readonly record struct TierInfo(int Id, short PricingUnitId, int FromQty, int? ToQty, decimal RetailPrice);

		/// <summary>
		/// The retail price of a quantity. The unit is the given one, else the lowest unit id among the tiers. A tier matches when FromQty &lt;= quantity &lt;= ToQty (null = no limit); several (old data) take the
		/// highest FromQty, then the lowest id. No match, or no tiers, gives the list price. Wholesale is never read.
		/// </summary>
		public static decimal TierPrice(decimal listPrice, IReadOnlyCollection<TierInfo> tiers, decimal quantity, short? pricingUnitId)
		{
			if (tiers.Count == 0) return listPrice;
			var unit = pricingUnitId ?? tiers.Min(t => t.PricingUnitId);
			var match = tiers.Where(t => t.PricingUnitId == unit && t.FromQty <= quantity && (t.ToQty == null || quantity <= t.ToQty)).OrderByDescending(t => t.FromQty).ThenBy(t => t.Id).Select(t => (TierInfo?)t).FirstOrDefault();
			return match?.RetailPrice ?? listPrice;
		}

		/// <summary>False when the product has tiers and none uses the given unit (the caller raises a field error); true otherwise, also for no tiers or no unit.</summary>
		public static bool UnitUsable(IReadOnlyCollection<TierInfo> tiers, short? pricingUnitId) =>
			pricingUnitId == null || tiers.Count == 0 || tiers.Any(t => t.PricingUnitId == pricingUnitId);

		/// <summary>"Q-2026-0001": at least four digits, more when the counter passes 9999.</summary>
		public static string FormatNumber(string prefix, int year, int number) => $"{prefix}-{year}-{number:D4}";

		/// <summary>The stale-edit token: unix microseconds of the UTC LatestUpdate. PostgreSQL keeps microseconds, so the round trip is exact (the JSON DateTime has whole seconds only).</summary>
		public static long VersionOf(DateTime latestUpdate) => (DateTime.SpecifyKind(latestUpdate, DateTimeKind.Utc).Ticks - DateTime.UnixEpoch.Ticks) / 10;

		/// <summary>
		/// Reads the taxRate setting text ("7.5"). A missing, unparsable, negative, 100-or-more or more-than-3-decimals value counts as not set (rate 0).
		/// </summary>
		public static (decimal Rate, bool IsSet) TaxRateFrom(string? value)
		{
			if (string.IsNullOrWhiteSpace(value)) return (0m, false);
			if (!decimal.TryParse(value.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var rate)) return (0m, false);
			if (rate < 0 || rate >= 100 || decimal.Round(rate, 3) != rate) return (0m, false);
			return (rate, true);
		}

		/// <summary>A Sent quote whose expiry date is before today (the seller's calendar day). Expired is derived, never stored.</summary>
		public static bool IsExpired(short statusId, DateOnly? expiryDate, DateOnly today) =>
			statusId == db_model.BillingManagement.BillingDocumentStatus.Sent && expiryDate is { } expiry && expiry < today;

		// ---- Invoices (item 15) ----

		/// <summary>Days from the issue date to the due date, by item 14's payment term id (a code map; the term table has no days column). An unknown id counts as Net 30.</summary>
		public static int TermDays(short paymentTermId) => paymentTermId switch
		{
			db_model.BillingManagement.BillingPaymentTerm.DueOnReceipt => 0,
			db_model.BillingManagement.BillingPaymentTerm.Net15 => 15,
			db_model.BillingManagement.BillingPaymentTerm.Net30 => 30,
			db_model.BillingManagement.BillingPaymentTerm.Net45 => 45,
			db_model.BillingManagement.BillingPaymentTerm.Net60 => 60,
			_ => 30,
		};

		public static DateOnly DueDate(DateOnly issueDate, short paymentTermId) => issueDate.AddDays(TermDays(paymentTermId));

		public const string ShownDraft = "draft";
		public const string ShownOpen = "open";
		public const string ShownPartial = "partial";
		public const string ShownPaid = "paid";
		public const string ShownPastDue = "past-due";
		public const string ShownVoid = "void";
		public const string ShownClosed = "closed";

		/// <summary>The shown status of an invoice, computed on read. Past due = balance above 0 and due date before today (paid in part or not).</summary>
		public static string ShownStatus(short statusId, decimal total, decimal paid, decimal writtenOff, DateOnly? dueDate, DateOnly today)
		{
			if (statusId == db_model.BillingManagement.BillingDocumentStatus.Void) return ShownVoid;
			if (statusId == db_model.BillingManagement.BillingDocumentStatus.Closed) return ShownClosed;
			if (statusId != db_model.BillingManagement.BillingDocumentStatus.Issued) return ShownDraft;
			if (total - paid - writtenOff <= 0) return ShownPaid;
			if (dueDate is { } due && due < today) return ShownPastDue;
			return paid > 0 ? ShownPartial : ShownOpen;
		}

		/// <summary>Balance of an invoice: what is still owed. Draft and void invoices owe nothing.</summary>
		public static decimal BalanceOf(short statusId, decimal total, decimal paid, decimal writtenOff) =>
			statusId == db_model.BillingManagement.BillingDocumentStatus.Issued ? total - paid - writtenOff : 0m;

		/// <summary>The aging bucket of an open balance: 0 current (not past due), 1 for 1-30 days, 2 for 31-60, 3 for 61-90, 4 for over 90.</summary>
		public static int AgeBucket(int daysPastDue) => daysPastDue <= 0 ? 0 : daysPastDue <= AgeFirstDays ? 1 : daysPastDue <= AgeSecondDays ? 2 : daysPastDue <= AgeThirdDays ? 3 : 4;

		/// <summary>The most days past due of the first three buckets.</summary>
		public const int AgeFirstDays = 30, AgeSecondDays = 60, AgeThirdDays = 90;

		public static DateOnly FirstOfMonth(DateOnly date) => new(date.Year, date.Month, 1);
	}
}
