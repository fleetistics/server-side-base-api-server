using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	/// <summary>One line of the CSV file, as text.</summary>
	public class ProductImportRowDto
	{
		/// <summary>The line number in the file, for the answer.</summary>
		public int Line { get; set; }
		public string? Sku { get; set; }
		public string? Name { get; set; }
		public string? Category { get; set; }
		public string? Price { get; set; }
		public string? Unit { get; set; }
		public string? Vendor { get; set; }
		public string? Active { get; set; }
	}

	public class ProductImportDto : IValidatableObject
	{
		public const int MaxRows = 1000;

		public List<ProductImportRowDto?>? Rows { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (Rows == null || Rows.Count == 0) yield return new ValidationResult("The file has no rows.", ["Rows"]);
			else if (Rows.Count > MaxRows) yield return new ValidationResult($"At most {MaxRows} rows can be imported at once.", ["Rows"]);
			else if (Rows.Any(r => r == null)) yield return new ValidationResult("A row cannot be empty.", ["Rows"]);
		}
	}

	public class ProductImportSkipDto
	{
		public int Line { get; set; }
		public required string Reason { get; set; }
	}

	public class ProductImportResultDto
	{
		public int Added { get; set; }
		public required List<ProductImportSkipDto> Skipped { get; set; }
	}
}
