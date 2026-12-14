using System.ComponentModel.DataAnnotations;
using db_model.MapIcons;
using exs.commons.Json;

namespace api_server.MapIcons
{
	/// <summary>
	/// Body of POST /api/map-icons (multipart/form-data): a new icon from four SVG files, one per colour. All four are required; each is
	/// cleaned by the sanitizer before it is stored.
	/// </summary>
	public class MapIconCreateRequest
	{
		[Required, MaxLength(MapIconLimits.NameMaxLength)]
		public string Name { get; set; } = default!;

		/// <summary>An id from the catalog's Categories.</summary>
		public short CategoryId { get; set; }

		[MaxLength(MapIconLimits.TagsMaxLength)]
		public string? Tags { get; set; }

		public required IFormFile FileBlue { get; set; }
		public required IFormFile FileOrange { get; set; }
		public required IFormFile FileRed { get; set; }
		public required IFormFile FileBlack { get; set; }
	}

	/// <summary>Body of PUT /api/map-icons/{iconId}/files/{colorKey} (multipart/form-data): the new SVG of one colour.</summary>
	public class MapIconFileUploadRequest
	{
		public required IFormFile File { get; set; }
	}

	/// <summary>Body of POST /api/map-icons/import (multipart/form-data): an icon pack zip in the layout of <c>Map Icons.zip</c>.</summary>
	public class MapIconImportRequest
	{
		public required IFormFile File { get; set; }

		/// <summary>True: check the pack and say what would happen, change nothing.</summary>
		public bool DryRun { get; set; }
	}

	/// <summary>Partial-update body for PATCH /api/map-icons/{iconId}: only the fields present are applied.</summary>
	public class MapIconPatchDto : IValidatableObject
	{
		public Optional<string> Name { get; set; }
		public Optional<short> CategoryId { get; set; }
		/// <summary>Space-separated search tags; null or empty clears them.</summary>
		public Optional<string?> Tags { get; set; }
		/// <summary>1 = Active, 2 = Hidden.</summary>
		public Optional<short> StatusId { get; set; }

		// Optional<T> bypasses the implicit model validation, so the rules are opted back in here.
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (!Name.IsSet && !CategoryId.IsSet && !Tags.IsSet && !StatusId.IsSet)
			{
				yield return new ValidationResult("Nothing to change.", [nameof(Name), nameof(CategoryId), nameof(Tags), nameof(StatusId)]);
			}
			if (Name is { IsSet: true, Value: var name })
			{
				if (string.IsNullOrWhiteSpace(name)) yield return new ValidationResult("Name cannot be empty.", [nameof(Name)]);
				else if (name.Trim().Length > MapIconLimits.NameMaxLength) yield return new ValidationResult($"Name cannot be longer than {MapIconLimits.NameMaxLength} characters.", [nameof(Name)]);
			}
			if (Tags is { IsSet: true, Value.Length: > MapIconLimits.TagsMaxLength })
			{
				yield return new ValidationResult($"Tags cannot be longer than {MapIconLimits.TagsMaxLength} characters.", [nameof(Tags)]);
			}
		}
	}
}
