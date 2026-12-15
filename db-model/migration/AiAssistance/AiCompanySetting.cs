namespace db_model.AiAssistance
{
	/// <summary>The AI settings of one company. One row per company that changed something; no row = the defaults from <c>Ai:Agent</c> in the configuration.</summary>
	public class AiCompanySetting
	{
		public int Id { get; set; }
		/// <summary>Unique: one row per company.</summary>
		public int CompanyId { get; set; }
		/// <summary>US dollars per US gallon, used to turn the measured idle fuel into money. Null = the default (3.75).</summary>
		public decimal? FuelPricePerGallon { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
