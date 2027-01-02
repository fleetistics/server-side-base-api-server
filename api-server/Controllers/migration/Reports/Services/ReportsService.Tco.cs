using System.Globalization;
using api_server.Controllers.Fleet.Services;
using api_server.FleetAssets;
using api_server.FleetManagement;
using db_model.Assets;
using db_model.FleetManagement;
using db_model.Gps;
using db_model.Map;
using Microsoft.EntityFrameworkCore;

namespace api_server.Reports
{
	public sealed partial class ReportsService
	{
		private const string NoAsset = "No asset";
		// These can be the same cost as an order or a card transaction, so expenses of them are left out of the total.
		private static readonly short[] Doubled = [ExpenseCategory.Fuel, ExpenseCategory.MaintenanceAndRepair, ExpenseCategory.Parts, ExpenseCategory.Tires];

		private sealed record CostCell(int Month, int? AssetId, decimal Maintenance, decimal Fuel, decimal Other);

		private IQueryable<CompanyAsset> AssetsOf(Frame frame) =>
			access.Vehicles(frame.Reach, repository.GetQueryable<CompanyAsset>(a => a.CompanyId == frame.CompanyId)).AsNoTracking();

		private IQueryable<FleetWorkOrder> CostOrders(Frame frame, DateTime from, DateTime before)
		{
			var orders = FleetOrderReader.CompletedWithCost(repository, frame.CompanyId, from, before);
			if (frame.Reach.IsAll) return orders;
			var vehicles = access.VehicleIds(frame.Reach);
			return orders.Where(o => vehicles.Contains(o.CompanyAssetId));
		}

		private IQueryable<FleetFuelTransaction> FuelOf(Frame frame, DateTime from, DateTime before)
		{
			var fuel = repository.GetQueryable<FleetFuelTransaction>(t => t.CompanyId == frame.CompanyId && t.PurchaseDate >= from && t.PurchaseDate < before).AsNoTracking();
			if (frame.Reach.IsAll) return fuel;
			var vehicles = access.VehicleIds(frame.Reach);
			return fuel.Where(t => t.CompanyAssetId != null && vehicles.Contains(t.CompanyAssetId.Value));
		}

		/// <summary>The shares of expenses per asset: of a limited person only those of their vehicles.</summary>
		private IQueryable<FleetExpenseAsset> LinksOf(Frame frame)
		{
			var links = repository.GetQueryable<FleetExpenseAsset>().AsNoTracking();
			if (frame.Reach.IsAll) return links;
			var vehicles = access.VehicleIds(frame.Reach);
			return links.Where(l => vehicles.Contains(l.CompanyAssetId));
		}

		private IQueryable<FleetExpense> ExpensesOf(int companyId, DateOnly first, DateOnly last) =>
			repository.GetQueryable<FleetExpense>(e => e.CompanyId == companyId && e.ExpenseDate >= first && e.ExpenseDate <= last && e.StatusId != ExpenseStatus.Rejected).AsNoTracking();

		/// <summary>
		/// The cost of each month of the period per asset: parts and labor of the completed orders, fuel and DEF of the card transactions, and the expenses that cannot be either of those
		/// a second time. With it the amount of the expenses left out for that reason.
		/// </summary>
		private async Task<(List<CostCell> Cells, decimal LeftOut)> CostCellsAsync(Frame frame, List<DateOnly> months, CancellationToken cancellationToken)
		{
			var cells = new List<CostCell>();
			var leftOut = 0m;
			var links = LinksOf(frame);
			for (var i = 0; i < months.Count; i++)
			{
				var days = DaysOf(frame, months[i]);
				var month = i;

				var orders = await CostOrders(frame, days.Start, days.Before)
					.GroupBy(o => o.CompanyAssetId).Select(g => new { g.Key, Amount = g.Sum(o => (o.ActualParts ?? 0) + (o.ActualLabor ?? 0)) }).ToListAsync(cancellationToken);
				var fuel = await FuelOf(frame, days.Start, days.Before)
					.GroupBy(t => t.CompanyAssetId).Select(g => new { g.Key, Amount = g.Sum(t => t.FuelAmount + t.DefAmount) }).ToListAsync(cancellationToken);
				var expenses = ExpensesOf(frame.CompanyId, days.From, days.To);
				var counted = expenses.Where(e => !Doubled.Contains(e.CategoryId));
				var shares = await (from e in counted join l in links on e.Id equals l.ExpenseId group l.Share by l.CompanyAssetId into g select new { g.Key, Amount = g.Sum() }).ToListAsync(cancellationToken);
				// An expense without an asset has no place: only for those who see everything.
				var unlinked = frame.Reach.IsAll ? await counted.Where(e => !links.Any(l => l.ExpenseId == e.Id)).SumAsync(e => e.Total, cancellationToken) : 0m;
				var doubled = expenses.Where(e => Doubled.Contains(e.CategoryId));
				leftOut += frame.Reach.IsAll
					? await doubled.SumAsync(e => e.Total, cancellationToken)
					: await (from e in doubled join l in links on e.Id equals l.ExpenseId select l.Share).SumAsync(cancellationToken);

				cells.AddRange(orders.Select(o => new CostCell(month, o.Key, o.Amount, 0m, 0m)));
				cells.AddRange(fuel.Select(f => new CostCell(month, f.Key, 0m, f.Amount, 0m)));
				cells.AddRange(shares.Select(s => new CostCell(month, s.Key, 0m, 0m, s.Amount)));
				if (unlinked != 0) cells.Add(new CostCell(month, null, 0m, 0m, unlinked));
			}
			return (cells, leftOut);
		}

