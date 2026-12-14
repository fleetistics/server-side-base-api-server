namespace api_server.FleetManagement
{
	/// <summary>
	/// Fleet ▸ Fuel (telematics part): fuel, distance, idle fuel and economy of the caller's devices over a range, as a whole and per bucket
	/// of days. Figures are null when no reading supports them; the portal shows "—".
	/// </summary>
	public sealed class FleetFuelDto
	{
		/// <summary>Start of the range actually used (UTC, rounded down to the hour).</summary>
		public DateTime From { get; set; }

		/// <summary>End of the range actually used (exclusive, UTC, rounded down to the hour).</summary>
		public DateTime To { get; set; }

		/// <summary>The bucket size in days that was used (1 or 7).</summary>
		public int BucketDays { get; set; }

		public FleetFuelTotalsDto Totals { get; set; } = default!;

		/// <summary>One entry per device of the range, also for a device without readings, by name.</summary>
		public List<FleetFuelDeviceDto> Devices { get; set; } = new();

		/// <summary>Consecutive buckets covering [From, To); the last one is clipped at <see cref="To"/>.</summary>
		public List<FleetFuelBucketDto> Buckets { get; set; } = new();
	}

	/// <summary>Fleet figures over the devices of the range.</summary>
	public sealed class FleetFuelTotalsDto
	{
		/// <summary>Devices of the range (Active / MobileLogOutInactive, not phones).</summary>
		public int DeviceCount { get; set; }

		/// <summary>Devices with at least one reading in or before the range (coverage Partial or Full).</summary>
		public int ReportingCount { get; set; }

		/// <summary>Sum of the devices' distances, metres.</summary>
		public double? DistanceMetres { get; set; }

		/// <summary>Sum of the devices' engine running time, seconds.</summary>
		public double? EngineSeconds { get; set; }

		/// <summary>Sum of the devices' fuel used, litres.</summary>
		public double? FuelLitres { get; set; }

		/// <summary>Sum of the devices' fuel used while idling, litres.</summary>
		public double? IdleFuelLitres { get; set; }

		/// <summary>Fleet economy: fuel ÷ distance over the devices that have an economy of their own.</summary>
		public double? LitresPer100Km { get; set; }

		/// <summary>Idle fuel ÷ fuel, 0 to 1, over the devices that have an idle share of their own.</summary>
		public double? IdleShare { get; set; }
	}

	/// <summary>One device's figures for the whole range (the same as <c>IFuelEconomyService.CalculateAsync</c> gives).</summary>
	public sealed class FleetFuelDeviceDto
	{
		public int DeviceId { get; set; }

		/// <summary>The device's name, or its serial number when it has none.</summary>
		public string Name { get; set; } = default!;

		/// <summary>The asset that is on this device (step 8); null when no asset holds it.</summary>
		public int? AssetId { get; set; }

		/// <summary>The asset's Asset ID.</summary>
		public string? AssetCode { get; set; }

		/// <summary>"year make model" of the asset (the non-empty parts); null when the asset has none of them or there is no asset.</summary>
		public string? AssetName { get; set; }

		/// <summary>The asset's branch (an org unit); null when there is no asset or it has no branch.</summary>
		public int? OrgUnitId { get; set; }

		public string? OrgUnitName { get; set; }

		/// <summary><see cref="FleetFuelCoverage"/>: 0 None (nothing known), 1 Partial (a counter's first reading came inside the range), 2 Full.</summary>
		public short Coverage { get; set; }

		public double? DistanceMetres { get; set; }
		public double? EngineSeconds { get; set; }
		public double? FuelLitres { get; set; }
		public double? IdleFuelLitres { get; set; }
		public double? LitresPer100Km { get; set; }

		/// <summary>Idle fuel ÷ fuel, 0 to 1.</summary>
		public double? IdleShare { get; set; }

		/// <summary>Steps where a counter went down (replaced device or reset); skipped, not counted as negative use.</summary>
		public int Resets { get; set; }
	}

	/// <summary>The fleet's figures for one bucket of the range.</summary>
	public sealed class FleetFuelBucketDto
	{
		public DateTime From { get; set; }

		/// <summary>Exclusive; the last bucket ends at the range end.</summary>
		public DateTime To { get; set; }

		public double? DistanceMetres { get; set; }
		public double? FuelLitres { get; set; }
		public double? IdleFuelLitres { get; set; }
	}
}
