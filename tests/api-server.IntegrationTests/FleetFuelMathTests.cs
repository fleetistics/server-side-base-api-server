using api_server.Controllers.Fleet.Services;
using api_server.FleetManagement;
using db_model.Map;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>The fleet arithmetic of Fleet ▸ Fuel: totals, the range and its buckets, the row slice. Pure, no database.</summary>
public sealed class FleetFuelMathTests
{
    private static readonly DateTime Day = new(2026, 10, 28, 0, 0, 0, DateTimeKind.Utc);
    private static long Unix(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeSeconds();

    private static FuelEconomy device(int id, double? distance = null, double? engine = null, double? fuel = null, double? idle = null,
        FuelEconomyCoverage coverage = FuelEconomyCoverage.Full)
    {
        var economy = fuel is { } f && distance is { } d && d >= FuelEconomyCalculator.MinDistanceMetres ? f / (d / 1000) * 100 : (double?)null;
        var share = fuel is > 0 && idle is { } i ? Math.Min(1, i / fuel.Value) : (double?)null;
        return new FuelEconomy(id, Day, Day.AddDays(1), coverage, distance, engine, fuel, idle, economy, share, 0);
    }

    // ---- Combine ----

    [Fact]
    public void Totals_are_the_sums_and_the_economy_is_total_fuel_over_total_distance()
    {
        var t = FleetFuelMath.Combine([device(1, 100_000, 3600, 30, 3), device(2, 50_000, 7200, 20, 2)]);

        t.DistanceMetres.ShouldBe(150_000);
        t.EngineSeconds.ShouldBe(10_800);
        t.FuelLitres.ShouldBe(50);
        t.IdleFuelLitres.ShouldBe(5);
        t.LitresPer100Km!.Value.ShouldBe(50.0 / 150.0 * 100, 1e-9);
        t.IdleShare!.Value.ShouldBe(0.1, 1e-9);
    }

    [Fact]
    public void A_device_without_distance_does_not_dilute_the_fleet_economy()
    {
        // The second device used fuel but has no usable distance: its own economy is null, so it stays out of the economy (not out of the fuel total).
        var t = FleetFuelMath.Combine([device(1, 100_000, fuel: 10, idle: 1), device(2, distance: 200, fuel: 50, idle: 5)]);

        t.FuelLitres.ShouldBe(60);
        t.LitresPer100Km!.Value.ShouldBe(10.0, 1e-9);   // 10 L over 100 km, not 60 L over 100.2 km
    }

    [Fact]
    public void Idle_share_counts_only_devices_that_have_one_and_never_exceeds_one()
    {
        var t = FleetFuelMath.Combine([device(1, fuel: 10, idle: 2), device(2, fuel: 0, idle: 4), device(3, fuel: 6, idle: 9)]);

        // devices 1 and 3 have a share (device 2 has no fuel): (2 + 9) / (10 + 6) = 0.6875
        t.IdleShare!.Value.ShouldBe(0.6875, 1e-9);
        FleetFuelMath.Combine([device(1, fuel: 2, idle: 5)]).IdleShare.ShouldBe(1);
    }

    [Fact]
    public void Nothing_known_gives_nulls_and_so_does_an_empty_list()
    {
        FleetFuelMath.Combine([device(1, coverage: FuelEconomyCoverage.None), device(2, coverage: FuelEconomyCoverage.None)])
            .ShouldBe(new FleetFuelFigures(null, null, null, null, null, null));
        FleetFuelMath.Combine([]).ShouldBe(new FleetFuelFigures(null, null, null, null, null, null));
    }

    [Fact]
    public void Under_the_minimum_distance_there_is_no_fleet_economy()
    {
        var t = FleetFuelMath.Combine([device(1, distance: 400, fuel: 1), device(2, distance: 500, fuel: 1)]);

        t.DistanceMetres.ShouldBe(900);
        t.FuelLitres.ShouldBe(2);
        t.LitresPer100Km.ShouldBeNull();
    }

    // ---- period and buckets ----

    [Fact]
    public void A_range_is_rounded_down_to_the_hour_and_cut_into_consecutive_buckets_with_the_last_one_clipped()
    {
        var from = Day.AddMinutes(20);                 // 00:20 -> 00:00
        var to = Day.AddDays(3).AddHours(5).AddMinutes(59);   // 3 d 05:59 -> 3 d 05:00

        FleetFuelPeriod.TryCreate(Unix(from), Unix(to), 1, 366, out var p, out _).ShouldBeTrue();

        p.From.ShouldBe(Day);
        p.To.ShouldBe(Day.AddDays(3).AddHours(5));
        p.Buckets.Count.ShouldBe(4);
        p.Buckets[0].ShouldBe((Day, Day.AddDays(1)));
        p.Buckets[2].ShouldBe((Day.AddDays(2), Day.AddDays(3)));
        p.Buckets[3].ShouldBe((Day.AddDays(3), Day.AddDays(3).AddHours(5)));   // clipped at the range end
    }

    [Fact]
    public void Weekly_buckets_one_bucket_and_an_exact_fit()
    {
        FleetFuelPeriod.TryCreate(Unix(Day), Unix(Day.AddDays(14)), 7, 366, out var two, out _).ShouldBeTrue();
        two.Buckets.Select(b => b.To - b.From).ShouldBe([TimeSpan.FromDays(7), TimeSpan.FromDays(7)]);

        FleetFuelPeriod.TryCreate(Unix(Day), Unix(Day.AddHours(1)), 1, 366, out var one, out _).ShouldBeTrue();
        one.Buckets.ShouldBe([(Day, Day.AddHours(1))]);
    }

    [Fact]
    public void Every_rule_has_its_own_message()
    {
        string message(long from, long to, int bucket, int max = 366) { FleetFuelPeriod.TryCreate(from, to, bucket, max, out _, out var m).ShouldBeFalse(); return m; }

        message(-1, Unix(Day), 1).ShouldBe("The dates are not valid.");
        message(Unix(Day), long.MaxValue, 1).ShouldBe("The dates are not valid.");
        message(Unix(Day), Unix(Day.AddDays(2)), 2).ShouldBe("Buckets must be 1 or 7 days.");
        message(Unix(Day), Unix(Day.AddDays(2)), 0).ShouldBe("Buckets must be 1 or 7 days.");
        message(Unix(Day), Unix(Day), 1).ShouldBe("The range must contain at least one whole hour.");
        message(Unix(Day.AddMinutes(10)), Unix(Day.AddMinutes(50)), 1).ShouldBe("The range must contain at least one whole hour."); // both round to the same hour
        message(Unix(Day.AddDays(1)), Unix(Day), 1).ShouldBe("The range must contain at least one whole hour.");
        message(Unix(Day), Unix(Day.AddDays(10).AddHours(1)), 1, max: 10).ShouldBe("The range can be at most 10 days.");
        message(Unix(Day), Unix(Day.AddDays(61)), 1).ShouldBe("That range has too many buckets. Use 7-day buckets for long ranges.");
    }

    [Fact]
    public void The_limits_are_inclusive_the_maximum_period_and_sixty_buckets_are_allowed()
    {
        FleetFuelPeriod.TryCreate(Unix(Day), Unix(Day.AddDays(10)), 1, 10, out _, out _).ShouldBeTrue();
        FleetFuelPeriod.TryCreate(Unix(Day), Unix(Day.AddDays(60)), 1, 366, out var sixty, out _).ShouldBeTrue();
        sixty.Buckets.Count.ShouldBe(60);
        FleetFuelPeriod.TryCreate(Unix(Day), Unix(Day.AddDays(366)), 7, 366, out var year, out _).ShouldBeTrue();
        year.Buckets.Count.ShouldBe(53);
        year.Buckets[^1].To.ShouldBe(Day.AddDays(366));   // 366 = 52 weeks + 2 days: the last bucket is 2 days
    }

    [Fact]
    public void The_hour_rounding_is_the_one_of_FuelEconomyService()
    {
        foreach (var at in new[] { Day.AddMinutes(59).AddSeconds(59), Day.AddHours(7), DateTime.SpecifyKind(Day.AddMinutes(1), DateTimeKind.Unspecified) })
        {
            var rounded = FleetFuelPeriod.HourOf(at);
            rounded.Minute.ShouldBe(0);
            rounded.Kind.ShouldBe(DateTimeKind.Utc);
            (at - rounded).ShouldBeLessThan(TimeSpan.FromHours(1));
        }
    }

    // ---- coverage ----

    [Fact]
    public void Every_coverage_has_its_wire_value()
    {
        FleetFuelCoverage.Of(FuelEconomyCoverage.None).ShouldBe((short)0);
        FleetFuelCoverage.Of(FuelEconomyCoverage.Partial).ShouldBe((short)1);
        FleetFuelCoverage.Of(FuelEconomyCoverage.Full).ShouldBe((short)2);
        foreach (var c in Enum.GetValues<FuelEconomyCoverage>()) Should.NotThrow(() => FleetFuelCoverage.Of(c));
    }

    // ---- the slice ----

    private static GpsDeviceHourlyTotal row(int hour, double? odometer, double? engine, double? fuel, double? idle) => new()
    {
        GpsDeviceId = 1, HourUtc = Day.AddHours(hour), Odometer = odometer, EngineHours = engine, FuelTotal = fuel, FuelIdleTotal = idle,
    };

    private static void shouldEqual(FuelEconomy a, FuelEconomy b)
    {
        a.Coverage.ShouldBe(b.Coverage);
        a.DistanceMetres.ShouldBe(b.DistanceMetres);
        a.EngineSeconds.ShouldBe(b.EngineSeconds);
        a.FuelLitres.ShouldBe(b.FuelLitres);
        a.IdleFuelLitres.ShouldBe(b.IdleFuelLitres);
        a.LitresPer100Km.ShouldBe(b.LitresPer100Km);
        a.IdleShare.ShouldBe(b.IdleShare);
        a.Resets.ShouldBe(b.Resets);
    }

    [Fact]
    public void Calculating_on_the_slice_gives_exactly_what_calculating_on_every_row_gives()
    {
        var random = new Random(20261209);
        for (var round = 0; round < 300; round++)
        {
            // Random counters: each hour may carry any subset, values mostly rise, sometimes reset; the device may start late.
            var rows = new List<GpsDeviceHourlyTotal>();
            double? o = 0, e = 0, f = 0, i = 0;
            var start = random.Next(-200, 100);
            for (var h = start; h < 240; h += random.Next(1, 9))
            {
                double? next(ref double? c, double step)
                {
                    c = random.Next(30) == 0 ? random.Next(0, 5) : (c ?? 0) + random.NextDouble() * step;   // 1 in 30: a reset
                    return random.Next(4) == 0 ? null : c;                                                   // 1 in 4: not reported this hour
                }
                rows.Add(row(h, next(ref o, 60_000), next(ref e, 3000), next(ref f, 15), next(ref i, 2)));
            }
            var from = Day.AddHours(random.Next(0, 120));
            var to = from.AddHours(random.Next(1, 120));

            var full = FuelEconomyCalculator.Calculate(1, from, to, rows.Where(r => r.HourUtc < to));
            var sliced = FuelEconomyCalculator.Calculate(1, from, to, FleetFuelMath.SliceFor(rows, from, to));

            shouldEqual(sliced, full);
        }
    }

    [Fact]
    public void The_slice_holds_the_rows_of_the_bucket_and_at_most_four_baselines()
    {
        var rows = Enumerable.Range(0, 1000).Select(h => row(h, h * 10, h, h * 2, h)).ToList();

        var slice = FleetFuelMath.SliceFor(rows, Day.AddHours(500), Day.AddHours(510));

        slice.Count.ShouldBe(10 + 1);   // every counter's last earlier value is in the same row (499): one baseline row
        slice.Select(r => r.HourUtc).ShouldContain(Day.AddHours(499));
    }

    [Fact]
    public void Bucket_figures_add_up_to_the_whole_range_when_no_counter_was_reset()
    {
        var rows = new List<GpsDeviceHourlyTotal> { row(-3, 1000, 10, 100, 10) };
        for (var h = 0; h < 96; h += 5) rows.Add(row(h, 1000 + h * 800, 10 + h * 30, 100 + h * 0.5, 10 + h * 0.05));
        var from = Day;
        var to = Day.AddHours(96);
        FleetFuelPeriod.TryCreate(Unix(from), Unix(to), 1, 366, out var p, out _).ShouldBeTrue();

        var whole = FuelEconomyCalculator.Calculate(1, p.From, p.To, rows);
        var buckets = p.Buckets.Select(b => FuelEconomyCalculator.Calculate(1, b.From, b.To, FleetFuelMath.SliceFor(rows, b.From, b.To))).ToList();

        buckets.Sum(b => b.DistanceMetres ?? 0).ShouldBe(whole.DistanceMetres!.Value, 1e-6);
        buckets.Sum(b => b.FuelLitres ?? 0).ShouldBe(whole.FuelLitres!.Value, 1e-6);
        buckets.Sum(b => b.IdleFuelLitres ?? 0).ShouldBe(whole.IdleFuelLitres!.Value, 1e-6);
    }
}
