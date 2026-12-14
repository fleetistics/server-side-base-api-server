namespace api_server.AiCore
{
	/// <summary>What a <see cref="MaskEntity"/> is; decides its placeholder (<c>[VEHICLE_1]</c>) and which matching rules apply.</summary>
	public enum MaskKind
	{
		/// <summary>A GPS device / vehicle. Typos and left-out middle words are matched too (<see cref="EntityMaskerOptions.Fuzzy"/>).</summary>
		Vehicle,
		/// <summary>A colleague: a user of the asking company.</summary>
		Person,
		/// <summary>A CRM contact person of the asking company.</summary>
		Contact,
		/// <summary>A CRM contact company (a customer, supplier ...).</summary>
		Company,
		/// <summary>A user group. Masked in free text only with a cue word next to it (<see cref="EntityMaskerOptions.GroupPlaceCue"/>).</summary>
		Group,
		/// <summary>A named place (geofence, site). Same cue rule as <see cref="Group"/>.</summary>
		Place,
	}

	/// <summary>
	/// One thing the masker knows by name. Build the list from what the ASKING USER may see, never from the whole database: a name the user cannot see
	/// must not be in the index, or masking becomes an oracle for other companies' names.
	/// </summary>
	public sealed class MaskEntity
	{
		/// <summary>Stable id, unique within its kind ("12" for vehicle 12). The same key always gets the same placeholder in one masker.</summary>
		public string Key { get; init; } = "";
		public MaskKind Kind { get; init; }
		/// <summary>The display name; what <see cref="EntityMasker.Restore"/> puts back.</summary>
		public string Name { get; init; } = "";
		/// <summary>Other exact strings that identify it: plate, serial number, VIN.</summary>
		public IReadOnlyList<string> Ids { get; init; } = [];
		/// <summary>For a person or contact: first and last name as people write them alone (3+ letters; capitalised in the text to count).</summary>
		public IReadOnlyList<string> Partials { get; init; } = [];

		internal string KindKey => Kind + ":" + Key;
	}

	/// <summary>
	/// The matching rules (mf5 masking prototype; "v2" there, the recommended set, is <see cref="Recommended"/>).
	/// Fuzzy: vehicle names written with one typo (every digit equal) or with middle words left out.
	/// GroupPlaceCue: a group or place is masked only with a cue word next to it ("in the Houston group"); a bare "after hours" stays readable.
	/// PartialNames: a capitalised first or last name alone may be masked.
	/// </summary>
	public sealed record EntityMaskerOptions(bool Fuzzy = true, bool GroupPlaceCue = true, bool PartialNames = true)
	{
		public static EntityMaskerOptions Recommended { get; } = new();
	}

	/// <summary>One masked span of a text.</summary>
	public sealed record MaskHit(int Start, int End, string Label, string Placeholder, IReadOnlyList<string> Keys, bool Ambiguous, bool Partial, bool Fuzzy);

	public sealed record MaskResult(string Text, IReadOnlyList<MaskHit> Hits);
}
