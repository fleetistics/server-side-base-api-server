namespace db_model.Assets
{
	/// <summary>A name in a company's accessory catalog (the choices of the asset form). Shown in Id order. Exists only once the company has customised the catalog (<see cref="AccessoryCatalogState"/>); until then the defaults in code are shown.</summary>
	public class AccessoryCatalogItem
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Unique per company, case-insensitively.</summary>
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
