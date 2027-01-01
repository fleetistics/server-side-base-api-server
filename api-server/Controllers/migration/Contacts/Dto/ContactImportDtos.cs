using System.ComponentModel.DataAnnotations;
using api_server.Controllers.Contacts.Dto;

namespace api_server.Controllers.Contacts.Dto
{
	/// <summary>One line of the CSV file, as text.</summary>
	public class ContactImportRowDto
	{
		/// <summary>The line number in the file, for the answer.</summary>
		public int Line { get; set; }
		public string? Name { get; set; }
		public string? Company { get; set; }
		public string? Type { get; set; }
		public string? Title { get; set; }
		public string? Email { get; set; }
		public string? Phone { get; set; }
		public string? Status { get; set; }
	}

	public class ContactImportDto : IValidatableObject
	{
		public const int MaxRows = 1000;

		public List<ContactImportRowDto?>? Rows { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (Rows == null || Rows.Count == 0) yield return new ValidationResult("The file has no rows.", ["Rows"]);
			else if (Rows.Count > MaxRows) yield return new ValidationResult($"At most {MaxRows} rows can be imported at once.", ["Rows"]);
			else if (Rows.Any(r => r == null)) yield return new ValidationResult("A row cannot be empty.", ["Rows"]);
		}
	}

	public class ContactImportSkipDto
	{
		public int Line { get; set; }
		public required string Reason { get; set; }
	}

	public class ContactImportResultDto
	{
		public int Added { get; set; }
		public required List<ContactImportSkipDto> Skipped { get; set; }
	}

	public class FindContactDuplicateDto
	{
		[MaxLength(320)] public string? Email { get; set; }
		[MaxLength(60)] public string? Phone { get; set; }
	}

	/// <summary>The person the caller can see who has this email or phone; every field is empty when there is none.</summary>
	public class ContactDuplicateDto
	{
		public int? PersonId { get; set; }
		public string? Name { get; set; }
		public int? CompanyId { get; set; }
		public bool IsEmployee { get; set; }
		/// <summary>"email" or "phone".</summary>
		public string? Match { get; set; }
	}

	/// <summary>A new contact and the first activity with them, saved together or not at all.</summary>
	public class SaveContactWithActivityDto
	{
		[Required] public required SaveContactPersonDto Person { get; set; }
		/// <summary>The contact and its company are filled in by the server.</summary>
		[Required] public required SaveActivityDto Activity { get; set; }
	}
}