		/// <summary>The first and last day with a cost, per asset and for the cost without one (key 0), over all time and by the same rules. Purchases are added by the caller.</summary>
		private async Task<Dictionary<int, (DateOnly First, DateOnly Last)>> CostDaysAsync(Frame frame, CancellationToken cancellationToken)
		{
			var ever = frame with { From = new DateOnly(1900, 1, 1), To = new DateOnly(2200, 12, 31) };
			var days = new Dictionary<int, (DateOnly First, DateOnly Last)>();
			void Add(int? assetId, DateOnly first, DateOnly last)
			{
				var key = assetId ?? 0;
				days[key] = days.TryGetValue(key, out var d) ? (first < d.First ? first : d.First, last > d.Last ? last : d.Last) : (first, last);
			}

			var orders = await CostOrders(frame, ever.Start, ever.Before).Where(o => (o.ActualParts ?? 0) + (o.ActualLabor ?? 0) != 0)
				.GroupBy(o => o.CompanyAssetId).Select(g => new { g.Key, First = g.Min(o => o.CompletedDate), Last = g.Max(o => o.CompletedDate) }).ToListAsync(cancellationToken);
			foreach (var o in orders) Add(o.Key, frame.DayOf(o.First!.Value), frame.DayOf(o.Last!.Value));
			var fuel = await FuelOf(frame, ever.Start, ever.Before).Where(t => t.FuelAmount + t.DefAmount != 0)
				.GroupBy(t => t.CompanyAssetId).Select(g => new { g.Key, First = g.Min(t => t.PurchaseDate), Last = g.Max(t => t.PurchaseDate) }).ToListAsync(cancellationToken);
			foreach (var f in fuel) Add(f.Key, frame.DayOf(f.First), frame.DayOf(f.Last));
			var counted = ExpensesOf(frame.CompanyId, ever.From, ever.To).Where(e => !Doubled.Contains(e.CategoryId));
			var links = LinksOf(frame);
			var shares = await (from e in counted join l in links on e.Id equals l.ExpenseId where l.Share != 0 group e.ExpenseDate by l.CompanyAssetId into g
				select new { g.Key, First = g.Min(), Last = g.Max() }).ToListAsync(cancellationToken);
			foreach (var s in shares) Add(s.Key, s.First, s.Last);
			var unlinked = await counted.Where(e => frame.Reach.IsAll && e.Total != 0 && !links.Any(l => l.ExpenseId == e.Id))
				.GroupBy(e => e.CompanyId).Select(g => new { First = g.Min(e => e.ExpenseDate), Last = g.Max(e => e.ExpenseDate) }).ToListAsync(cancellationToken);
			foreach (var u in unlinked) Add(null, u.First, u.Last);
			return days;
		}

		/// <summary>The days of the month that are inside the period.</summary>
		private static Frame DaysOf(Frame frame, DateOnly month)
		{
			var end = month.AddMonths(1).AddDays(-1);
			return frame with { From = month < frame.From ? frame.From : month, To = end > frame.To ? frame.To : end };
		}

		private static DateTime HourOf(DateTime utc) => new(utc.Ticks - utc.Ticks % TimeSpan.TicksPerHour, DateTimeKind.Utc);

