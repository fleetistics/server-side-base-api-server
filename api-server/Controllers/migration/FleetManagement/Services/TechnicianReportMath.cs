using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	/// <summary>A completed order as the technician reports read it. <paramref name="CreditUserId"/> is who it counts for; null is Unassigned. Instants are UTC.</summary>
	public sealed record CompletedOrder(int Id, int AssetId, short? CategoryId, DateTime Created, DateTime Completed, int? CreditUserId,
		decimal? ActualParts, decimal? ActualLabor, decimal? ActualHours, decimal? EstimatedHours)
	{
		/// <summary>Null only when both parts and labor are missing.</summary>
		public decimal? Cost => ActualParts == null && ActualLabor == null ? null : (ActualParts ?? 0) + (ActualLabor ?? 0);
	}

	/// <summary>An order that can make an earlier one a comeback.</summary>
	public sealed record LaterOrder(int Id, int AssetId, short CategoryId, DateTime Created);

	/// <summary>A change of an order to Completed.</summary>
	public sealed record CompletionChange(int Id, int WorkOrderId, DateTime Date, int? AssigneeUserId);

	public sealed record OrderFigures(int Completed, double? AvgDays, decimal? RepairCost, decimal? LaborHours, int Comebacks, double? FirstTimeFix);

	/// <summary>The arithmetic of the technician reports. Pure: no database and no clock. A period is [from, to).</summary>
	public static class TechnicianReportMath
	{
		public const int ComebackDays = 30;

		/// <summary>The assignee recorded with the last change to Completed; only an order without such a row counts for its assignee of today.</summary>
		public static int? Credit(IEnumerable<CompletionChange> changes, int? assignee)
		{
			var last = changes.OrderBy(c => c.Date).ThenBy(c => c.Id).LastOrDefault();
			return last == null ? assignee : last.AssigneeUserId;
		}

		/// <summary>The completed orders with a category that were followed by another order for the same asset and category, created after the completion and at most 30 days later.</summary>
		public static HashSet<int> Comebacks(IEnumerable<CompletedOrder> completed, IEnumerable<LaterOrder> orders, Func<DateTime, DateOnly> dayOf)
		{
			var later = orders.ToLookup(o => (o.AssetId, o.CategoryId));
			return completed.Where(c => c.CategoryId is { } category
					&& later[(c.AssetId, category)].Any(o => o.Id != c.Id && o.Created > c.Completed && dayOf(o.Created) <= dayOf(c.Completed).AddDays(ComebackDays)))
				.Select(c => c.Id).ToHashSet();
		}

		/// <summary>The figures of a set of completed orders; a total is made from the orders themselves, not from rows.</summary>
		public static OrderFigures Figures(IReadOnlyCollection<CompletedOrder> orders, IReadOnlySet<int> comebacks)
		{
			var withCategory = orders.Count(o => o.CategoryId != null);
			var back = orders.Count(o => comebacks.Contains(o.Id));
			return new OrderFigures(
				orders.Count,
				orders.Count == 0 ? null : Round(orders.Average(o => (o.Completed - o.Created).TotalDays)),
				Sum(orders.Select(o => o.Cost)),
				Sum(orders.Select(o => o.ActualHours)),
				back,
				withCategory == 0 ? null : Round(100.0 * (withCategory - back) / withCategory));
		}

		/// <summary>The sum of the known values; unknown when none is known.</summary>
		public static decimal? Sum(IEnumerable<decimal?> values)
		{
			var known = values.Where(v => v != null).ToList();
			return known.Count == 0 ? null : known.Sum();
		}

		public static double Round(double value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);

		/// <summary>The categories with the most orders, all of them on a tie; orders without a category never count.</summary>
		public static HashSet<short> MostCommon(IEnumerable<CompletedOrder> orders)
		{
			var counts = orders.Where(o => o.CategoryId != null).GroupBy(o => o.CategoryId!.Value).ToDictionary(g => g.Key, g => g.Count());
			return counts.Count == 0 ? [] : counts.Where(c => c.Value == counts.Values.Max()).Select(c => c.Key).ToHashSet();
		}

		/// <summary>The days of a period in the company's calendar, the first and the day after the last, with its name. Null for a period that does not exist.</summary>
		public static (DateOnly From, DateOnly Before, string Label)? Period(string? period, DateOnly today)
		{
			var month = new DateOnly(today.Year, today.Month, 1);
			var quarter = new DateOnly(today.Year, (today.Month - 1) / 3 * 3 + 1, 1);
			return period switch
			{
				null or "" or "thisMonth" => (month, month.AddMonths(1), "This Month"),
				"lastMonth" => (month.AddMonths(-1), month, "Last Month"),
				"quarter" => (quarter, quarter.AddMonths(3), $"Q{(today.Month - 1) / 3 + 1} {today.Year}"),
				"year" => (new DateOnly(today.Year, 1, 1), today.AddDays(1), $"{today.Year} to date"),
				_ => null,
			};
		}

		public static bool IsOpen(short statusId) => !WorkOrderStatus.IsClosed(statusId);
	}
}
