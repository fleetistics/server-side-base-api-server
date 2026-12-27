using System.Globalization;
using System.Text;
using System.Text.Json;
using exs.modelCommons.UserManagement;

namespace api_server.AccountAccess
{
	/// <summary>A readable device name from what the client sent about itself. The client typed it: anything may be in there.</summary>
	public static class DeviceNames
	{
		private const int Max = 100;
		private const string Unknown = "Unknown device";

		public static string Of(short sessionSourceId, string? platformDetails)
		{
			if (string.IsNullOrWhiteSpace(platformDetails)) return Unknown;
			try
			{
				using var doc = JsonDocument.Parse(platformDetails);
				var root = doc.RootElement;
				if (root.ValueKind != JsonValueKind.Object) return Unknown;
				var text = sessionSourceId == UserSessionSource.Login_Portal ? Browser(root) : Phone(root);
				if (text.Length == 0) return Unknown;
				var kind = sessionSourceId == UserSessionSource.Login_Portal ? "Portal" : sessionSourceId == UserSessionSource.Login_App ? "App" : "Device";
				return Cut($"{kind}, {text}", Max);
			}
			// GetString throws InvalidOperationException for half of a character pair.
			catch (Exception ex) when (ex is JsonException or InvalidOperationException)
			{
				return Unknown;
			}
		}

		/// <summary>Cut to a length without splitting a character of two code units.</summary>
		public static string Cut(string value, int max) =>
			value.Length <= max ? value : value[..(char.IsHighSurrogate(value[max - 1]) ? max - 1 : max)];

		private static string Browser(JsonElement root)
		{
			// A user agent that was not JSON is kept under "Raw".
			var agent = Text(root, "ua") is { Length: > 0 } ua ? ua : Text(root, "Raw");
			var browser = Brand(root) is { Length: > 0 } brand ? brand
				: Has(agent, "Edg/") ? "Edge" : Has(agent, "OPR/") ? "Opera" : Has(agent, "Firefox/") ? "Firefox"
				: Has(agent, "Chrome/") || Has(agent, "CriOS/") ? "Chrome" : Has(agent, "Safari/") ? "Safari" : "";
			var system = Text(root, "os");
			var os = Has(agent, "Android") ? "Android" : Has(agent, "iPhone") || Has(agent, "iPad") ? "iOS"
				: system.StartsWith("Win", StringComparison.OrdinalIgnoreCase) || Has(agent, "Windows") ? "Windows"
				: system.StartsWith("Mac", StringComparison.OrdinalIgnoreCase) || Has(agent, "Mac OS") ? "macOS"
				: system.StartsWith("Linux", StringComparison.OrdinalIgnoreCase) || Has(agent, "Linux") ? "Linux" : system;
			return browser.Length > 0 && os.Length > 0 ? $"{browser} on {os}" : browser + os;
		}

		// "Google Chrome/128"; the made-up "Not A Brand" entry is skipped, and plain Chromium only counts when nothing else is named.
		private static string Brand(JsonElement root)
		{
			if (!root.TryGetProperty("brands", out var brands) || brands.ValueKind != JsonValueKind.Array) return "";
			var names = brands.EnumerateArray().Where(b => b.ValueKind == JsonValueKind.String)
				.Select(b => Clean(b.GetString()!.Split('/')[0])).Where(n => n.Length > 0 && !(Has(n, "Not") && Has(n, "Brand"))).ToList();
			var name = names.FirstOrDefault(n => n != "Chromium") ?? names.FirstOrDefault() ?? "";
			return name switch { "Google Chrome" => "Chrome", "Microsoft Edge" => "Edge", _ => name };
		}

		private static string Phone(JsonElement root)
		{
			var brand = Text(root, "brand");
			var model = Text(root, "model");
			if (brand.Length > 0) brand = char.ToUpper(brand[0], CultureInfo.InvariantCulture) + brand[1..];
			var device = model.StartsWith(brand, StringComparison.OrdinalIgnoreCase) ? model : $"{brand} {model}".Trim();
			var os = Text(root, "os") switch { "android" => "Android", "ios" => "iOS", var other => other };
			var system = $"{os} {Text(root, "osVersion")}".Trim();
			return string.Join(", ", new[] { device, system }.Where(p => p.Length > 0));
		}

		private static bool Has(string value, string part) => value.Contains(part, StringComparison.Ordinal);

		private static string Text(JsonElement root, string name) =>
			root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? Clean(value.GetString()!) : "";

		// No control or invisible formatting characters (they could reorder the text around it).
		private static string Clean(string value)
		{
			var kept = new StringBuilder(value.Length);
			foreach (var c in value)
			{
				if (!char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format) kept.Append(c);
			}
			return kept.ToString().Trim();
		}
	}
}
