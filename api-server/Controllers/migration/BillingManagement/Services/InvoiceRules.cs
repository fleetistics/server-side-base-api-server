using System.ComponentModel.DataAnnotations;
using db_model.BillingManagement;
using Npgsql;

namespace api_server.BillingManagement
{
	/// <summary>The rules of the invoice, payment, run and list bodies: field validation (one check returns every error at once), the constraint mapping and the snapshot cut. Pure.</summary>
	public static class InvoiceRules
	{
		public const string FilterAll = "all";
		public const string FilterPaidMonth = "paid-month";
		public const string KindOneTime = "one-time";
		public const string KindMonthly = "monthly";

		public static readonly string[] Statuses = [FilterAll, "draft", "open", "partial", "past-due", "paid", "void", "closed", "unpaid", FilterPaidMonth];
		public const string SortDate = "date";
		public const string SortDue = "due";
		public const string SortAmount = "amount";
		public const string SortCustomer = "customer";
		public static readonly string[] Sorts = [SortDate, SortDue, SortAmount, SortCustomer];
		/// <summary>The largest amount a payment may have: the largest possible total (100 lines of 1,000,000 x 1,000,000).</summary>
		public const decimal MaxAmount = 100_000_000_000_000m;

		public static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		public static bool YearOk(DateOnly date) => date.Year >= QuoteLimits.FirstYear && date.Year <= QuoteLimits.LastYear;

		public static IEnumerable<ValidationResult> Check(InvoiceListQuery q)
		{
			foreach (var e in Text(q.Search, "Search", InvoiceLimits.Search)) yield return e;
			if (q.Status != null && !Statuses.Contains(q.Status)) yield return new ValidationResult("Status must be all, draft, open, partial, past-due, paid, void, closed, unpaid or paid-month.", ["Status"]);
			if (q.Kind != null && q.Kind != KindOneTime && q.Kind != KindMonthly) yield return new ValidationResult("Kind must be one-time or monthly.", ["Kind"]);
			if (q.Sort != null && !Sorts.Contains(q.Sort)) yield return new ValidationResult("Sort must be date, due, amount or customer.", ["Sort"]);
			if (q.Page < 1) yield return new ValidationResult("Page must be 1 or more.", ["Page"]);
			if (q.PageSize < 1 || q.PageSize > InvoiceLimits.MaxPageSize) yield return new ValidationResult($"PageSize must be between 1 and {InvoiceLimits.MaxPageSize}.", ["PageSize"]);
		}

		public static IEnumerable<ValidationResult> Check(InvoiceCreateDto d)
		{
			if (d.BuyerCompanyId <= 0) yield return new ValidationResult("BuyerCompanyId is required.", ["BuyerCompanyId"]);
			if (d.BuyerContactUserId <= 0) yield return new ValidationResult("BuyerContactUserId is required.", ["BuyerContactUserId"]);
		}

		public static IEnumerable<ValidationResult> Check(InvoicePutDto d)
		{
			if (d.Version is not > 0) yield return new ValidationResult("Version is required and must be the Version of the invoice as loaded.", ["Version"]);
			if (d.BuyerCompanyId <= 0) yield return new ValidationResult("BuyerCompanyId is required.", ["BuyerCompanyId"]);
			if (d.BuyerContactUserId <= 0) yield return new ValidationResult("BuyerContactUserId is required.", ["BuyerContactUserId"]);
			if (d.PaymentTermId < 1 || d.PaymentTermId > 5) yield return new ValidationResult("PaymentTermId must be 1 to 5.", ["PaymentTermId"]);
			if (d.DiscountPercent < 0 || d.DiscountPercent > 100) yield return new ValidationResult("DiscountPercent must be between 0 and 100.", ["DiscountPercent"]);
			else if (decimal.Round(d.DiscountPercent, 2) != d.DiscountPercent) yield return new ValidationResult("DiscountPercent may have at most 2 decimals.", ["DiscountPercent"]);
			if (d.ShippingCost < 0 || d.ShippingCost > OrderLimits.MaxShipping) yield return new ValidationResult("ShippingCost must be between 0 and 1,000,000.00.", ["ShippingCost"]);
			else if (decimal.Round(d.ShippingCost, 2) != d.ShippingCost) yield return new ValidationResult("ShippingCost may have at most 2 decimals.", ["ShippingCost"]);
			foreach (var e in Text(d.CustomerNotes, "CustomerNotes", QuoteLimits.Notes)) yield return e;
			foreach (var e in Text(d.InternalNotes, "InternalNotes", QuoteLimits.Notes)) yield return e;

			var lines = d.Lines;
			if (lines == null || lines.Count == 0) { yield return new ValidationResult("An invoice needs at least one line.", ["Lines"]); yield break; }
			if (lines.Count > QuoteLimits.MaxLines) { yield return new ValidationResult($"An invoice may have at most {QuoteLimits.MaxLines} lines.", ["Lines"]); yield break; }
			for (var i = 0; i < lines.Count; i++)
			{
				var l = lines[i];
				if (l == null) { yield return new ValidationResult("A line must not be null.", [$"Lines[{i}]"]); continue; }
				if (l.ProductId is <= 0) yield return new ValidationResult("ProductId must be above 0.", [$"Lines[{i}].ProductId"]);
				foreach (var e in Text(l.Name, $"Lines[{i}].Name", ProductLimits.Name)) yield return e;
				foreach (var e in Text(l.Description, $"Lines[{i}].Description", QuoteLimits.LineDescription)) yield return e;
				foreach (var e in Text(l.Unit, $"Lines[{i}].Unit", ProductLimits.Unit)) yield return e;
				if (l.Quantity <= 0 || l.Quantity > QuoteLimits.MaxQuantity) yield return new ValidationResult("Quantity must be above 0 and at most 1,000,000.", [$"Lines[{i}].Quantity"]);
				else if (decimal.Round(l.Quantity, 2) != l.Quantity) yield return new ValidationResult("Quantity may have at most 2 decimals.", [$"Lines[{i}].Quantity"]);
				if (l.UnitPrice < 0 || l.UnitPrice > QuoteLimits.MaxPrice) yield return new ValidationResult("UnitPrice must be between 0 and 1,000,000.00.", [$"Lines[{i}].UnitPrice"]);
				else if (decimal.Round(l.UnitPrice, 2) != l.UnitPrice) yield return new ValidationResult("UnitPrice may have at most 2 decimals.", [$"Lines[{i}].UnitPrice"]);
			}
		}

