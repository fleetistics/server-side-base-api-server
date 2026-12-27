using System.ComponentModel.DataAnnotations;
using db_model.FleetManagement;
using exs.commons.Json;

namespace api_server.FleetManagement
{
	/// <summary>One row of the file, as text. The card is cut to its last four digits before anything else happens to it.</summary>
	public class FuelImportRowDto
	{
		public int Line { get; set; }
		public string? Date { get; set; }
		public string? Time { get; set; }
		public string? Driver { get; set; }
		public string? Card { get; set; }
		public string? Asset { get; set; }
		public string? Station { get; set; }
		public string? FuelVolume { get; set; }
		public string? Price { get; set; }
		public string? FuelAmount { get; set; }
		public string? DefVolume { get; set; }
		public string? DefAmount { get; set; }
		public string? NonFuelAmount { get; set; }
		public string? StartPercent { get; set; }
		public string? EndPercent { get; set; }
		public string? TransactionNumber { get; set; }
	}

	public class FuelImportDto : IValidatableObject
	{
		/// <summary>The unit of the file's volumes and price: "gal" or "l".</summary>
		[Required] public string? VolumeUnit { get; set; }
		[Required] public List<FuelImportRowDto>? Rows { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext context)
		{
			if (VolumeUnit is not ("gal" or "l")) yield return new ValidationResult("Choose gallons or litres.", [nameof(VolumeUnit)]);
			if (Rows == null || Rows.Count == 0) yield return new ValidationResult("The file has no rows.", [nameof(Rows)]);
			else if (Rows.Count > FuelTransactionLimits.ImportRows) yield return new ValidationResult($"A file can have at most {FuelTransactionLimits.ImportRows} rows.", [nameof(Rows)]);
			else if (Rows.Any(r => r == null)) yield return new ValidationResult("A row is empty.", [nameof(Rows)]);
		}
	}

	/// <summary>A row that is, or was, imported.</summary>
	public class FuelImportGoodDto
	{
		public int Line { get; set; }
		public DateOnly Date { get; set; }
		public TimeOnly Time { get; set; }
		public string? DriverName { get; set; }
		public string CardLast4 { get; set; } = default!;
		public string? AssetCode { get; set; }
		/// <summary>The code of the file when no asset matched it.</summary>
		public string? AssetText { get; set; }
		public string? Station { get; set; }
		public decimal? FuelLitres { get; set; }
		public decimal? PricePerLitre { get; set; }
		public decimal FuelAmount { get; set; }
		public decimal? DefLitres { get; set; }
		public decimal DefAmount { get; set; }
		public decimal NonFuelAmount { get; set; }
		public decimal? StartPercent { get; set; }
		public decimal? EndPercent { get; set; }
		public string? ProviderNumber { get; set; }
	}

	public class FuelImportNoteDto
	{
		public int Line { get; set; }
		public string Reason { get; set; } = default!;
	}

	public class FuelImportResultDto
	{
		/// <summary>The rows that were added, or that an import would add.</summary>
		public List<FuelImportGoodDto> Good { get; set; } = [];
		public List<FuelImportNoteDto> Repeated { get; set; } = [];
		public List<FuelImportNoteDto> Bad { get; set; } = [];
		/// <summary>Good rows without an asset.</summary>
		public List<FuelImportNoteDto> Unmatched { get; set; } = [];
		/// <summary>Good rows whose amount differs from volume times price; the file's amount is kept.</summary>
		public List<FuelImportNoteDto> Differing { get; set; } = [];
		/// <summary>The company's time zone, in which the file's times are read.</summary>
		public string TimeZoneId { get; set; } = default!;
	}

	public class FuelTransactionRowDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		/// <summary>The company's calendar date and clock time of the purchase.</summary>
		public DateOnly Date { get; set; }
		public TimeOnly Time { get; set; }
		public string? DriverName { get; set; }
		public string CardLast4 { get; set; } = default!;
		public int? AssetId { get; set; }
		public string? AssetCode { get; set; }
		public string? AssetText { get; set; }
		public string? Station { get; set; }
		public decimal? FuelLitres { get; set; }
		public decimal? PricePerLitre { get; set; }
		public decimal FuelAmount { get; set; }
		public decimal? DefLitres { get; set; }
		public decimal DefAmount { get; set; }
		public decimal NonFuelAmount { get; set; }
		public decimal? StartPercent { get; set; }
		public decimal? EndPercent { get; set; }
		/// <summary>Litres more than the tank could hold; null when the tank's capacity or the volume is not known.</summary>
		public double? OverCapLitres { get; set; }
		public short DispositionId { get; set; }
		public string Version { get; set; } = default!;
	}

	public class FuelTotalsDto
	{
		public decimal FuelAmount { get; set; }
		public decimal DefAmount { get; set; }
		public decimal NonFuelAmount { get; set; }
		/// <summary>Over the rows whose figure is known.</summary>
		public double OverCapLitres { get; set; }
	}

	public class FuelTransactionPageDto
	{
		public List<FuelTransactionRowDto> Items { get; set; } = [];
		public int TotalMatching { get; set; }
		/// <summary>Over all matching rows, not only this page.</summary>
		public FuelTotalsDto Totals { get; set; } = new();
	}

	public class FuelTransactionExportDto
	{
		public List<FuelTransactionRowDto> Items { get; set; } = [];
	}

	public class FuelTransactionChangeDto
	{
		public short KindId { get; set; }
		public short? FromDispositionId { get; set; }
		public short? ToDispositionId { get; set; }
		public string? FromAssetCode { get; set; }
		public string? ToAssetCode { get; set; }
		public string? UserName { get; set; }
		public DateTime ChangedDate { get; set; }
	}

	public class FuelTransactionDto : FuelTransactionRowDto
	{
		public string? ProviderNumber { get; set; }
		public double? TankCapacityLitres { get; set; }
		/// <summary>Since the previous fuel purchase of the asset, from the device's hourly odometer; null when the readings do not tell it.</summary>
		public double? DistanceMetres { get; set; }
		public double? LitresPer100Km { get; set; }
		/// <summary>True when the import found no asset, so it can be set, corrected or cleared.</summary>
		public bool AssetEditable { get; set; }
		public string? ImportedByName { get; set; }
		public DateTime CreationDate { get; set; }
		public List<FuelTransactionChangeDto> Changes { get; set; } = [];
	}

	public class FuelTransactionPatchDto : IValidatableObject
	{
		[Required] public string? Version { get; set; }
		public Optional<short> DispositionId { get; set; }
		public Optional<int?> AssetId { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext context)
		{
			if (DispositionId.IsSet && DispositionId.Value is < FuelDisposition.Pending or > FuelDisposition.Max) yield return new ValidationResult("Choose a disposition.", [nameof(DispositionId)]);
		}
	}
}
