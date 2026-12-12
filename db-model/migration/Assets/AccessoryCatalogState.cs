namespace db_model.Assets
{
	/// <summary>Marks that a company has customised its accessory catalog, so an empty catalog stays empty instead of showing the defaults. Shared primary key: the company.</summary>
	public class AccessoryCatalogState
	{
		public int CompanyId { get; set; }
		/// <summary>UTC, when the catalog was first saved.</summary>
		public DateTime CustomizedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