		public static IEnumerable<ValidationResult> Check(InvoiceIssueDto d)
		{
			if (d.Version is not > 0) yield return new ValidationResult("Version is required and must be the Version of the invoice as loaded.", ["Version"]);
			if (d.IssueDate is { } date && !YearOk(date)) yield return new ValidationResult($"IssueDate must be in the years {QuoteLimits.FirstYear} to {QuoteLimits.LastYear}.", ["IssueDate"]);
		}

		public static IEnumerable<ValidationResult> Check(InvoiceReasonDto d)
		{
			var reason = Normalize(d.Reason);
			if (reason == null) yield return new ValidationResult("Reason is required.", ["Reason"]);
			else foreach (var e in Text(d.Reason, "Reason", InvoiceLimits.Reason)) yield return e;
		}

		public static IEnumerable<ValidationResult> Check(PaymentCreateDto d)
		{
			if (d.Amount <= 0 || d.Amount > MaxAmount) yield return new ValidationResult("Amount must be above 0.", ["Amount"]);
			else if (decimal.Round(d.Amount, 2) != d.Amount) yield return new ValidationResult("Amount may have at most 2 decimals.", ["Amount"]);
			if (d.PaymentDate is { } date && !YearOk(date)) yield return new ValidationResult($"PaymentDate must be in the years {QuoteLimits.FirstYear} to {QuoteLimits.LastYear}.", ["PaymentDate"]);
			if (d.MethodId <= 0) yield return new ValidationResult("MethodId is required.", ["MethodId"]);
			foreach (var e in Text(d.Reference, "Reference", InvoiceLimits.PaymentReference)) yield return e;
			foreach (var e in Text(d.Note, "Note", InvoiceLimits.PaymentNote)) yield return e;
		}

		public static IEnumerable<ValidationResult> Check(RecurringRunDto d)
		{
			if (!YearOk(d.Month)) yield return new ValidationResult($"Month must be in the years {QuoteLimits.FirstYear} to {QuoteLimits.LastYear}.", ["Month"]);
		}

		/// <summary>The unique index on the source order decides a double invoice from one order.</summary>
		public static InvoiceOutcome? MapConstraint(PostgresException pg) => (pg.SqlState, pg.ConstraintName) switch
		{
			(PostgresErrorCodes.UniqueViolation, "UX_bill_document_source_order") => InvoiceOutcome.OrderAlreadyInvoiced,
			_ => null,
		};

		/// <summary>The issue-time copy of a text, trimmed and cut to the column's length so Issue never fails on it. Null stays null; blank becomes null.</summary>
		public static string? Cut(string? value, int max)
		{
			var t = Normalize(value);
			return t == null ? null : t.Length <= max ? t : t[..max];
		}

		/// <summary>"Street, City, State Zip" from the parts that exist; null when none does.</summary>
		public static string? Address(string? street, string? city, string? state, string? zip)
		{
			var tail = string.Join(' ', new[] { Normalize(state), Normalize(zip) }.Where(s => s != null));
			var parts = new[] { Normalize(street), Normalize(city), tail.Length == 0 ? null : tail }.Where(s => s != null);
			var text = string.Join(", ", parts);
			return text.Length == 0 ? null : text;
		}

		/// <summary>Optional text: UTF-16 length after trimming; the raw input is capped at limit + slack so a huge body is refused before it is trimmed.</summary>
		private static IEnumerable<ValidationResult> Text(string? raw, string field, int limit)
		{
			if (raw == null) yield break;
			var key = field.Split('.').Last();
			if (raw.Length > limit + QuoteLimits.RawSlack || raw.Trim().Length > limit) yield return new ValidationResult($"{key} must be at most {limit} characters.", [field]);
		}
	}
}
