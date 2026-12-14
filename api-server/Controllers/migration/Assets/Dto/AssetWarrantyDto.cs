namespace api_server.Assets
{
	/// <summary>A stored warranty of an asset with its computed status (the asset's current meters and the company's today).</summary>
	public class AssetWarrantyDto
	{
		public int Id { get; set; }
		public short WarrantyTypeId { get; set; }
		public string? Provider { get; set; }
		public string? PolicyNumber { get; set; }
		public DateOnly? StartDate { get; set; }
		public DateOnly? ExpiryDate { get; set; }
		/// <summary>Metres.</summary>
		public double? ExpiryMeters { get; set; }
		/// <summary>Seconds.</summary>
		public double? ExpiryEngineSeconds { get; set; }
		public string? Notes { get; set; }
		public WarrantyEvaluationDto Evaluation { get; set; } = new();
	}
}
