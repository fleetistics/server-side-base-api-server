using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	/// <summary>A Corrective Repair or Emergency order, as the report reads it. Instants are UTC.</summary>
	public sealed record RepairOrder(int AssetId, short StatusId, DateTime Created, DateTime? Completed);

	/// <summary>One out of service period; no end while it is open.</summary>
	public sealed record OutOfServiceSpan(int AssetId, DateTime Start, DateTime? End);

	/// <summary>The arithmetic of the maintenance report. Pure: no database and no clock. A period is [from, to).</summary>
	public static class MaintenanceReportMath
	{
		/// <summary>Completed orders, also those archived after their completion.</summary>
		public static (double? Hours, int Orders) Mttr(IEnumerable<RepairOrder> orders, DateTime from, DateTime to)
		{
			var hours = orders.Where(o => o.Completed >= from && o.Completed < to).Select(o => (o.Completed!.Value - o.Created).TotalHours).ToList();
			return (hours.Count == 0 ? null : hours.Average(), hours.Count);
		}

		/// <summary>The time since the asset's previous repair, for each repair created in the period. Drafts and orders archived uncompleted are not repairs.</summary>
		public static (double? Hours, int Intervals) Mtbf(IEnumerable<RepairOrder> orders, DateTime from, DateTime to)
		{
			var gaps = new List<double>();
			foreach (var asset in orders.Where(o => o.StatusId != WorkOrderStatus.Draft && !(o.StatusId == WorkOrderStatus.Archived && o.Completed == null)).GroupBy(o => o.AssetId))
			{
				DateTime? previous = null;
				foreach (var order in asset.OrderBy(o => o.Created))
				{
					if (previous is { } last && order.Created >= from && order.Created < to) gaps.Add((order.Created - last).TotalHours);
					previous = order.Created;
				}
			}
			return (gaps.Count == 0 ? null : gaps.Average(), gaps.Count);
		}

		/// <summary>Out of service time inside the period; an open span ends now, overlapping spans of one asset count once.</summary>
		public static (double Hours, int Assets) Downtime(IEnumerable<OutOfServiceSpan> spans, DateTime from, DateTime to, DateTime now)
		{
			var total = TimeSpan.Zero;
			var assets = 0;
			foreach (var asset in spans.Select(s => (s.AssetId, Start: s.Start > from ? s.Start : from, End: (s.End ?? now) < to ? s.End ?? now : to))
				.Where(s => s.End > s.Start).GroupBy(s => s.AssetId))
			{
				assets++;
				var until = DateTime.MinValue;
				foreach (var span in asset.OrderBy(s => s.Start))
				{
					if (span.End <= until) continue;
					total += span.End - (span.Start > until ? span.Start : until);
					until = span.End;
				}
			}
			return (total.TotalHours, assets);
		}

		/// <summary>Twelve months ending with the current one; a month without completed orders has no value.</summary>
		/// <param name="monthOf">The month (its first day) of an instant, in the company's time zone.</param>
		public static List<MaintenanceMonthDto> Trend(IEnumerable<RepairOrder> orders, DateOnly currentMonth, Func<DateTime, DateOnly> monthOf)
		{
			var byMonth = orders.Where(o => o.Completed != null).ToLookup(o => monthOf(o.Completed!.Value), o => (o.Completed!.Value - o.Created).TotalHours);
			return Enumerable.Range(0, 12).Select(i => currentMonth.AddMonths(i - 11)).Select(month => new MaintenanceMonthDto
			{
				Month = month, MttrHours = byMonth[month].Any() ? byMonth[month].Average() : null, Orders = byMonth[month].Count(), SoFar = month == currentMonth,
			}).ToList();
		}
	}
}
