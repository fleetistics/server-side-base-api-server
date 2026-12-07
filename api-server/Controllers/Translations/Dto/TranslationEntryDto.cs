using System.Diagnostics.CodeAnalysis;
namespace api_server.Controllers.Translations.Dto
{
	public class TranslationEntryDto
	{
		public TranslationEntryDto() { }

		[SetsRequiredMembers]
		public TranslationEntryDto(string text, string? translation)
		{
			Text = text;
			Translation = translation;
		}

		public required string Text { get; set; }

		// Null means "no translation yet" — this covers both an untranslated token in a
		// real target language and, for lang=en, every entry (English has no Translation
		// row at all). Callers already have to handle the null-fallback-to-English case,
		// so treating "en" as producing all-null entries needs no special client logic.
		public string? Translation { get; set; }
	}
}
