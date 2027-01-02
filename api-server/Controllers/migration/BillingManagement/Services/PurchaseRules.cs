using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The rules of the buyer pages and the seller analytics (item 16): query checks (one check returns every error at once), the visibility predicates that decide which documents a buyer may see,
	/// the shown statuses, the next bill month, the payment-issue stage and the CSV field escape. Pure: no database.
	/// </summary>
	public static class PurchaseRules
	{
		public const string FilterAll = "all";
		/// <summary>Invoices with a balance above 0.</summary>
		public const string FilterUnpaid = "unpaid";
		/// <summary>Invoices with a payment counted in "paid this year".</summary>
		public const string FilterPaidYear = "paid-year";
		public static readonly string[] InvoiceStatuses = [FilterAll, "open", "partial", "past-due", "paid", "void", "closed", FilterUnpaid, FilterPaidYear];
		public static readonly string[] InvoiceSources = ["order", "recurring", "manual"];
		public static readonly string[] InvoiceSorts = ["date", "due", "amount", "seller"];
		public static readonly string[] ChargeStatuses = [FilterAll, "active", "stopped"];
		public static readonly string[] ChargeSorts = ["account", "service", "amount", "since"];
		public static readonly string[] Stages = [FilterAll, StagePastDue, StageSerious, StageCritical, StageSuspended, StageWatch, StageResolved];
		public static readonly int[] Ranges = [3, 6, 12];

		public const string StagePastDue = "past-due";
		public const string StageSerious = "serious";
		public const string StageCritical = "critical";
		public const string StageSuspended = "suspended";
		public const string StageWatch = "watch";
		/// <summary>Payment issues marked as resolved.</summary>
		public const string StageResolved = "resolved";

		public const string QuoteRequested = "requested";
		public const string QuoteSent = "sent";
		public const string QuoteExpired = "expired";
		public const string QuoteAccepted = "accepted";
		public const string QuoteDeclined = "declined";

		public const string QuoteWithdrawn = "withdrawn";
		public const string PeriodMonth = "month";
		public const string PeriodYear = "year";

		// ---- Visibility: what a buyer may see (spec section 3). Expression-typed, so they compose into queries. ----

		/// <summary>Sent, Accepted and Declined quotes, and a Draft only when it is the buyer's own Quick Order request.</summary>
		public static readonly Expression<Func<BillingDocument, bool>> QuoteVisible = d => d.DocumentTypeId == BillingDocumentType.Quote && d.ContextId == BillingDocumentContext.Platform
			&& (d.StatusId == BillingDocumentStatus.Sent || d.StatusId == BillingDocumentStatus.Accepted || d.StatusId == BillingDocumentStatus.Declined || (d.StatusId == BillingDocumentStatus.Draft && d.IsCustomerRequest));

		public static readonly Expression<Func<BillingDocument, bool>> OrderVisible = d => d.DocumentTypeId == BillingDocumentType.Order;

		/// <summary>Issued, void-after-issue and closed invoices. A draft, and a draft that was voided (never issued), are not shown.</summary>
		public static readonly Expression<Func<BillingDocument, bool>> InvoiceVisible = d => d.DocumentTypeId == BillingDocumentType.Invoice
			&& (d.StatusId == BillingDocumentStatus.Issued || d.StatusId == BillingDocumentStatus.Void || d.StatusId == BillingDocumentStatus.Closed) && d.IssuedAt != null;

		// ---- Query checks ----

		public static IEnumerable<ValidationResult> Check(PurchaseInvoiceListQuery q)
		{
			if (q.Search != null && q.Search.Trim().Length > InvoiceLimits.Search) yield return new ValidationResult($"Search must be at most {InvoiceLimits.Search} characters.", ["Search"]);
			if (q.Status != null && !InvoiceStatuses.Contains(q.Status)) yield return new ValidationResult("Status must be all, open, partial, past-due, paid, void, closed, unpaid or paid-year.", ["Status"]);
			if (q.Source != null && !InvoiceSources.Contains(q.Source)) yield return new ValidationResult("Source must be order, recurring or manual.", ["Source"]);
			if (q.Sort != null && !InvoiceSorts.Contains(q.Sort)) yield return new ValidationResult("Sort must be date, due, amount or seller.", ["Sort"]);
			if (q.Page < 1) yield return new ValidationResult("Page must be 1 or more.", ["Page"]);
			if (q.PageSize < 1 || q.PageSize > InvoiceLimits.MaxPageSize) yield return new ValidationResult($"PageSize must be between 1 and {InvoiceLimits.MaxPageSize}.", ["PageSize"]);
		}

		public static IEnumerable<ValidationResult> Check(RecurringChargeListQuery q)
		{
			if (q.Search != null && q.Search.Trim().Length > InvoiceLimits.Search) yield return new ValidationResult($"Search must be at most {InvoiceLimits.Search} characters.", ["Search"]);
			if (q.Status != null && !ChargeStatuses.Contains(q.Status)) yield return new ValidationResult("Status must be all, active or stopped.", ["Status"]);
			if (q.Sort != null && !ChargeSorts.Contains(q.Sort)) yield return new ValidationResult("Sort must be account, service, amount or since.", ["Sort"]);
			if (q.Page < 1) yield return new ValidationResult("Page must be 1 or more.", ["Page"]);
			if (q.PageSize < 1 || q.PageSize > InvoiceLimits.MaxPageSize) yield return new ValidationResult($"PageSize must be between 1 and {InvoiceLimits.MaxPageSize}.", ["PageSize"]);
		}

		public static IEnumerable<ValidationResult> Check(PaymentIssuesQuery q)
		{
			if (q.Search != null && q.Search.Trim().Length > InvoiceLimits.Search) yield return new ValidationResult($"Search must be at most {InvoiceLimits.Search} characters.", ["Search"]);
			if (q.Stage != null && !Stages.Contains(q.Stage)) yield return new ValidationResult("Stage must be all, past-due, serious, critical, suspended, watch or resolved.", ["Stage"]);
		}

		public static IEnumerable<ValidationResult> Check(BillingDashboardQuery q)
		{
			if (!Ranges.Contains(q.Range)) yield return new ValidationResult("Range must be 3, 6 or 12.", ["Range"]);
		}

		public static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		// ---- Shown statuses ----

		/// <summary>The status a buyer reads on a quote. A draft that is visible at all is the buyer's own request.</summary>
		public static string QuoteShown(short statusId, DateOnly? expiryDate, DateOnly today) => statusId switch
		{
			BillingDocumentStatus.Draft => QuoteRequested,
			BillingDocumentStatus.Accepted => QuoteAccepted,
			BillingDocumentStatus.Declined => QuoteDeclined,
			_ => DocumentRules.IsExpired(statusId, expiryDate, today) ? QuoteExpired : QuoteSent,
		};

		public static string OrderShown(short statusId) => statusId switch
		{
			BillingDocumentStatus.Completed => "completed",
			BillingDocumentStatus.Cancelled => "cancelled",
			_ => "open",
		};

		public static string SourceKindOf(int? sourceOrderId, DateOnly? billedMonth) => sourceOrderId != null ? "order" : billedMonth != null ? "recurring" : "manual";

		// ---- Recurring charges ----

		/// <summary>An active charge is one that was not stopped: the same rule for a query and for a read row.</summary>
		public static readonly Expression<Func<db_model.BillingManagement.BillingRecurringCharge, bool>> ChargeIsActive = c => c.StoppedFrom == null;
		public static bool IsActiveCharge(DateOnly? stoppedFrom) => stoppedFrom == null;

		/// <summary>year when the unit ends in /yr (the rule of <see cref="DocumentRules.MonthlyOf"/>), else month.</summary>
		public static string PeriodOf(string? unit) => unit != null && unit.Trim().EndsWith("/yr", StringComparison.OrdinalIgnoreCase) ? PeriodYear : PeriodMonth;

		/// <summary>The first month from the start with no claim and in no pause (a month once stopped is never billed); null for a stopped charge. Older plans have no pauses.</summary>
		public static DateOnly? NextBill(DateOnly startMonth, DateOnly? stoppedFrom, ICollection<DateOnly> claimedMonths, IEnumerable<db_model.BillingManagement.BillingRecurringPause>? pauses = null)
		{
			if (stoppedFrom != null) return null;
			var month = startMonth;
			while (true)
			{
				if (claimedMonths.Contains(month)) month = month.AddMonths(1);
				else if (pauses?.FirstOrDefault(p => p.FromMonth <= month && (p.ToMonth == null || month < p.ToMonth)) is { } pause)
				{
					if (pause.ToMonth is not { } end) return null;
					month = end;
				}
				else return month;
			}
		}

		// ---- Payment issues ----

		public static string StageOf(int oldestDaysPastDue, bool isSuspended) =>
			isSuspended ? StageSuspended : oldestDaysPastDue <= 30 ? StagePastDue : oldestDaysPastDue <= 60 ? StageSerious : StageCritical;

		// ---- CSV ----

		public const string CsvHeader = "Charge,Account,Service,SKU,Quantity,Period,Amount,Monthly amount,Since,Next bill,Status,Order";

		/// <summary>A CSV field: a leading = + - or @ gets a ' in front (spreadsheet formulas), then a field with a comma, quote or line break is quoted.</summary>
		public static string CsvField(string? value)
		{
			var s = value ?? "";
			if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@')) s = "'" + s;
			return s.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
		}

		public static string CsvMoney(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

		public static string CsvDate(DateOnly? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

		public static string CsvRow(RecurringChargeRowDto r) => string.Join(',',
			r.Id.ToString(CultureInfo.InvariantCulture), CsvField(r.BuyerName), CsvField(r.Name), CsvField(r.Sku), r.Quantity.ToString("0.##", CultureInfo.InvariantCulture), r.Period, CsvMoney(r.Amount),
			CsvMoney(r.MonthlyAmount), CsvDate(r.StartMonth), CsvDate(r.NextBill), r.IsActive ? "Active" : "Stopped", CsvField(r.OrderNumber));

		/// <summary>The file: a byte-order mark, the header and one row per charge.</summary>
		public static byte[] CsvFile(IEnumerable<RecurringChargeRowDto> rows)
		{
			var sb = new StringBuilder();
			sb.Append(CsvHeader).Append("\r\n");
			foreach (var r in rows) sb.Append(CsvRow(r)).Append("\r\n");
			return new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
		}
	}
}
