using db_model.Assets;
using db_model.Companies;

namespace db_model.FleetManagement
{
	/// <summary>One purchase on a fuel card, imported from the provider's file. It is never edited or deleted: only its disposition, and an asset the import did not find.</summary>
	public class FleetFuelTransaction
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Per company from 1, shown as F-1.</summary>
		public int Number { get; set; }
		/// <summary>UTC.</summary>
		public DateTime PurchaseDate { get; set; }
		public string? DriverName { get; set; }
		/// <summary>The only part of the card number that is ever stored.</summary>
		public string CardLast4 { get; set; } = default!;
		public int? CompanyAssetId { get; set; }
		/// <summary>The asset code of the file when no asset matched it.</summary>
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
		/// <summary>The transaction number of the card provider.</summary>
		public string? ProviderNumber { get; set; }
		/// <summary><see cref="FuelDisposition"/></summary>
		public short DispositionId { get; set; }
		public int ImportedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }

		public Company? Company { get; set; }
		public CompanyAsset? CompanyAsset { get; set; }
	}

	/// <summary>The last fuel transaction number of a company. Its row is also the lock of the company's imports.</summary>
	public class FleetFuelTransactionCounter
	{
		public int CompanyId { get; set; }
		public int LastNumber { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A change of the disposition or of the asset.</summary>
	public class FleetFuelTransactionChange
	{
		public int Id { get; set; }
		public int TransactionId { get; set; }
		/// <summary><see cref="FuelChangeKind"/></summary>
		public short KindId { get; set; }
		public short? FromDispositionId { get; set; }
		public short? ToDispositionId { get; set; }
		public int? FromAssetId { get; set; }
		public int? ToAssetId { get; set; }
		public int ChangedByUserId { get; set; }
		public DateTime ChangedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public static class FuelDisposition
	{
		public const short Pending = 1;
		public const short Approved = 2;
		public const short Flagged = 3;
		public const short Fraud = 4;
		public const short Max = 4;
	}

	public static class FuelChangeKind
	{
		public const short Disposition = 1;
		public const short Asset = 2;
		public const short Max = 2;
	}

	public static class FuelTransactionLimits
	{
		public const int Text = 200;
		public const int ProviderNumber = 100;
		public const int ImportRows = 5000;
		public const int PageSize = 100;
		public const int MinYear = 1990;
		/// <summary>The largest values the columns hold.</summary>
		public const decimal MaxMoney = 9999999999.99m;
		public const decimal MaxLitres = 9999999.999m;
		public const decimal MaxPricePerLitre = 999999.999999m;
		public const decimal LitresPerGallon = 3.785411784m;
		/// <summary>Over the free room of the tank, but less than this, is rounding.</summary>
		public const double OverCapToleranceLitres = 0.1;
		public const decimal AmountTolerance = 0.02m;
	}
}
