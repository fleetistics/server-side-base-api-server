using System.Globalization;
using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The monthly billing of sales plans (a recurring charge whose order line has a <c>bill_sales_line</c> row): what is due, and the invoice lines made of it.
	/// The run and the preview both use this, so the preview shows what the run makes.
	/// </summary>
	public static class SalesBilling
	{
		/// <summary>One thing not yet billed: a full month (<see cref="From"/> = its first day) or the days before the first full month (<see cref="From"/> = the start day).</summary>
		public sealed class Due
		{
			public int ChargeId { get; set; }
			public int BuyerCompanyId { get; set; }
			public DateOnly From { get; set; }
			public bool IsFirstDays { get; set; }
		}

		public sealed record Line(BillingDocumentLine Document, Due Item, DateOnly To, bool IsLate);

		/// <summary>
		/// Everything due for the seller's sales plans up to <paramref name="month"/>, for plans that have started by that month. A month is due from the start month while it has no claim, is
		/// before the stop and in no pause. The first days are due once, on their own, when no pause covers the month of the start day: only a stop or a cancellation made in that month or
		/// earlier means they are not billed. A cancellation pauses like a stop; an order cancelled before pauses were recorded is billed nothing. <paramref name="buyerId"/> 0 = every buyer.
		/// </summary>
		public static Task<List<Due>> DueAsync(IRepository repository, int sellerId, DateOnly month, int buyerId, CancellationToken cancellationToken)
		{
			var cancelled = BillingDocumentStatus.Cancelled;
			return repository.DbContext.Database.SqlQuery<Due>($"""
				WITH plan AS (
					SELECT c."Id", c."BuyerCompanyId", c."StartMonth", c."StoppedFrom", p."BillingStartDate", p."FirstDaysBilled"
					FROM bill_recurring_charge c
					JOIN bill_sales_line s ON s."LineId" = c."OrderLineId"
					JOIN bill_document o ON o."Id" = c."OrderId"
					LEFT JOIN bill_order_line_progress p ON p."LineId" = c."OrderLineId"
					WHERE c."SellerCompanyId" = {sellerId} AND c."StartMonth" <= {month} AND ({buyerId} = 0 OR c."BuyerCompanyId" = {buyerId})
						AND (o."StatusId" <> {cancelled} OR EXISTS (SELECT 1 FROM bill_recurring_pause z WHERE z."ChargeId" = c."Id"))
				)
				SELECT plan."Id" AS "ChargeId", plan."BuyerCompanyId", CAST(m AS date) AS "From", FALSE AS "IsFirstDays"
				FROM plan CROSS JOIN LATERAL generate_series(CAST(plan."StartMonth" AS timestamp), CAST({month} AS timestamp), interval '1 month') AS m
				WHERE (plan."StoppedFrom" IS NULL OR plan."StoppedFrom" > CAST(m AS date))
					AND NOT EXISTS (SELECT 1 FROM bill_recurring_charge_month x WHERE x."ChargeId" = plan."Id" AND x."Month" = CAST(m AS date))
					AND NOT EXISTS (SELECT 1 FROM bill_recurring_pause z WHERE z."ChargeId" = plan."Id" AND z."FromMonth" <= CAST(m AS date) AND (z."ToMonth" IS NULL OR CAST(m AS date) < z."ToMonth"))
				UNION ALL
				SELECT plan."Id", plan."BuyerCompanyId", plan."BillingStartDate", TRUE
				FROM plan
				WHERE plan."BillingStartDate" IS NOT NULL AND EXTRACT(DAY FROM plan."BillingStartDate") <> 1 AND NOT plan."FirstDaysBilled"
					AND NOT EXISTS (SELECT 1 FROM bill_recurring_first_days f WHERE f."ChargeId" = plan."Id")
					AND NOT EXISTS (SELECT 1 FROM bill_recurring_pause z WHERE z."ChargeId" = plan."Id" AND z."FromMonth" <= CAST(date_trunc('month', CAST(plan."BillingStartDate" AS timestamp)) AS date)
						AND (z."ToMonth" IS NULL OR CAST(date_trunc('month', CAST(plan."BillingStartDate" AS timestamp)) AS date) < z."ToMonth"))
				""").ToListAsync(cancellationToken);
		}

		/// <summary>One line per due item, by charge and then by date, each at its exact amount. <paramref name="month"/> is the run's month. <see cref="Parts"/> relies on this order: keep both the same.</summary>
		public static List<Line> Lines(IReadOnlyDictionary<int, BillingRecurringCharge> charges, IEnumerable<Due> due, DateOnly month) =>
			due.OrderBy(d => d.ChargeId).ThenBy(d => d.From).Select((item, i) =>
			{
				var charge = charges[item.ChargeId];
				var days = DateTime.DaysInMonth(item.From.Year, item.From.Month);
				var to = new DateOnly(item.From.Year, item.From.Month, days);
				var billed = days - item.From.Day + 1;
				var amount = item.IsFirstDays ? DocumentRules.Round2(charge.MonthlyAmount * billed / days) : charge.MonthlyAmount;
				var late = item.IsFirstDays ? DocumentRules.FirstOfMonth(item.From) < month.AddMonths(-1) : item.From < month;
				var period = item.IsFirstDays
					? $"{Text(item.From, "MMM d")} to {Text(to, "MMM d, yyyy")} ({billed} of {days} days)"
					: Text(item.From, "MMM yyyy");
				return new Line(new BillingDocumentLine
				{
					Position = i + 1, ProductId = charge.ProductId, Sku = charge.Sku, Name = charge.Name, Description = $"{Describe(charge)} · {period}{(late ? " · not billed earlier" : "")}",
					Unit = "month", Quantity = 1m, UnitPrice = amount, LineAmount = amount, IsRecurring = false,
				}, item, to, late);
			}).ToList();

		/// <summary>What an invoice of a monthly run took from one charge: a month at the monthly amount, or the days before the first full month.</summary>
		public sealed record Claim(int ChargeId, DateOnly From, decimal Amount, bool IsFirstDays);

		public const string PartAdjustment = "adjustment";
		public const string PartMonthly = "monthly";

		/// <summary>
		/// The part of each line of a recurring invoice (<paramref name="lines"/> by position): first days and months before <paramref name="billedMonth"/> are adjustments. Lines do not store their
		/// charge, so they are matched by position to the claims in the order of <see cref="Lines"/> (charge, then date): keep both the same. Null when they do not match exactly, for example after an
		/// edit of the draft or a void, which frees the claims.
		/// </summary>
		public static List<string>? Parts(IReadOnlyList<BillingDocumentLine> lines, IEnumerable<Claim> claims, DateOnly billedMonth)
		{
			var ordered = claims.OrderBy(c => c.ChargeId).ThenBy(c => c.From).ToList();
			// A fee line has no claim: it takes the part of the line above it.
			var amounts = lines.Where(l => !AccessFeeLines.IsFee(l)).Select(l => l.LineAmount).ToList();
			if (ordered.Count != amounts.Count || ordered.Where((c, i) => c.Amount != amounts[i]).Any()) return null;
			var parts = new List<string>(lines.Count);
			var next = 0;
			foreach (var line in lines)
			{
				if (AccessFeeLines.IsFee(line)) { parts.Add(parts.Count > 0 ? parts[^1] : PartMonthly); continue; }
				var claim = ordered[next++];
				parts.Add(claim.IsFirstDays || claim.From < billedMonth ? PartAdjustment : PartMonthly);
			}
			return parts;
		}

		public static string Describe(BillingRecurringCharge c) =>
			$"{c.Quantity:0.##} × {c.Unit}" + (c.Unit.Trim().EndsWith("/yr", StringComparison.OrdinalIgnoreCase) ? ", 1/12 of yearly" : "");

		private static string Text(DateOnly day, string format) => day.ToString(format, CultureInfo.InvariantCulture);
	}
}
