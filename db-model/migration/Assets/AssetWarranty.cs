namespace db_model.Assets
{
	/// <summary>
	/// One warranty of an asset (any asset type). An asset has any number of them. The company is the asset's (reached through <see cref="CompanyAssetId"/>), so there is no CompanyId.
	/// The status (active, expiring soon, expired) is never stored: it is computed on read from these limits and the asset's current meters.
	/// </summary>
	public class AssetWarranty
	{
		public int Id { get; set; }
		public int CompanyAssetId { get; set; }
		/// <summary><see cref="AssetWarrantyType"/> id.</summary>
		public short WarrantyTypeId { get; set; }
		/// <summary>Trimmed; null when empty.</summary>
		public string? Provider { get; set; }
		/// <summary>Policy / contract number. Trimmed; null when empty.</summary>
		public string? PolicyNumber { get; set; }
		public DateOnly? StartDate { get; set; }
		/// <summary>The last covered day.</summary>
		public DateOnly? ExpiryDate { get; set; }
		/// <summary>Distance limit, metres, greater than 0 when set.</summary>
		public double? ExpiryMeters { get; set; }
		/// <summary>Engine-hours limit, seconds, greater than 0 when set.</summary>
		public double? ExpiryEngineSeconds { get; set; }
		public string? Notes { get; set; }
		/// <summary>UTC, set once by the service.</summary>
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
