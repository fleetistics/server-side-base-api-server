using api_server.CompanySettings;
using api_server.Controllers.Fleet.Services;
using db_model.Assets;
using db_model.FleetManagement;
using db_model.Map;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.FleetManagement
{
	public enum FuelTransactionOutcome
	{
		Done,
		/// <summary>There is no such transaction in the caller's company.</summary>
		FuelTransactionNotFound,
		AssetNotFound,
		/// <summary>The import matched an asset, which therefore stays.</summary>
		AssetFixed,
		/// <summary>The Version sent is not the transaction's.</summary>
		FuelTransactionChanged,
	}

	public sealed record FuelTransactionResult(FuelTransactionOutcome Outcome, FuelTransactionDto? Value = null);

	public sealed record FuelTransactionQuery(DateOnly? From, DateOnly? To, short? DispositionId, string? Search, string? Sort, bool Descending);

	public interface IFuelTransactionsService
	{
		Task<FuelTransactionPageDto> ListAsync(int companyId, int userId, FuelTransactionQuery query, int page, int pageSize, CancellationToken cancellationToken);
		Task<FuelTransactionExportDto> ExportAsync(int companyId, int userId, FuelTransactionQuery query, CancellationToken cancellationToken);
		/// <summary>The card spending of the days, by the rules of the list; optionally only of the assets of one branch, or without one.</summary>
		Task<FuelSpendSummaryDto> SummaryAsync(int companyId, int userId, DateOnly from, DateOnly to, bool onlyNoBranch, int? branchId, CancellationToken cancellationToken);
		Task<FuelTransactionResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		/// <summary>Changes the disposition, and the asset of a transaction whose asset the import did not find.</summary>
		Task<FuelTransactionResult> PatchAsync(int companyId, int userId, int id, FuelTransactionPatchDto request, CancellationToken cancellationToken);
	}

	/// <summary>The fuel card transactions of a company.</summary>
	public sealed class FuelTransactionsService : IFuelTransactionsService
	{
		public FuelTransactionsService(IRepository repository, ICompanySettingsService settings, IOptions<FuelEconomyOptions> options, api_server.OrgAccess.IOrgAccessService access, TimeProvider time)
		{
			mAccess = access;
			mRepository = repository;
			mSettings = settings;
			mOptions = options.Value;
			mTime = time;
		}

		private sealed class Joined
		{
			public required FleetFuelTransaction Transaction { get; init; }
			public string? AssetCode { get; init; }
			public double? Capacity { get; init; }
			/// <summary>Litres over the free room of the tank; null when the capacity or the volume is not known.</summary>
			public double? OverCap { get; init; }
		}

		/// <summary>The one place of the Over Cap rule, for the list, the sort, the totals, the export and the window.</summary>
		private IQueryable<Joined> Rows(api_server.OrgAccess.OrgReach reach)
		{
			var companyId = reach.CompanyId;
			// A transaction without an asset is only for people who are not limited.
			var joined = from t in mAccess.Records(reach, mRepository.GetQueryable<FleetFuelTransaction>(t => t.CompanyId == companyId), t => t.CompanyAssetId).AsNoTracking()
				join a in mRepository.GetQueryable<CompanyAsset>().AsNoTracking() on t.CompanyAssetId equals (int?)a.Id into assets
				from a in assets.DefaultIfEmpty()
				select new
				{
					Transaction = t,
					AssetCode = a == null ? null : a.AssetCode,
					Capacity = a == null || a.FuelCapacityLitres <= 0 ? null : a.FuelCapacityLitres,
				};
			// Without a start level the whole tank is the free room.
			var measured = joined.Select(r => new
			{
				r.Transaction,
				r.AssetCode,
				r.Capacity,
				Raw = (double?)r.Transaction.FuelLitres - r.Capacity * (1 - (double)(r.Transaction.StartPercent ?? 0) / 100),
			});
			return measured.Select(r => new Joined
			{
				Transaction = r.Transaction,
				AssetCode = r.AssetCode,
				Capacity = r.Capacity,
				OverCap = r.Raw == null ? null : r.Raw < FuelTransactionLimits.OverCapToleranceLitres ? 0 : r.Raw,
			});
		}

		private IQueryable<Joined> Matching(api_server.OrgAccess.OrgReach reach, FuelTransactionQuery query, TimeZoneInfo zone)
		{
			var rows = Rows(reach);
			if (query.From is { } from)
			{
				var start = AuditLogs.AuditLogRules.StartOfDayUtc(from, zone);
				rows = rows.Where(r => r.Transaction.PurchaseDate >= start);
			}
			if (query.To is { } to && to < DateOnly.MaxValue)
			{
				var end = AuditLogs.AuditLogRules.StartOfDayUtc(to.AddDays(1), zone);
				rows = rows.Where(r => r.Transaction.PurchaseDate < end);
			}
			if (query.DispositionId is { } disposition) rows = rows.Where(r => r.Transaction.DispositionId == disposition);
			if (FuelImportRules.SearchTerm(query.Search)?.ToLower() is { } term)
			{
				// The text columns use a nondeterministic collation, which LIKE cannot work with.
				rows = rows.Where(r => ("f-" + r.Transaction.Number.ToString()).Contains(term)
					|| ("****" + r.Transaction.CardLast4).Contains(term)
					|| (r.Transaction.DriverName != null && EF.Functions.Collate(r.Transaction.DriverName, "default").ToLower().Contains(term))
					|| (r.AssetCode != null && EF.Functions.Collate(r.AssetCode, "default").ToLower().Contains(term))
					|| (r.Transaction.AssetText != null && EF.Functions.Collate(r.Transaction.AssetText, "default").ToLower().Contains(term))
					|| (r.Transaction.Station != null && EF.Functions.Collate(r.Transaction.Station, "default").ToLower().Contains(term)));
			}
			return rows;
		}

		/// <summary>Empty values come last in both directions; equal values newest first.</summary>
		private static IQueryable<Joined> Sort(IQueryable<Joined> rows, string? sort, bool descending, string zoneId)
		{
			IOrderedQueryable<Joined>? ordered = sort switch
			{
				"disposition" => descending ? rows.OrderByDescending(r => r.Transaction.DispositionId) : rows.OrderBy(r => r.Transaction.DispositionId),
				"time" => descending
					? rows.OrderByDescending(r => TimeZoneInfo.ConvertTimeBySystemTimeZoneId(r.Transaction.PurchaseDate, zoneId).TimeOfDay)
					: rows.OrderBy(r => TimeZoneInfo.ConvertTimeBySystemTimeZoneId(r.Transaction.PurchaseDate, zoneId).TimeOfDay),
				"driver" => descending
					? rows.OrderBy(r => r.Transaction.DriverName == null).ThenByDescending(r => r.Transaction.DriverName)
					: rows.OrderBy(r => r.Transaction.DriverName == null).ThenBy(r => r.Transaction.DriverName),
				"asset" => descending
					? rows.OrderBy(r => (r.AssetCode ?? r.Transaction.AssetText) == null).ThenByDescending(r => r.AssetCode ?? r.Transaction.AssetText)
					: rows.OrderBy(r => (r.AssetCode ?? r.Transaction.AssetText) == null).ThenBy(r => r.AssetCode ?? r.Transaction.AssetText),
				// An amount of 0 is shown as "—", so it counts as empty.
				"fuel" => descending
					? rows.OrderBy(r => r.Transaction.FuelAmount == 0).ThenByDescending(r => r.Transaction.FuelAmount)
					: rows.OrderBy(r => r.Transaction.FuelAmount == 0).ThenBy(r => r.Transaction.FuelAmount),
				"def" => descending
					? rows.OrderBy(r => r.Transaction.DefAmount == 0).ThenByDescending(r => r.Transaction.DefAmount)
					: rows.OrderBy(r => r.Transaction.DefAmount == 0).ThenBy(r => r.Transaction.DefAmount),
				"nonfuel" => descending
					? rows.OrderBy(r => r.Transaction.NonFuelAmount == 0).ThenByDescending(r => r.Transaction.NonFuelAmount)
					: rows.OrderBy(r => r.Transaction.NonFuelAmount == 0).ThenBy(r => r.Transaction.NonFuelAmount),
				"start" => descending
					? rows.OrderBy(r => r.Transaction.StartPercent == null).ThenByDescending(r => r.Transaction.StartPercent)
					: rows.OrderBy(r => r.Transaction.StartPercent == null).ThenBy(r => r.Transaction.StartPercent),
				"end" => descending
					? rows.OrderBy(r => r.Transaction.EndPercent == null).ThenByDescending(r => r.Transaction.EndPercent)
					: rows.OrderBy(r => r.Transaction.EndPercent == null).ThenBy(r => r.Transaction.EndPercent),
				"over" => descending
					? rows.OrderBy(r => r.OverCap == null || r.OverCap == 0).ThenByDescending(r => r.OverCap)
					: rows.OrderBy(r => r.OverCap == null || r.OverCap == 0).ThenBy(r => r.OverCap),
				_ => null,
			};
			if (ordered != null) return ordered.ThenByDescending(r => r.Transaction.PurchaseDate).ThenByDescending(r => r.Transaction.Number);
			// Date: newest first unless the other direction is asked for.
			return sort == "date" && !descending
				? rows.OrderBy(r => r.Transaction.PurchaseDate).ThenBy(r => r.Transaction.Number)
				: rows.OrderByDescending(r => r.Transaction.PurchaseDate).ThenByDescending(r => r.Transaction.Number);
		}

		private async Task<TimeZoneInfo> ZoneAsync(int companyId, CancellationToken cancellationToken) =>
			AuditLogs.AuditLogRules.ZoneOf(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken));

		private static T Fill<T>(T dto, Joined r, TimeZoneInfo zone) where T : FuelTransactionRowDto
		{
			var t = r.Transaction;
			var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(t.PurchaseDate, DateTimeKind.Utc), zone);
			dto.Id = t.Id;
			dto.Number = t.Number;
			dto.Date = DateOnly.FromDateTime(local);
			dto.Time = TimeOnly.FromDateTime(local);
			dto.DriverName = t.DriverName;
			dto.CardLast4 = t.CardLast4;
			dto.AssetId = t.CompanyAssetId;
			dto.AssetCode = r.AssetCode;
			dto.AssetText = t.AssetText;
			dto.Station = t.Station;
			dto.FuelLitres = t.FuelLitres;
			dto.PricePerLitre = t.PricePerLitre;
			dto.FuelAmount = t.FuelAmount;
			dto.DefLitres = t.DefLitres;
			dto.DefAmount = t.DefAmount;
			dto.NonFuelAmount = t.NonFuelAmount;
			dto.StartPercent = t.StartPercent;
			dto.EndPercent = t.EndPercent;
			dto.OverCapLitres = r.OverCap;
			dto.DispositionId = t.DispositionId;
			dto.Version = WorkOrderRules.Version(t.LatestUpdate);
			return dto;
		}

		public async Task<FuelTransactionPageDto> ListAsync(int companyId, int userId, FuelTransactionQuery query, int page, int pageSize, CancellationToken cancellationToken)
		{
			var zone = await ZoneAsync(companyId, cancellationToken);
			var rows = Matching(await mAccess.ReachAsync(companyId, userId, cancellationToken), query, zone);
			var totals = await rows.GroupBy(r => 1).Select(g => new
			{
				Count = g.Count(),
				Fuel = g.Sum(r => r.Transaction.FuelAmount),
				Def = g.Sum(r => r.Transaction.DefAmount),
				NonFuel = g.Sum(r => r.Transaction.NonFuelAmount),
				OverCap = g.Sum(r => r.OverCap),
			}).SingleOrDefaultAsync(cancellationToken);
			var found = await Sort(rows, query.Sort, query.Descending, zone.Id).Skip((int)Math.Min((long)(page - 1) * pageSize, int.MaxValue)).Take(pageSize).ToListAsync(cancellationToken);
			return new FuelTransactionPageDto
			{
				Items = found.Select(r => Fill(new FuelTransactionRowDto(), r, zone)).ToList(),
				TotalMatching = totals?.Count ?? 0,
				Totals = new FuelTotalsDto { FuelAmount = totals?.Fuel ?? 0, DefAmount = totals?.Def ?? 0, NonFuelAmount = totals?.NonFuel ?? 0, OverCapLitres = totals?.OverCap ?? 0 },
			};
		}

		public async Task<FuelTransactionExportDto> ExportAsync(int companyId, int userId, FuelTransactionQuery query, CancellationToken cancellationToken)
		{
			var zone = await ZoneAsync(companyId, cancellationToken);
			var found = await Sort(Matching(await mAccess.ReachAsync(companyId, userId, cancellationToken), query, zone), query.Sort, query.Descending, zone.Id).ToListAsync(cancellationToken);
			return new FuelTransactionExportDto { Items = found.Select(r => Fill(new FuelTransactionRowDto(), r, zone)).ToList() };
		}

		public async Task<FuelSpendSummaryDto> SummaryAsync(int companyId, int userId, DateOnly from, DateOnly to, bool onlyNoBranch, int? branchId, CancellationToken cancellationToken)
		{
			var zone = await ZoneAsync(companyId, cancellationToken);
			var rows = Matching(await mAccess.ReachAsync(companyId, userId, cancellationToken), new FuelTransactionQuery(from, to, null, null, null, false), zone);
			var assets = mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId);
			if (onlyNoBranch) rows = rows.Where(r => !assets.Any(a => a.Id == r.Transaction.CompanyAssetId && a.OrgUnitId != null));
			else if (branchId != null) rows = rows.Where(r => assets.Any(a => a.Id == r.Transaction.CompanyAssetId && a.OrgUnitId == branchId));
			var found = await rows.Select(r => new
			{
				r.Transaction.PurchaseDate, r.Transaction.DriverName, r.Transaction.DispositionId, r.Transaction.FuelLitres, r.Transaction.FuelAmount, r.Transaction.DefAmount, r.Transaction.NonFuelAmount,
			}).ToListAsync(cancellationToken);

			var spent = found.Select(t => new
			{
				Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(t.PurchaseDate, DateTimeKind.Utc), zone)),
				Driver = string.IsNullOrWhiteSpace(t.DriverName) ? "No driver" : t.DriverName.Trim(),
				t.DispositionId,
				Amount = t.FuelAmount + t.DefAmount + t.NonFuelAmount,
			}).ToList();
			var weeks = Enumerable.Range(0, (to.DayNumber - from.DayNumber) / 7 + 1).Select(i => new FuelSpendWeekDto { From = from.AddDays(7 * i) }).ToList();
			foreach (var t in spent) weeks[(t.Day.DayNumber - from.DayNumber) / 7].Amount += t.Amount;
			var drivers = spent.GroupBy(t => t.Driver, StringComparer.OrdinalIgnoreCase).Select(g => new FuelSpendDriverDto { Name = g.Key, Transactions = g.Count(), Amount = g.Sum(t => t.Amount) })
				.OrderByDescending(d => d.Amount).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
			if (drivers.Count > TopDrivers)
			{
				var rest = drivers.Skip(TopDrivers).ToList();
				drivers = [.. drivers.Take(TopDrivers), new FuelSpendDriverDto { Name = "Others", Transactions = rest.Sum(d => d.Transactions), Amount = rest.Sum(d => d.Amount) }];
			}
			return new FuelSpendSummaryDto
			{
				From = from, To = to, Transactions = found.Count,
				FuelAmount = found.Sum(t => t.FuelAmount), DefAmount = found.Sum(t => t.DefAmount), NonFuelAmount = found.Sum(t => t.NonFuelAmount), TotalAmount = spent.Sum(t => t.Amount),
				FillUps = found.Count(t => t.FuelLitres > 0), FillUpLitres = found.Where(t => t.FuelLitres > 0).Sum(t => t.FuelLitres ?? 0),
				FraudAmount = spent.Where(t => t.DispositionId == FuelDisposition.Fraud).Sum(t => t.Amount),
				Weeks = weeks,
				Dispositions = Enumerable.Range(FuelDisposition.Pending, FuelDisposition.Max).Select(id => (short)id).Select(id => new FuelSpendDispositionDto
				{
					DispositionId = id, Transactions = spent.Count(t => t.DispositionId == id), Amount = spent.Where(t => t.DispositionId == id).Sum(t => t.Amount),
				}).ToList(),
				Drivers = drivers,
			};
		}

		private const int TopDrivers = 10;

		public async Task<FuelTransactionResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var row = await Rows(reach).Where(r => r.Transaction.Id == id).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return new(FuelTransactionOutcome.FuelTransactionNotFound);
			var t = row.Transaction;
			var dto = Fill(new FuelTransactionDto(), row, await ZoneAsync(companyId, cancellationToken));
			var changes = await mRepository.GetQueryable<FleetFuelTransactionChange>(c => c.TransactionId == id).AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken);
			var userIds = changes.Select(c => c.ChangedByUserId).Append(t.ImportedByUserId).Distinct().ToList();
			var names = await mRepository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
			var assetIds = changes.SelectMany(c => new[] { c.FromAssetId, c.ToAssetId }).OfType<int>().Distinct().ToList();
			var codes = await mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && assetIds.Contains(a.Id))).AsNoTracking()
				.ToDictionaryAsync(a => a.Id, a => a.AssetCode, cancellationToken);
			dto.ProviderNumber = t.ProviderNumber;
			dto.TankCapacityLitres = row.Capacity;
			dto.AssetEditable = AssetEditable(t, changes.Any(c => c.KindId == FuelChangeKind.Asset));
			dto.ImportedByName = names.GetValueOrDefault(t.ImportedByUserId);
			dto.CreationDate = t.CreationDate;
			dto.Changes = changes.Select(c => new FuelTransactionChangeDto
			{
				KindId = c.KindId, FromDispositionId = c.FromDispositionId, ToDispositionId = c.ToDispositionId,
				FromAssetCode = c.FromAssetId is { } from ? codes.GetValueOrDefault(from) : null, ToAssetCode = c.ToAssetId is { } to ? codes.GetValueOrDefault(to) : null,
				UserName = names.GetValueOrDefault(c.ChangedByUserId), ChangedDate = c.ChangedDate,
			}).ToList();
			dto.DistanceMetres = await DistanceAsync(companyId, t, cancellationToken);
			dto.LitresPer100Km = dto.DistanceMetres is { } d && d >= FuelEconomyCalculator.MinDistanceMetres && t.FuelLitres is > 0 ? (double)t.FuelLitres.Value / (d / 1000) * 100 : null;
			return new(FuelTransactionOutcome.Done, dto);
		}

		/// <summary>Without a match at the import there is either the file's code, or no asset, or a change by a user.</summary>
		private static bool AssetEditable(FleetFuelTransaction t, bool changed) => t.CompanyAssetId == null || t.AssetText != null || changed;

		/// <summary>
		/// The odometer difference between this purchase and the previous fuel purchase of the asset, by the baseline rule of <see cref="FuelEconomyCalculator"/>,
		/// on rows that carry only the odometer. Null whenever the readings do not tell it.
		/// </summary>
		private async Task<double?> DistanceAsync(int companyId, FleetFuelTransaction t, CancellationToken cancellationToken)
		{
			if (t.CompanyAssetId is not { } assetId) return null;
			var device = await mRepository.GetQueryable<CompanyAsset>(a => a.Id == assetId && a.CompanyId == companyId).AsNoTracking().Select(a => a.GpsDeviceId).SingleOrDefaultAsync(cancellationToken);
			if (device is not { } deviceId) return null;
			var previous = await mRepository.GetQueryable<FleetFuelTransaction>(p => p.CompanyId == companyId && p.CompanyAssetId == assetId && p.FuelLitres > 0
					&& (p.PurchaseDate < t.PurchaseDate || (p.PurchaseDate == t.PurchaseDate && p.Number < t.Number)))
				.AsNoTracking().OrderByDescending(p => p.PurchaseDate).ThenByDescending(p => p.Number).Select(p => (DateTime?)p.PurchaseDate).FirstOrDefaultAsync(cancellationToken);
			if (previous is not { } before) return null;
			var from = HourOf(before);
			var to = HourOf(t.PurchaseDate);
			if (to <= from || to - from > TimeSpan.FromDays(mOptions.MaxPeriodDays)) return null;
			var since = from - TimeSpan.FromDays(mOptions.BaselineLookbackDays);
			var rows = await mRepository.GetQueryable<GpsDeviceHourlyTotal>(h => h.GpsDeviceId == deviceId && h.HourUtc >= since && h.HourUtc < to && h.Odometer != null)
				.AsNoTracking().Select(h => new GpsDeviceHourlyTotal { GpsDeviceId = h.GpsDeviceId, HourUtc = h.HourUtc, Odometer = h.Odometer }).ToListAsync(cancellationToken);
			if (!rows.Any(r => r.HourUtc >= from)) return null;
			var economy = FuelEconomyCalculator.Calculate(deviceId, from, to, rows);
			return economy.Coverage == FuelEconomyCoverage.Full && economy.Resets == 0 ? economy.DistanceMetres : null;
		}

		private static DateTime HourOf(DateTime at) => new(at.Ticks - at.Ticks % TimeSpan.TicksPerHour, DateTimeKind.Utc);

		public async Task<FuelTransactionResult> PatchAsync(int companyId, int userId, int id, FuelTransactionPatchDto request, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			var outcome = FuelTransactionOutcome.Done;
			try
			{
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
					var t = await mAccess.Records(reach, mRepository.GetQueryable<FleetFuelTransaction>(x => x.Id == id && x.CompanyId == companyId), x => x.CompanyAssetId).AsTracking().SingleOrDefaultAsync(cancellationToken);
					if (t == null) { outcome = FuelTransactionOutcome.FuelTransactionNotFound; return; }
					if (WorkOrderRules.Version(t.LatestUpdate) != request.Version!.Trim()) { outcome = FuelTransactionOutcome.FuelTransactionChanged; return; }
					var now = mTime.GetUtcNow().UtcDateTime;
					if (request.AssetId.IsSet && request.AssetId.Value != t.CompanyAssetId)
					{
						var changed = await mRepository.GetQueryable<FleetFuelTransactionChange>(c => c.TransactionId == id && c.KindId == FuelChangeKind.Asset).AsNoTracking().AnyAsync(cancellationToken);
						if (!AssetEditable(t, changed)) { outcome = FuelTransactionOutcome.AssetFixed; return; }
						// Without an asset the transaction would leave the caller's level.
						if ((!reach.IsAll && request.AssetId.Value == null) || (request.AssetId.Value is { } asset
							&& !await mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.Id == asset && a.CompanyId == companyId)).AsNoTracking().AnyAsync(cancellationToken)))
						{
							outcome = FuelTransactionOutcome.AssetNotFound;
							return;
						}
						mRepository.Create(new FleetFuelTransactionChange
						{
							TransactionId = id, KindId = FuelChangeKind.Asset, FromAssetId = t.CompanyAssetId, ToAssetId = request.AssetId.Value, ChangedByUserId = userId, ChangedDate = now,
						});
						t.CompanyAssetId = request.AssetId.Value;
					}
					if (request.DispositionId.IsSet && request.DispositionId.Value != t.DispositionId)
					{
						mRepository.Create(new FleetFuelTransactionChange
						{
							TransactionId = id, KindId = FuelChangeKind.Disposition, FromDispositionId = t.DispositionId, ToDispositionId = request.DispositionId.Value,
							ChangedByUserId = userId, ChangedDate = now,
						});
						t.DispositionId = request.DispositionId.Value;
					}
					// A request that changes nothing writes nothing.
					await mRepository.SaveAsync(cancellationToken);
					await transaction.CommitAsync(cancellationToken);
				});
			}
			catch (DbUpdateConcurrencyException)
			{
				db.ChangeTracker.Clear();
				return new(FuelTransactionOutcome.FuelTransactionChanged);
			}
			db.ChangeTracker.Clear();
			return outcome == FuelTransactionOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : new(outcome);
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly FuelEconomyOptions mOptions;
		private readonly TimeProvider mTime;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;
	}
}
