using db_model.Companies;

namespace db_model.FormBuilder
{
	/// <summary>A form a company designed (Form Builder). Its content is in its versions. Never removed: deleting only sets the date.</summary>
	public class CompanyForm
	{
		public int Id { get; set; }
		/// <summary>The owning company. Every query filters by it.</summary>
		public int CompanyId { get; set; }
		/// <summary><see cref="FormStatus"/>.</summary>
		public short StatusId { get; set; }
		/// <summary>The number of the current version: the draft if there is one, otherwise the last published one.</summary>
		public int LatestNumber { get; set; }
		/// <summary>The number of the last published version; null while never published.</summary>
		public int? PublishedNumber { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public int UpdatedByUserId { get; set; }
		public DateTime UpdatedDate { get; set; }
		public int? DeletedByUserId { get; set; }
		public DateTime? DeletedDate { get; set; }
		public DateTime LatestUpdate { get; set; }

		public Company Company { get; set; } = default!;
	}

	/// <summary>
	/// The content of a form. A version without a published date is the draft, at most one per form. A published version, its fields and its options are never
	/// written again: the next edit makes the next version.
	/// </summary>
	public class CompanyFormVersion
	{
		public int Id { get; set; }
		public int FormId { get; set; }
		/// <summary>Per form, from 1.</summary>
		public int Number { get; set; }
		public string Name { get; set; } = default!;
		public string? Description { get; set; }
		/// <summary><see cref="FormCategory"/>.</summary>
		public short CategoryId { get; set; }
		public int? LogoId { get; set; }
		/// <summary><see cref="FormLogoPosition"/>.</summary>
		public short LogoPosition { get; set; }
		/// <summary><see cref="FormLogoSize"/>.</summary>
		public short LogoSize { get; set; }
		public int? PublishedByUserId { get; set; }
		public DateTime? PublishedDate { get; set; }
	}

	public class CompanyFormField
	{
		public int Id { get; set; }
		public int VersionId { get; set; }
		/// <summary>The same from version to version, so that an answer can be compared across versions.</summary>
		public Guid FieldKey { get; set; }
		public int Order { get; set; }
		/// <summary><see cref="FormFieldType"/>.</summary>
		public short TypeId { get; set; }
		/// <summary>The text of a heading; empty for a divider.</summary>
		public string Label { get; set; } = default!;
		public string? Placeholder { get; set; }
		public string? HelpText { get; set; }
		public bool IsRequired { get; set; }
		public bool IsHalfWidth { get; set; }
	}

	public class CompanyFormFieldOption
	{
		public int Id { get; set; }
		public int FieldId { get; set; }
		/// <summary>The same from version to version.</summary>
		public Guid OptionKey { get; set; }
		public int Order { get; set; }
		public string Label { get; set; } = default!;
	}

	/// <summary>A logo file. Never changed or removed: published versions point to it.</summary>
	public class CompanyFormLogo
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>The name in the private file folder, made by the server.</summary>
		public string FileName { get; set; } = default!;
		public string ContentType { get; set; } = default!;
		public int Width { get; set; }
		public int Height { get; set; }
		public long SizeBytes { get; set; }
		public int UploadedByUserId { get; set; }
		public DateTime CreationDate { get; set; }

		public Company Company { get; set; } = default!;
	}
}
