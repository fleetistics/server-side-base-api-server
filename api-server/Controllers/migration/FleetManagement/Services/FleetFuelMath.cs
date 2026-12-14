using api_server.Controllers.Fleet.Services;
using db_model.Map;

namespace api_server.FleetManagement
{
	/// <summary>Wire values of <see cref="FleetFuelDeviceDto.Coverage"/>; the numbers are the contract with the portal.</summary>
	public static class FleetFuelCoverage
	{
		public const short None = 0;
		public const short Partial = 1;
		public const short Full = 2;

		/// <summary>An explicit mapping, so reordering <see cref="FuelEconomyCoverage"/> can never change what goes over the wire.</summary>
		public static short Of(FuelEconomyCoverage coverage) => coverage switch
		{
			FuelEconomyCoverage.None => None,
			FuelEconomyCoverage.Partial => Partial,
			FuelEconomyCoverage.Full => Full,
			_ => throw new ArgumentOutOfRangeException(nameof(coverage)),
		};
	}

	/// <summary>The sums of a group of devices; every member is null when nothing contributed to it.</summary>
	public sealed record FleetFuelFigures(double? DistanceMetres, double? EngineSeconds, double? FuelLitres, double? IdleFuelLitres,
		double? LitresPer100Km, double? IdleShare);

	/// <summary>A validated range with its buckets.</summary>
	public sealed record FleetFuelPeriod(DateTime From, DateTime To, int BucketDays, IReadOnlyList<(DateTime From, DateTime To)> Buckets)
	{
		public const int MaxBuckets = 60;
		private const long MaxUnixSeconds = 4_102_444_800; // 2100-01-01

		/// <summary>The start of the hour, UTC: the same rule as the private helper of <c>FuelEconomyService</c>.</summary>
		public static DateTime HourOf(DateTime at)
		{
			var utc = at.Kind == DateTimeKind.Local ? at.ToUniversalTime() : DateTime.SpecifyKind(at, DateTimeKind.Utc);
			return new DateTime(utc.Ticks - utc.Ticks % TimeSpan.TicksPerHour, DateTimeKind.Utc);
		}

		/// <summary>False with a sentence the user can read when a rule is broken.</summary>
		public static bool TryCreate(long fromUnix, long toUnix, int bucketDays, int maxPeriodDays, out FleetFuelPeriod period, out string message)
		{
			period = default!;
			if (fromUnix < 0 || toUnix < 0 || fromUnix > MaxUnixSeconds || toUnix > MaxUnixSeconds)
			{
				message = "The dates are not valid.";
				return false;
			}
			if (bucketDays != 1 && bucketDays != 7)
			{
				message = "Buckets must be 1 or 7 days.";
				return false;
			}
			var from = HourOf(DateTimeOffset.FromUnixTimeSeconds(fromUnix).UtcDateTime);
			var to = HourOf(DateTimeOffset.FromUnixTimeSeconds(toUnix).UtcDateTime);
			if (to <= from)
			{
				message = "The range must contain at least one whole hour.";
				return false;
			}
			if (to - from > TimeSpan.FromDays(maxPeriodDays))
			{
				message = $"The range can be at most {maxPeriodDays} days.";
				return false;
			}
			var step = TimeSpan.FromDays(bucketDays);
			var count = (long)Math.Ceiling((to - from) / step);
			if (count > MaxBuckets)
			{
				message = "That range has too many buckets. Use 7-day buckets for long ranges.";
				return false;
			}
			var buckets = new List<(DateTime From, DateTime To)>((int)count);
			for (var k = 0; k < count; k++)
			{
				var start = from + k * step;
				var end = start + step;
				buckets.Add((start, end < to ? end : to));
			}
			period = new FleetFuelPeriod(from, to, bucketDays, buckets);
			message = "";
			return true;
		}
	}

	/// <summary>The fleet arithmetic on results already calculated, so it can be tested without a database.</summary>
	public static class FleetFuelMath
	{
		/// <summary>
		/// Sum of every non-null figure over the devices (null when none has it). Economy is Σ fuel ÷ (Σ distance / 1000) × 100 over the devices whose own
		/// economy is not null (a device without distance never dilutes it), null when there are none or Σ distance is below the calculator's minimum.
		/// Idle share is min(1, Σ idle ÷ Σ fuel) over the devices whose own share is not null.
		/// </summary>
		public static FleetFuelFigures Combine(IEnumerable<FuelEconomy> devices)
		{
			double? distance = null, engine = null, fuel = null, idle = null;
			double econFuel = 0, econDistance = 0, shareIdle = 0, shareFuel = 0;
			var anyEconomy = false;
			var anyShare = false;
			foreach (var d in devices)
			{
				distance = add(distance, d.DistanceMetres);
				engine = add(engine, d.EngineSeconds);
				fuel = add(fuel, d.FuelLitres);
				idle = add(idle, d.IdleFuelLitres);
				if (d.LitresPer100Km != null)
				{
					anyEconomy = true;
					econFuel += d.FuelLitres ?? 0;
					econDistance += d.DistanceMetres ?? 0;
				}
				if (d.IdleShare != null)
				{
					anyShare = true;
					shareIdle += d.IdleFuelLitres ?? 0;
					shareFuel += d.FuelLitres ?? 0;
				}
			}
			double? economy = anyEconomy && econDistance >= FuelEconomyCalculator.MinDistanceMetres ? econFuel / (econDistance / 1000) * 100 : null;
			double? share = anyShare && shareFuel > 0 ? Math.Min(1, shareIdle / shareFuel) : null;
			return new FleetFuelFigures(distance, engine, fuel, idle, economy, share);
		}

		/// <summary>
		/// The rows <see cref="FuelEconomyCalculator.Calculate"/> needs for [from, to): the rows inside it plus, for each of the four counters, the last
		/// earlier row that has a value for that counter (the calculator uses nothing else of the older rows, so the result is the same as with every row).
		/// </summary>
		/// <param name="orderedRows">One device's rows ordered by HourUtc.</param>
		public static IReadOnlyList<GpsDeviceHourlyTotal> SliceFor(IReadOnlyList<GpsDeviceHourlyTotal> orderedRows, DateTime from, DateTime to)
		{
			var result = new List<GpsDeviceHourlyTotal>();
			GpsDeviceHourlyTotal? odometer = null, engine = null, fuel = null, idle = null;
			foreach (var row in orderedRows)
			{
				if (row.HourUtc >= to) break;
				if (row.HourUtc < from)
				{
					if (row.Odometer != null) odometer = row;
					if (row.EngineHours != null) engine = row;
					if (row.FuelTotal != null) fuel = row;
					if (row.FuelIdleTotal != null) idle = row;
				}
				else
				{
					result.Add(row);
				}
			}
			var baselines = new[] { odometer, engine, fuel, idle }.Where(r => r != null).Distinct().Select(r => r!);
			result.AddRange(baselines);
			return result;
		}

		private static double? add(double? sum, double? value) => value == null ? sum : (sum ?? 0) + value.Value;
	}
}