		/// <summary>Distance and engine time per asset and month, from the hourly totals of the device each asset has now. One read, one device's rows at a time.</summary>
		private async Task<Dictionary<int, (double? Distance, double? Engine)[]>> UsageAsync(Frame frame, List<DateOnly> months, CancellationToken cancellationToken)
		{
			var windows = months.Select(m => DaysOf(frame, m)).Select(d => (From: HourOf(d.Start), To: HourOf(d.Before))).ToArray();
			var since = windows[0].From - TimeSpan.FromDays(fuelOptions.Value.BaselineLookbackDays);
			var until = windows[^1].To;
			var query = from h in repository.GetQueryable<GpsDeviceHourlyTotal>(h => h.HourUtc >= since && h.HourUtc < until).AsNoTracking()
				join a in AssetsOf(frame) on (int?)h.GpsDeviceId equals a.GpsDeviceId
				join g in repository.GetQueryable<GpsDevice>(g => g.CompanyId == frame.CompanyId).AsNoTracking() on h.GpsDeviceId equals g.Id
				orderby a.Id, h.HourUtc
				select new { AssetId = a.Id, h.GpsDeviceId, h.HourUtc, h.Odometer, h.EngineHours };

			var usage = new Dictionary<int, (double? Distance, double? Engine)[]>();
			var rows = new List<GpsDeviceHourlyTotal>();
			var assetId = 0;
			void Finish()
			{
				if (rows.Count == 0) return;
				usage[assetId] = windows.Select(w =>
				{
					var figures = FuelEconomyCalculator.Calculate(rows[0].GpsDeviceId, w.From, w.To, FleetFuelMath.SliceFor(rows, w.From, w.To));
					return (figures.DistanceMetres, figures.EngineSeconds);
				}).ToArray();
				rows = [];
			}
			await foreach (var row in query.AsAsyncEnumerable().WithCancellation(cancellationToken))
			{
				if (row.AssetId != assetId) Finish();
				assetId = row.AssetId;
				rows.Add(new GpsDeviceHourlyTotal { GpsDeviceId = row.GpsDeviceId, HourUtc = row.HourUtc, Odometer = row.Odometer, EngineHours = row.EngineHours });
			}
			Finish();
			return usage;
		}

		private static TcoCellDto SumOf(IEnumerable<TcoCellDto> cells)
		{
			var sum = new TcoCellDto();
			foreach (var c in cells)
			{
				sum.Maintenance += c.Maintenance;
				sum.Fuel += c.Fuel;
				sum.Other += c.Other;
				sum.Purchase += c.Purchase;
				sum.Cost += c.Cost;
				if (c.DistanceMetres is { } distance) sum.DistanceMetres = (sum.DistanceMetres ?? 0) + distance;
				if (c.EngineSeconds is { } engine) sum.EngineSeconds = (sum.EngineSeconds ?? 0) + engine;
			}
			return sum;
		}

