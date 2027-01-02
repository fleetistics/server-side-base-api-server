using System.Text.RegularExpressions;
using api_server.BillingManagement;
using db_model.CompanySettings;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanySettings
{
	/// <summary>A company's wording of one email. <see cref="Subject"/> and <see cref="Opening"/> are null while the standard text is used.</summary>
	public sealed record EmailWording(string? Subject, string? Opening, string? ReplyTo);

	/// <summary>
	/// The emails a company may word itself: a subject and an opening text with fields. The facts (who it is from, totals, dates, the link) always follow
	/// and are written by the sender, never by the template.
	/// </summary>
	public static partial class EmailTemplates
	{
		private sealed record Standard(string Name, string Subject, string Text, string ExampleFacts);

		private const string QuoteFacts = "From: Example Company\nOne-time total: $1,250.00\nMonthly: $49.00\nValid until: Jan 31, 2030\n\nSign in to read and sign it: (link)";
		private const string SignFacts = "From: Alex Example, Example Company\nDocument: \"Service agreement\" (ES-1001)\n\nBe signed in to Example Customer to open it:\n(link)";

		private static readonly IReadOnlyDictionary<short, Standard> Standards = new Dictionary<short, Standard>
		{
			[EmailTemplateKind.NewQuote] = new("New quote", "Quote {{number}} from {{company}}", "{{company}} sent you quote {{number}}.", QuoteFacts),
			[EmailTemplateKind.RevisedQuote] = new("Revised quote", "Quote {{number}} from {{company}} was revised", "{{company}} revised quote {{number}}.", QuoteFacts),
			[EmailTemplateKind.QuoteReminder] = new("Quote reminder", "Reminder: quote {{number}} from {{company}}", "{{company}} reminds you of quote {{number}}.", QuoteFacts),
			[EmailTemplateKind.DocumentToSign] = new("Document to sign", "{{number}} to sign from {{company}}", "{{company}} sent you a document to sign.", SignFacts),
			[EmailTemplateKind.SignReminder] = new("Reminder to sign", "Reminder to sign {{number}}", "{{company}} asked you to sign a document.", SignFacts),
		};

		private static readonly string[] Fields = ["contact_name", "company", "number"];

		[GeneratedRegex(@"\{\{([^{}]*)\}\}")]
		private static partial Regex Field();

		public static List<EmailTemplateDto> All(IReadOnlyCollection<CompanyEmailTemplate> own) => Standards.Select(s =>
		{
			var row = own.FirstOrDefault(t => t.KindId == s.Key);
			return new EmailTemplateDto
			{
				KindId = s.Key, Name = s.Value.Name, IsCustom = row != null, Subject = row?.Subject ?? s.Value.Subject, Text = row?.Text ?? s.Value.Text, ExampleFacts = s.Value.ExampleFacts,
			};
		}).ToList();

		/// <summary>The trimmed values to store, or the reason per field.</summary>
		public static (string Subject, string Text, Dictionary<string, string[]> Errors) Check(EmailTemplateSaveDto request)
		{
			var errors = new Dictionary<string, string[]>();
			var subject = (request.Subject ?? "").Trim();
			var text = (request.Text ?? "").Replace("\r\n", "\n").Trim();
			void One(string name, string value, int max, bool lines)
			{
				var unknown = Field().Matches(value).Select(m => m.Groups[1].Value).FirstOrDefault(f => !Fields.Contains(f, StringComparer.Ordinal));
				var reason = value.Length == 0 ? "This is needed."
					: value.Length > max ? $"At most {max} characters."
					: value.Any(c => char.IsControl(c) && !(lines && c == '\n')) ? "It holds characters that cannot be sent."
					: unknown != null ? $"{{{{{unknown}}}}} is not a field. Use {{{{contact_name}}}}, {{{{company}}}} or {{{{number}}}}."
					: CardNumberRule.Holds(value) ? CardNumberRule.Message : null;
				if (reason != null) errors[name] = [reason];
			}
			One(nameof(request.Subject), subject, EmailTemplateLimits.Subject, false);
			One(nameof(request.Text), text, EmailTemplateLimits.Text, true);
			return (subject, text, errors);
		}

		/// <summary>The company's wording of one email with the fields filled in, and the support email replies go to.</summary>
		public static async Task<EmailWording> ForAsync(IRepository repository, int companyId, short kindId, string? contactName, string? company, string number, CancellationToken cancellationToken)
		{
			var row = await repository.GetQueryable<CompanyEmailTemplate>(t => t.CompanyId == companyId && t.KindId == kindId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			var support = await repository.GetQueryable<UserSettings>(s => s.UserId == null && s.CompanyId == companyId && s.Name == CompanySettingNames.SupportEmail
					&& s.ClientApplicationId == null && s.ClientDevicePlatformId == null && s.Value != null)
				.AsNoTracking().OrderBy(s => s.Id).Select(s => s.Value).FirstOrDefaultAsync(cancellationToken);
			var replyTo = CompanyProfileService.SupportEmailOf(support);
			if (row == null) return new(null, null, replyTo);

			static string Plain(string? value) => new((value ?? "").Where(c => !char.IsControl(c)).ToArray());
			string Filled(string template) => Field().Replace(template, m => m.Groups[1].Value switch
			{
				"contact_name" => Plain(contactName),
				"company" => Plain(company),
				"number" => Plain(number),
				_ => m.Value,
			});
			// A part made only of fields without a value would be blank, and the email could not be made: the standard one is used for it.
			static string? UnlessBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value;
			return new(UnlessBlank(Plain(Filled(row.Subject))), UnlessBlank(Filled(row.Text)), replyTo);
		}
	}
}
