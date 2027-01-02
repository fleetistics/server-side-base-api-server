using api_server.CompanySettings;
using db_model.Assets;
using db_model.FleetManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	public interface IFuelImportService
	{
		/// <summary>Reads the rows and says what an import would do. Writes nothing.</summary>
		Task<FuelImportResultDto> CheckAsync(int companyId, int userId, FuelImportDto request, CancellationToken cancellationToken);
		/// <summary>Adds the good rows. Repeats are looked for under the company's lock, so two imports of one file give one set.</summary>
		Task<FuelImportResultDto> ImportAsync(int companyId, int userId, FuelImportDto request, CancellationToken cancellationToken);
	}

	/// <summary>Import of a fuel card provider's file. Rows and request bodies are never logged.</summary>
	public sealed class FuelImportService : IFuelImportService
	{
		public FuelImportService(IRepository repository, ICompanySettingsService settings, TimeProvider time, ILogger<FuelImportService> logger, api_server.OrgAccess.IOrgAccessService access)
		{
			mAccess = access;
			mRepository = repository;
			mSettings = settings;
			mTime = time;
			mLogger = logger;
		}

		/// <summary>A stored transaction, or an earlier row of the file, as far as repeats care.</summary>
		private sealed record Known(string Name, int? Line, string? ProviderNumber, string CardLast4, DateTime PurchaseDate, string? Station, decimal FuelAmount, decimal DefAmount, decimal NonFuelAmount)
		{
			public (string, DateTime, string, decimal, decimal, decimal) Key => (CardLast4, PurchaseDate, (Station ?? "").ToUpperInvariant(), FuelAmount, DefAmount, NonFuelAmount);
		}

		private sealed record Plan(FuelImportResultDto Result, List<(FuelParsedRow Row, int? AssetId)> Good);

		public async Task<FuelImportResultDto> CheckAsync(int companyId, int userId, FuelImportDto request, CancellationToken cancellationToken) =>
			(await PlanAsync(await mAccess.ReachAsync(companyId, userId, cancellationToken), request, cancellationToken)).Result;

		public async Task<FuelImportResultDto> ImportAsync(int companyId, int userId, FuelImportDto request, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			Plan plan = null!;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				// The company's counter row first: it is locked until the commit, so another import waits here and then sees these rows.
				var last = (await db.Database.SqlQuery<int>($"""
					INSERT INTO fleet_fuel_transaction_counter ("CompanyId", "LastNumber")
					VALUES ({companyId}, 0)
					ON CONFLICT ("CompanyId") DO UPDATE SET "LastNumber" = fleet_fuel_transaction_counter."LastNumber"
					RETURNING "LastNumber" AS "Value"
					""").ToListAsync(cancellationToken)).Single();
				plan = await PlanAsync(await mAccess.ReachAsync(companyId, userId, cancellationToken), request, cancellationToken);
				if (plan.Good.Count == 0) return;
				var now = mTime.GetUtcNow().UtcDateTime;
				// Added as one range: one by one, 5000 rows took ten times as long.
				db.AddRange(plan.Good.Select(g =>
				{
					var (row, assetId) = g;
					return new FleetFuelTransaction
					{
						CompanyId = companyId, Number = ++last, PurchaseDate = row.PurchaseDate, DriverName = row.DriverName, CardLast4 = row.CardLast4, CompanyAssetId = assetId,
						AssetText = assetId == null ? AssetText(row.AssetCell) : null, Station = row.Station, FuelLitres = row.FuelLitres, PricePerLitre = row.PricePerLitre,
						FuelAmount = row.FuelAmount, DefLitres = row.DefLitres, DefAmount = row.DefAmount, NonFuelAmount = row.NonFuelAmount, StartPercent = row.StartPercent,
						EndPercent = row.EndPercent, ProviderNumber = row.ProviderNumber, DispositionId = FuelDisposition.Pending, ImportedByUserId = userId, CreationDate = now,
					};
				}));
				await mRepository.SaveAsync(cancellationToken);
				await db.Database.ExecuteSqlAsync($"""UPDATE fleet_fuel_transaction_counter SET "LastNumber" = {last} WHERE "CompanyId" = {companyId}""", cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			mLogger.LogInformation("Fuel card import of company {CompanyId}: {Added} added, {Repeated} repeated, {Bad} bad", companyId, plan.Result.Good.Count, plan.Result.Repeated.Count, plan.Result.Bad.Count);
			return plan.Result;
		}

		/// <summary>The unmatched code of the file, with card-like digits masked before it is shortened.</summary>
		private static string? AssetText(string? cell)
		{
			if (cell == null) return null;
			var text = FuelImportRules.Mask(cell);
			return text.Length > CompanyAssetLimits.AssetCode ? text[..CompanyAssetLimits.AssetCode] : text;
		}

		private async Task<Plan> PlanAsync(api_server.OrgAccess.OrgReach reach, FuelImportDto request, CancellationToken cancellationToken)
		{
			var companyId = reach.CompanyId;
			var zone = AuditLogs.AuditLogRules.ZoneOf(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken));
			var now = mTime.GetUtcNow().UtcDateTime;
			var gallons = request.VolumeUnit == "gal";
			var rows = request.Rows!.Select(r => FuelImportRules.Parse(r, gallons, zone, now)).ToList();
			var readable = rows.Where(r => r.Error == null).ToList();

			// The registry compares codes without regard to case (the column's collation).
			var codes = readable.Where(r => r.AssetCell is { Length: <= CompanyAssetLimits.AssetCode }).Select(r => r.AssetCell!).Distinct().ToList();
			// An asset outside the caller's level is unknown to the file.
			var assets = (await mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && codes.Contains(a.AssetCode))).AsNoTracking()
				.Select(a => new { a.Id, a.AssetCode }).ToListAsync(cancellationToken)).ToDictionary(a => a.AssetCode, a => (a.Id, a.AssetCode), StringComparer.OrdinalIgnoreCase);

			var numbers = readable.Where(r => r.ProviderNumber != null).Select(r => r.ProviderNumber!).Distinct().ToList();
			var dates = readable.Select(r => r.PurchaseDate).Distinct().ToList();
			var stored = await mRepository.GetQueryable<FleetFuelTransaction>(t => t.CompanyId == companyId
					&& (dates.Contains(t.PurchaseDate) || (t.ProviderNumber != null && numbers.Contains(t.ProviderNumber))))
				.AsNoTracking().OrderBy(t => t.Number).ToListAsync(cancellationToken);

			var byNumber = new Dictionary<string, Known>(StringComparer.OrdinalIgnoreCase);
			var byKey = new Dictionary<(string, DateTime, string, decimal, decimal, decimal), List<Known>>();
			void Remember(Known known)
			{
				if (known.ProviderNumber != null) byNumber.TryAdd(known.ProviderNumber, known);
				if (!byKey.TryGetValue(known.Key, out var list)) byKey[known.Key] = list = [];
				list.Add(known);
			}
			foreach (var t in stored)
			{
				Remember(new Known($"F-{t.Number}", null, t.ProviderNumber, t.CardLast4, t.PurchaseDate, t.Station, t.FuelAmount, t.DefAmount, t.NonFuelAmount));
			}

			var result = new FuelImportResultDto { TimeZoneId = zone.Id };
			var good = new List<(FuelParsedRow, int?)>();
			foreach (var row in rows)
			{
				if (row.Error != null)
				{
					result.Bad.Add(new() { Line = row.Line, Reason = row.Error });
					continue;
				}
				var mine = new Known($"line {row.Line}", row.Line, row.ProviderNumber, row.CardLast4, row.PurchaseDate, row.Station, row.FuelAmount, row.DefAmount, row.NonFuelAmount);
				if (Repeat(mine, byNumber, byKey) is { } reason)
				{
					result.Repeated.Add(new() { Line = row.Line, Reason = reason });
					continue;
				}
				Remember(mine);

				var found = row.AssetCell != null && assets.TryGetValue(row.AssetCell, out var asset) ? asset : ((int Id, string AssetCode)?)null;
				var text = found == null ? AssetText(row.AssetCell) : null;
				good.Add((row, found?.Id));
				result.Good.Add(new FuelImportGoodDto
				{
					Line = row.Line, Date = row.Date, Time = row.Time, DriverName = row.DriverName, CardLast4 = row.CardLast4, AssetCode = found?.AssetCode, AssetText = text,
					Station = row.Station, FuelLitres = row.FuelLitres, PricePerLitre = row.PricePerLitre, FuelAmount = row.FuelAmount, DefLitres = row.DefLitres,
					DefAmount = row.DefAmount, NonFuelAmount = row.NonFuelAmount, StartPercent = row.StartPercent, EndPercent = row.EndPercent, ProviderNumber = row.ProviderNumber,
				});
				if (found == null) result.Unmatched.Add(new() { Line = row.Line, Reason = text == null ? "No asset in the file." : $"No asset with the code {text}." });
				if (row.Differs) result.Differing.Add(new() { Line = row.Line, Reason = "The fuel amount differs from volume times price; the amount of the file is kept." });
			}
			return new Plan(result, good);
		}

		/// <summary>Why the row is already there; null when it is a purchase of its own.</summary>
		private static string? Repeat(Known row, Dictionary<string, Known> byNumber, Dictionary<(string, DateTime, string, decimal, decimal, decimal), List<Known>> byKey)
		{
			if (row.ProviderNumber != null && byNumber.TryGetValue(row.ProviderNumber, out var numbered))
			{
				if (numbered.Key == row.Key) return numbered.Line == null ? $"Already imported as {numbered.Name}." : $"Same as {numbered.Name}.";
				return numbered.Line == null
					? $"The transaction number belongs to {numbered.Name}, which has other values. Not imported."
					: $"The transaction number is also on {numbered.Name}, with other values. Not imported.";
			}
			if (!byKey.TryGetValue(row.Key, out var same)) return null;
			// Two rows with different numbers are two purchases.
			var match = same.FirstOrDefault(k => row.ProviderNumber == null || k.ProviderNumber == null);
			if (match == null) return null;
			return match.Line == null ? $"Already imported as {match.Name}." : $"Same as {match.Name}. If this is a second purchase, give both rows a transaction number.";
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;
		private readonly ILogger<FuelImportService> mLogger;
	}
}