		public async Task<ReportResult<TcoReportDto>> CostOfOwnershipAsync(int companyId, int userId, TcoQuery query, CancellationToken cancellationToken)
		{
			if (query.Figure is not (null or "distance" or "engine")) return Invalid<TcoReportDto>("Figure", "This report has no such filter.");
			if (query.OrgUnitId is { } unit && !await access.NarrowAsync(companyId, userId, unit, cancellationToken)) return Invalid<TcoReportDto>("OrgUnitId", "Choose a level you have access to.");
			var framed = await FrameAsync(companyId, userId, Period.Year, query.Search, query.From, query.To, cancellationToken);
			if (framed.Outcome != ReportOutcome.Done) return new(framed.Outcome, Errors: framed.Errors);
			var frame = framed.Value!;
			var months = new List<DateOnly>();
			for (var month = new DateOnly(frame.From.Year, frame.From.Month, 1); month <= frame.To; month = month.AddMonths(1)) months.Add(month);

			var assets = await AssetsOf(frame)
				.Select(a => new { a.Id, a.AssetCode, a.StatusId, a.Year, a.Make, a.Model, Price = a.PurchasePrice ?? a.AcquisitionCost, Bought = a.AcquisitionDate ?? a.InServiceDate })
				.ToListAsync(cancellationToken);
			var (cells, leftOut) = await CostCellsAsync(frame, months, cancellationToken);
			var days = await CostDaysAsync(frame, cancellationToken);
			var usage = await UsageAsync(frame, months, cancellationToken);
			var byAsset = cells.ToLookup(c => c.AssetId ?? 0);

			TcoRowDto Row(int? assetId, string code, string? name, decimal? price, DateOnly? bought)
			{
				var key = assetId ?? 0;
				var values = months.Select((_, i) => new TcoCellDto { DistanceMetres = usage.GetValueOrDefault(key)?[i].Distance, EngineSeconds = usage.GetValueOrDefault(key)?[i].Engine }).ToList();
				foreach (var c in byAsset[key])
				{
					values[c.Month].Maintenance += c.Maintenance;
					values[c.Month].Fuel += c.Fuel;
					values[c.Month].Other += c.Other;
				}
				(DateOnly First, DateOnly Last)? span = days.TryGetValue(key, out var found) ? found : null;
				if (query.IncludePurchase && price is { } amount && amount != 0 && bought is { } day)
				{
					if (day >= frame.From && day <= frame.To) values[months.IndexOf(new DateOnly(day.Year, day.Month, 1))].Purchase += amount;
					span = span is { } s ? (day < s.First ? day : s.First, day > s.Last ? day : s.Last) : (day, day);
				}
				foreach (var v in values) v.Cost = v.Maintenance + v.Fuel + v.Other + v.Purchase;
				return new TcoRowDto { AssetId = assetId, AssetCode = code, AssetName = name, FirstEntry = span?.First, LastEntry = span?.Last, Months = values, Total = SumOf(values) };
			}

			var term = query.Search?.Trim();
			bool Matches(TcoRowDto r) => string.IsNullOrEmpty(term) || r.AssetCode.Contains(term, StringComparison.OrdinalIgnoreCase) || r.AssetName?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
			// A sold asset is listed only with cost in the period; the row without an asset only when there is such cost.
			var all = assets.Select(a => (Row: Row(a.Id, a.AssetCode, FleetAssetRow.NameOf(a.Year, a.Make, a.Model), a.Price, a.Bought), Sold: a.StatusId == AssetStatus.Sold, Asset: a))
				.Where(x => !x.Sold || x.Row.Total.Cost != 0).OrderBy(x => x.Row.AssetCode, StringComparer.OrdinalIgnoreCase).ToList();
			var listed = all.Select(x => x.Row).ToList();
			if (byAsset[0].Any(c => c.Maintenance != 0 || c.Fuel != 0 || c.Other != 0)) listed.Add(Row(null, NoAsset, null, null, null));
			var matching = listed.Where(Matches).ToList();
			var shown = query.Figure switch
			{
				"distance" => matching.Where(r => r.Total.DistanceMetres > 0).ToList(),
				"engine" => matching.Where(r => r.Total.EngineSeconds > 0).ToList(),
				_ => matching,
			};

			var withDistance = matching.Where(r => r.Total.DistanceMetres > 0).ToList();
			var withEngine = matching.Where(r => r.Total.EngineSeconds > 0).ToList();
			var costDistance = withDistance.Where(r => r.Total.Cost != 0).ToList();
			var costEngine = withEngine.Where(r => r.Total.Cost != 0).ToList();
			var metres = costDistance.Sum(r => r.Total.DistanceMetres!.Value);
			var seconds = costEngine.Sum(r => r.Total.EngineSeconds!.Value);
			var whole = SumOf(matching.Select(r => r.Total));

			var notes = new List<ReportNoteDto>
			{
				new() { Text = "Maintenance is the actual parts and labor of orders completed in the month. Fuel is the fuel and DEF of card transactions; other card amounts are not included. Other expenses are those that are not rejected." },
				new()
				{
					Text = $"Expenses in Fuel, Maintenance & repair, Parts and Tires come to {leftOut.ToString("N2", CultureInfo.InvariantCulture)}. They are not in the total, because the same cost can also be an order or a card transaction.",
					Address = "/fleet-management/expenses",
				},
				new() { Text = "Distance and engine time come from the device each asset has now." },
			};
			var undated = query.IncludePurchase ? all.Count(x => x.Asset.Price is > 0 && x.Asset.Bought == null) : 0;
			if (undated > 0) notes.Add(new() { Text = $"{undated} {(undated == 1 ? "asset has" : "assets have")} a purchase price without an acquisition or in-service date; it is not counted." });

			return new(ReportOutcome.Done, new TcoReportDto
			{
				From = frame.From, To = frame.To, Months = months, Rows = shown,
				MonthTotals = months.Select((_, i) => SumOf(shown.Select(r => r.Months[i]))).ToList(), Total = SumOf(shown.Select(r => r.Total)),
				Summary = new TcoSummaryDto
				{
					Assets = matching.Count(r => r.AssetId != null), Cost = whole.Cost, DistanceMetres = whole.DistanceMetres, EngineSeconds = whole.EngineSeconds,
					DistanceAssets = withDistance.Count, EngineAssets = withEngine.Count,
					CostPerKm = metres >= FuelEconomyCalculator.MinDistanceMetres ? decimal.Round(costDistance.Sum(r => r.Total.Cost) / (decimal)(metres / 1000), 4, MidpointRounding.AwayFromZero) : null,
					CostPerEngineHour = seconds > 0 ? decimal.Round(costEngine.Sum(r => r.Total.Cost) / (decimal)(seconds / 3600), 2, MidpointRounding.AwayFromZero) : null,
					FirstEntry = matching.Min(r => r.FirstEntry), LastEntry = matching.Max(r => r.LastEntry),
				},
				Notes = notes, AsOf = time.GetUtcNow().UtcDateTime, TimeZoneId = frame.Zone.Id,
			});
		}
	}
}
