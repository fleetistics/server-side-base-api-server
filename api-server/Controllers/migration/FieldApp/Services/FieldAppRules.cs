namespace api_server.FieldApp
{
	public sealed record FieldAppTile(string Id, string Label, string Group);
	public sealed record FieldAppMoreItem(string Id, string Label);
	public sealed record FieldAppLimit(string Id, string Label, int Default, int Min, int Max, string Unit, string About);

	/// <summary>What the field app can be set to, and the one function that says what applies. The portal preview and the app's endpoint both use it.</summary>
	public static class FieldAppRules
	{
		public const string Home = "home";
		public const string Settings = "settings";

		public static readonly IReadOnlyList<FieldAppTile> Tiles =
		[
			new("accident", "Accident", "Safety"),
			new("check-in", "Check In", "Work"),
			new("contacts", "Contacts", "Work"),
			new("dashcams", "Dashcams", "Fleet"),
			new("expenses", "Expenses", "Work"),
			new(Home, "Home", "Work"),
			new("inspection", "Inspection", "Fleet"),
			new("inventory", "Inventory", "Work"),
			new("jobs", "Jobs", "Work"),
			new("manual-trip", "Manual Trip", "Fleet"),
			new("media-viewer", "Media Viewer", "Work"),
			new("mobile-services", "Mobile Services", "Work"),
			new("rideshare", "Rideshare", "Fleet"),
			new("roadside", "Roadside Mode", "Safety"),
			new("route-history", "Route History", "Fleet"),
			new("safety-score", "Safety Score", "Safety"),
			new("sos", "SOS", "Safety"),
			new("tasks", "Tasks", "Work"),
			new("time-clock", "Time Clock", "Work"),
			new("vehicle-health", "Vehicle Health", "Fleet"),
		];

		public static readonly IReadOnlyList<FieldAppMoreItem> More =
		[
			new("activity", "Activity"), new("account", "Account"), new(Settings, "Settings"), new("help", "Help & support"),
		];

		public static readonly IReadOnlyList<FieldAppLimit> Limits =
		[
			new("favorites", "Home favorites", 3, 1, 6, "tiles", "How many tiles a driver can star onto Home."),
			new("gpsIntervalSec", "GPS ping interval", 5, 5, 300, "seconds", "How often the app sends its position to the portal map."),
			new("rideshareActive", "Active rideshare reservations", 2, 1, 10, "per driver", "Reserved + checked-out bookings a driver may hold at once."),
		];

		/// <summary>The settings in their full form: every tile, More item and limit has its value. This is what is stored and compared.</summary>
		public sealed record Values(Dictionary<string, bool> Modules, List<string> Required, Dictionary<string, bool> More, Dictionary<string, int> Limits);

		/// <summary>Everything on, SOS required, default limits.</summary>
		public static Values Defaults() => Normalize(null, ["sos"], null, null);

		/// <summary>A missing entry means on, unknown ids are ignored, a limit is brought into its range and a missing one gets its default.</summary>
		public static Values Normalize(IReadOnlyDictionary<string, bool>? modules, IReadOnlyCollection<string>? required, IReadOnlyDictionary<string, bool>? more,
			IReadOnlyDictionary<string, decimal?>? limits)
		{
			var must = Tiles.Where(t => required != null && required.Contains(t.Id)).Select(t => t.Id).ToList();
			return new Values(
				Tiles.ToDictionary(t => t.Id, t => t.Id == Home || must.Contains(t.Id) || modules == null || !modules.TryGetValue(t.Id, out var on) || on),
				must,
				More.ToDictionary(m => m.Id, m => m.Id == Settings || more == null || !more.TryGetValue(m.Id, out var on) || on),
				Limits.ToDictionary(l => l.Id, l => limits != null && limits.TryGetValue(l.Id, out var v) && v is { } given
					// Halves round up, as in the design's Math.round.
					? (int)Math.Clamp(Math.Floor(given + 0.5m), l.Min, l.Max)
					: l.Default));
		}

		/// <summary>What one person's app shows: the company's setting, then the person's override. A required tile and Home are always on.</summary>
		public static Dictionary<string, bool> TilesFor(Values values, IReadOnlyDictionary<string, bool>? overrides) =>
			Tiles.ToDictionary(t => t.Id, t =>
			{
				if (t.Id == Home || values.Required.Contains(t.Id)) return true;
				return overrides != null && overrides.TryGetValue(t.Id, out var shown) ? shown : values.Modules[t.Id];
			});
	}
}
