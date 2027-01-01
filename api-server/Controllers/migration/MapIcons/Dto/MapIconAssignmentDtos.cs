using System.ComponentModel.DataAnnotations;

namespace api_server.MapIcons
{
	/// <summary>One assignment: for a slot (category, kind, state; kind and state may be empty = any) the icon and colour to draw.</summary>
	public class MapIconAssignmentDto
	{
		public int Id { get; set; }
		/// <summary><c>platform</c> or <c>company</c>.</summary>
		public string Scope { get; set; } = default!;
		public short CategoryId { get; set; }
		public string CategoryKey { get; set; } = default!;
		/// <summary>Null = any kind of the category.</summary>
		public short? KindId { get; set; }
		public string? KindKey { get; set; }
		/// <summary>Null = any state.</summary>
		public short? StateId { get; set; }
		public string? StateKey { get; set; }
		public int IconId { get; set; }
		/// <summary>The pack code of the icon.</summary>
		public string IconCode { get; set; } = default!;
		public string IconName { get; set; } = default!;
		public short ColorId { get; set; }
		public string ColorKey { get; set; } = default!;
		/// <summary>Absolute URL of the cleaned SVG in this colour (media rule), so a screen can show the choice.</summary>
		public string? FileUrl { get; set; }
		public int? UpdatedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>
	/// Body of PUT /api/map-icons/assignments: sets the icon and colour of a slot, creating the row or changing the one the slot has.
	/// The company of a company-scope row is always the caller's own, never taken from the body.
	/// </summary>
	public class MapIconAssignmentSetRequest
	{
		/// <summary><c>platform</c> (portal owner) or <c>company</c> (a member of the caller's company).</summary>
		[Required, MaxLength(20)]
		public string Scope { get; set; } = default!;

		/// <summary>A category key from the catalog, for example <c>assets</c>.</summary>
		[Required, MaxLength(50)]
		public string Category { get; set; } = default!;

		/// <summary>A kind key of that category, or empty for every kind.</summary>
		[MaxLength(50)]
		public string? Kind { get; set; }

		/// <summary>A state key of that category, or empty for every state.</summary>
		[MaxLength(50)]
		public string? State { get; set; }

		/// <summary>An Active icon of the library (a Hidden icon is refused for new choices).</summary>
		public int IconId { get; set; }

		/// <summary>A colour key: blue, orange, red or black.</summary>
		[Required, MaxLength(20)]
		public string ColorKey { get; set; } = default!;
	}

	/// <summary>What the map draws for a slot, and where that choice came from.</summary>
	public class MapIconResolveResponseData
	{
		/// <summary>False when no row matches: the map then draws its built-in dot.</summary>
		public bool Found { get; set; }
		/// <summary>1 to 8: which step of the chain found it (1 to 4 the company's own rows, 5 to 8 the platform's).</summary>
		public int? Step { get; set; }
		public MapIconAssignmentDto? Assignment { get; set; }
	}

	/// <summary>The answer of "reset all": how many changed icons went back to the default.</summary>
	public class MapIconResetResponseData
	{
		public int Reset { get; set; }
	}
}
