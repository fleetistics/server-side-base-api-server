using System.ComponentModel.DataAnnotations;

namespace api_server.Assets
{
	/// <summary>One line of the CSV file, as text.</summary>
	public class AssetImportRowDto
	{
		/// <summary>The line number in the file, for the answer.</summary>
		public int Line { get; set; }
		public string? AssetCode { get; set; }
		public string? Type { get; set; }
		public string? Year { get; set; }
		public string? Make { get; set; }
		public string? Model { get; set; }
		public string? Vin { get; set; }
		public string? Status { get; set; }
		public string? Branch { get; set; }
		public string? Group { get; set; }
		public string? Ownership { get; set; }
		/// <summary>Name or email of an active member.</summary>
		public string? Operator { get; set; }
	}

	public class AssetImportDto : IValidatableObject
	{
		public const int MaxRows = 1000;

		public List<AssetImportRowDto?>? Rows { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (Rows == null || Rows.Count == 0) yield return new ValidationResult("The file has no rows.", ["Rows"]);
			else if (Rows.Count > MaxRows) yield return new ValidationResult($"At most {MaxRows} rows can be imported at once.", ["Rows"]);
			else if (Rows.Any(r => r == null)) yield return new ValidationResult("A row cannot be empty.", ["Rows"]);
		}
	}

	public class AssetImportSkipDto
	{
		public int Line { get; set; }
		public required string Reason { get; set; }
	}

	public class AssetImportResultDto
	{
		public int Added { get; set; }
		public required List<AssetImportSkipDto> Skipped { get; set; }
	}
}
