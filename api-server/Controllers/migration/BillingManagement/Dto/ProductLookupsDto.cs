namespace api_server.BillingManagement
{
	/// <summary>The reference lists of the product dialog.</summary>
	public class ProductLookupsDto
	{
		public required List<ProductCategoryDto> Categories { get; set; }
		public required List<PricingUnitDto> PricingUnits { get; set; }
		public required List<ServiceLevelDto> ServiceLevels { get; set; }
	}

	public class ProductCategoryDto
	{
		public required short Id { get; set; }
		public required string Name { get; set; }
		/// <summary>Billed on a schedule (Subscription, Support).</summary>
		public required bool IsRecurring { get; set; }
		/// <summary>Has stock (Hardware).</summary>
		public required bool IsPhysical { get; set; }
	}

	public class PricingUnitDto
	{
		public required short Id { get; set; }
		public required string Name { get; set; }
	}

	public class ServiceLevelDto
	{
		public required short Id { get; set; }
		public required string Name { get; set; }
	}
}
