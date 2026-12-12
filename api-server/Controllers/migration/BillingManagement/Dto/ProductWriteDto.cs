using System.ComponentModel.DataAnnotations;
using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The whole product form (create and update share it). A field left out is cleared or defaulted, and Tiers null removes all tiers.
	/// Sku 1..40 (letters, digits, '-', '_', '.'; stored upper-case), Name 1..120, Description at most 500, Price 0..1,000,000 with at most 2 decimals (null = 0),
	/// Unit at most 30 (blank = "each"), MaxLicenses 1..10,000 for the Per user level (ignored and stored as 1 for Account), VendorContact at most 120, VendorPhone at most 40, at most 20 tiers.
	/// </summary>
	public abstract class ProductWriteDto : IValidatableObject
	{
		public string? Sku { get; set; }

		public string? Name { get; set; }

		public string? Description { get; set; }

		public short CategoryId { get; set; }

		public decimal? Price { get; set; }

		public string? Unit { get; set; }

		public bool IsActive { get; set; } = true;

		public short ServiceLevelId { get; set; }

		public int? MaxLicenses { get; set; }

		public int? VendorCompanyId { get; set; }

		public string? VendorContact { get; set; }

		public string? VendorPhone { get; set; }

		public List<ProductTierDto>? Tiers { get; set; }

		// No attribute checks on this body (they would stop MVC from running this method, hiding the other field errors):
		// every rule, including required, lengths with the raw slack, and the tiers count, lives in ProductRules.Check so all errors come back at once.
		public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => ProductRules.Check(this);
	}

	/// <summary>A new product.</summary>
	public class ProductCreateDto : ProductWriteDto
	{
	}

	/// <summary>Replaces the product: the form plus the LatestUpdate the client loaded it with (required).</summary>
	public class ProductPutDto : ProductWriteDto
	{
		/// <summary>The <c>Version</c> of the product as the client loaded it (required, sent back unchanged).</summary>
		public string? Version { get; set; }

		public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (!ProductRules.TryParseVersion(Version, out _)) yield return new ValidationResult("Version is required and must be the Version of the product as loaded.", ["Version"]);
			foreach (var e in base.Validate(validationContext)) yield return e;
		}
	}
}
