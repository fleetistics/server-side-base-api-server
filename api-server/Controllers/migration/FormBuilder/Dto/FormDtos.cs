using System.ComponentModel.DataAnnotations;

namespace api_server.FormBuilder
{
	public class FormOptionDto
	{
		/// <summary>Made by the browser and kept from version to version.</summary>
		public Guid Key { get; set; }
		public string? Label { get; set; }
	}

	public class FormFieldDto
	{
		/// <summary>Made by the browser and kept from version to version.</summary>
		public Guid Key { get; set; }
		/// <summary>1-18, in the order of the palette.</summary>
		public short TypeId { get; set; }
		/// <summary>The text of a heading; empty for a divider.</summary>
		public string? Label { get; set; }
		public string? Placeholder { get; set; }
		public string? HelpText { get; set; }
		public bool IsRequired { get; set; }
		public bool IsHalfWidth { get; set; }
		/// <summary>Only for dropdown, checkbox and radio; empty otherwise.</summary>
		public List<FormOptionDto>? Options { get; set; }
	}

	/// <summary>The whole content of a form. The order of the fields and options is their order on the form.</summary>
	public class FormContentDto
	{
		public string? Name { get; set; }
		public string? Description { get; set; }
		public short CategoryId { get; set; }
		public int? LogoId { get; set; }
		/// <summary>1 left, 2 center, 3 right.</summary>
		public short LogoPosition { get; set; }
		/// <summary>1 small, 2 medium, 3 large.</summary>
		public short LogoSize { get; set; }
		public List<FormFieldDto>? Fields { get; set; }
	}

	public class FormCreateDto : FormContentDto, IValidatableObject
	{
		/// <summary>True publishes the content; false saves a draft.</summary>
		public bool Publish { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => FormRules.Validate(this, Publish);
	}

	public class FormUpdateDto : FormContentDto, IValidatableObject
	{
		public bool Publish { get; set; }
		/// <summary>The Version of the form as loaded.</summary>
		public string? Version { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
			FormRules.Validate(this, Publish).Concat(FormRules.RequireVersion(Version));
	}

	public class FormVersionDto : IValidatableObject
	{
		public string? Version { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => FormRules.RequireVersion(Version);
	}

	public class FormStatusDto : IValidatableObject
	{
		/// <summary>1 draft, 2 active, 3 inactive.</summary>
		public short StatusId { get; set; }
		public string? Version { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (StatusId < 1 || StatusId > db_model.FormBuilder.FormStatus.Max) yield return new ValidationResult("Choose a status.", [nameof(StatusId)]);
			foreach (var result in FormRules.RequireVersion(Version)) yield return result;
		}
	}

	public class FormDto : FormContentDto
	{
		public int Id { get; set; }
		public short StatusId { get; set; }
		/// <summary>Null while never published.</summary>
		public int? PublishedNumber { get; set; }
		public DateTime? PublishedDate { get; set; }
		public bool HasUnpublishedChanges { get; set; }
		public DateTime UpdatedDate { get; set; }
		public required string Version { get; set; }
	}

	public class FormRowDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
		public string? Description { get; set; }
		public short CategoryId { get; set; }
		public int FieldCount { get; set; }
		public short StatusId { get; set; }
		public bool WasPublished { get; set; }
		public bool HasUnpublishedChanges { get; set; }
		public DateTime UpdatedDate { get; set; }
		public required string Version { get; set; }
	}

	/// <summary>Over all forms of the company, whatever the filters.</summary>
	public class FormCountsDto
	{
		public int All { get; set; }
		public int Draft { get; set; }
		public int Active { get; set; }
		public int Inactive { get; set; }
	}

	public class FormPageDto
	{
		public required List<FormRowDto> Items { get; set; }
		public int TotalMatching { get; set; }
		public required FormCountsDto Counts { get; set; }
	}

	public class FormLogoDto
	{
		public int Id { get; set; }
		public required string ContentType { get; set; }
		public int Width { get; set; }
		public int Height { get; set; }
		public long SizeBytes { get; set; }
	}
}
