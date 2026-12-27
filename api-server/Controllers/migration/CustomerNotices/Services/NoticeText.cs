using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace api_server.CustomerNotices
{
	/// <summary>
	/// The one reading of a notice text on the server; the portal has the same rules. Allowed: line breaks, **bold** and [text](target), nothing nested.
	/// Everything else is plain text.
	/// </summary>
	public static partial class NoticeText
	{
		public const string SupportPhone = "877-467-0326";

		[GeneratedRegex(@"\*\*([^*\n]+)\*\*|\[([^\[\]\n]+)\]\(([^)\n]*)\)")]
		private static partial Regex Markup();

		[GeneratedRegex(@"\{\{(company|contact|support_phone)\}\}")]
		private static partial Regex Field();

		/// <summary>Null, or why this text cannot be sent. Titles have no links.</summary>
		public static string? Problem(string text, bool links)
		{
			if (links)
			{
				foreach (Match m in Markup().Matches(text))
				{
					if (m.Groups[3].Success && !IsTarget(m.Groups[3].Value))
					{
						return $"The link target \"{m.Groups[3].Value}\" is not allowed. Use an https address or a page of the portal that starts with /.";
					}
				}
			}
			for (var at = text.IndexOf("{{", StringComparison.Ordinal); at >= 0; at = text.IndexOf("{{", at + 2, StringComparison.Ordinal))
			{
				var field = Field().Match(text, at);
				if (field.Success && field.Index == at) continue;
				var end = text.IndexOf("}}", at, StringComparison.Ordinal);
				var name = text[at..(end < 0 ? Math.Min(text.Length, at + 30) : Math.Min(end + 2, at + 60))];
				return $"Unknown merge field {name}. Use {{{{company}}}}, {{{{contact}}}} or {{{{support_phone}}}}.";
			}
			return null;
		}

		/// <summary>An https address with a host and without user name or password, or a portal path that starts with a single /.</summary>
		public static bool IsTarget(string target)
		{
			if (target.Length == 0 || target.Contains('\\') || target.Contains("{{") || target.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return false;
			if (target[0] == '/') return !target.StartsWith("//", StringComparison.Ordinal);
			return target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(target, UriKind.Absolute, out var uri)
				&& uri.Host.Length > 0 && uri.UserInfo.Length == 0;
		}

		public static bool HasPortalLink(string body) => Markup().Matches(body).Any(m => m.Groups[3].Success && m.Groups[3].Value.StartsWith('/'));

		/// <summary>In one pass, so a value is never read again as a field. A value cannot add a line, a link or bold.</summary>
		public static string Fill(string text, string company, string contact) =>
			Field().Replace(text, m => m.Groups[1].Value switch { "company" => Value(company), "contact" => Value(contact), _ => SupportPhone });

		private static string Value(string value) => new(value.Where(c => !char.IsControl(c) && c is not ('*' or '[' or ']' or '\u2028' or '\u2029')).ToArray());

		/// <summary>One line: for titles and email subjects.</summary>
		public static string Line(string text) => new(text.Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c).ToArray());

		/// <summary>The text part and the HTML part of the email of a filled text. In the HTML every piece of text and every target is encoded.</summary>
		public static (string Text, string Html) Email(string title, string body, string? portalUrl)
		{
			var plain = new StringBuilder(title).Append("\n\n");
			var html = new StringBuilder("<div style=\"font-family:Arial,sans-serif;font-size:14px;line-height:1.5\"><h2 style=\"font-size:18px\">")
				.Append(WebUtility.HtmlEncode(title)).Append("</h2><p>");
			var at = 0;
			foreach (Match m in Markup().Matches(body))
			{
				Append(body[at..m.Index]);
				at = m.Index + m.Length;
				if (m.Groups[1].Success)
				{
					plain.Append(m.Groups[1].Value);
					html.Append("<strong>").Append(WebUtility.HtmlEncode(m.Groups[1].Value)).Append("</strong>");
					continue;
				}
				var target = m.Groups[3].Value;
				// Checked when it was sent; anything else stays plain text.
				if (!IsTarget(target) || (target[0] == '/' && portalUrl == null))
				{
					Append(m.Value);
					continue;
				}
				var url = target[0] == '/' ? portalUrl + target : target;
				plain.Append(m.Groups[2].Value).Append(" (").Append(url).Append(')');
				html.Append("<a href=\"").Append(WebUtility.HtmlEncode(url)).Append("\">").Append(WebUtility.HtmlEncode(m.Groups[2].Value)).Append("</a>");
			}
			Append(body[at..]);
			html.Append("</p></div>");
			return (plain.Append('\n').ToString(), html.ToString());

			void Append(string part)
			{
				plain.Append(part);
				html.Append(WebUtility.HtmlEncode(part).Replace("\n", "<br>"));
			}
		}
	}
}
