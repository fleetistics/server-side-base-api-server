using System.ComponentModel.DataAnnotations;
using db_model.Assets;

namespace api_server.Assets
{
	/// <summary>The company's accessory choices for the asset form.</summary>
	public class AccessoryCatalogDto
	{
		/// <summary>The catalog in order: the company's own once it has saved one (it can be empty), else the defaults.</summary>
		public List<string> Names { get; set; } = new();
		/// <summary>The defaults every company starts from; "restore defaults" saves this list.</summary>
		public List<string> DefaultNames { get; set; } = new();
		/// <summary>True once the company has saved its catalog.</summary>
		public bool IsCustomized { get; set; }
	}

	/// <summary>Replaces the whole catalog. Names are cleaned (trimmed, case-insensitive duplicates dropped, order kept).</summary>
	public class AccessoryCatalogPutDto : IValidatableObject
	{
		[Required, MaxLength(CompanyAssetLimits.MaxCatalogItems)]
		public required List<string> Names { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			var r = new List<ValidationResult>();
			AssetRules.AccessoryNames(r, Names, CompanyAssetLimits.MaxCatalogItems, "Names");
			return r;
		}
	}
}
