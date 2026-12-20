using System.Globalization;
using System.Text.Json;
using api_server.Auth;

namespace api_server.AuditLogs
{
	/// <summary>Pure rules of the audit log: the session's IP from its JSON, the day boundaries in the company time zone, CSV text. No database.</summary>
	public static class AuditLogRules
	{
		public const int DefaultPageSize = 15;
		public const int MaxPageSize = 100;
		public const int ExportMaxRows = 10_000;
		public const int SearchMax = 100;
		public const string CsvFileName = "audit-log.csv";
		public const string CsvHeader = "Date (UTC),Login (UTC),Logout (UTC),User ID,User,Category,Action,Summary,IP address";

		/// <summary>
		/// The client IP in a session's platform-details JSON. Empty, missing, not a string or malformed JSON gives null: a bad session never fails a page.
		/// </summary>
		public static string? ClientIpOf(string? platformDetails)
		{
			if (string.IsNullOrWhiteSpace(platformDetails)) return null;
			try
			{
				using var doc = JsonDocument.Parse(platformDetails);
				if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
				if (!doc.RootElement.TryGetProperty(PlatformDetailsJson.ClientIpProperty, out var ip) || ip.ValueKind != JsonValueKind.String) return null;
				var text = ip.GetString();
				return string.IsNullOrWhiteSpace(text) ? null : text;
			}
			catch (JsonException)
			{
				return null;
			}
		}

		/// <summary>The time zone by id; UTC for an empty or unknown id (the same fallback as <c>CompanyToday</c>).</summary>
		public static TimeZoneInfo ZoneOf(string? timeZoneId)
		{
			if (!string.IsNullOrEmpty(timeZoneId))
			{
				try { return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
				catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { }
			}
			return TimeZoneInfo.Utc;
		}

		/// <summary>The instant (UTC) the calendar day starts in the zone. Each day converts on its own, so a daylight-saving change moves only its own day; a midnight that does not exist starts at 01:00.</summary>
		public static DateTime StartOfDayUtc(DateOnly day, TimeZoneInfo zone)
		{
			var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
			if (zone.IsInvalidTime(local)) local = local.AddHours(1);
			return TimeZoneInfo.ConvertTimeToUtc(local, zone);
		}

		/// <summary>The words of the search typed by the person: trimmed and shortened; null when empty.</summary>
		public static string? SearchTerm(string? search)
		{
			var t = search?.Trim();
			if (string.IsNullOrEmpty(t)) return null;
			return t.Length > SearchMax ? t[..SearchMax] : t;
		}

		/// <summary>A CSV field: a leading = + - or @ gets a ' in front (spreadsheet formulas), then a field with a comma, quote or line break is quoted.</summary>
		public static string CsvField(string? value)
		{
			var s = value ?? "";
			if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@')) s = "'" + s;
			return s.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
		}

		public static string CsvInstant(DateTime? utc) => utc?.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) ?? "";

		public static string CsvRow(AuditLogRowDto r) => string.Join(',',
			CsvInstant(r.Date), CsvInstant(r.SessionLoginDate), r.IsSessionActive ? "Active" : CsvInstant(r.SessionLogoutDate), r.IsSystem ? "SYS" : r.UserId.ToString(CultureInfo.InvariantCulture),
			CsvField(r.UserName), CsvField(r.CategoryName), CsvField(r.ActionTypeName), CsvField(r.Summary), CsvField(r.ClientIp));
	}
}
