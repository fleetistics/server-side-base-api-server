using System.Diagnostics.CodeAnalysis;
using db_model.Translations;

namespace api_server.Controllers.Translations.Dto
{
	public class LanguageDto
	{
		public LanguageDto() { }

		[SetsRequiredMembers]
		public LanguageDto(Language language)
		{
			Code = language.Code;
			EnglishName = language.EnglishName;
			NativeName = language.NativeName;
			IsEnabled = language.IsEnabled;
		}

		public required string Code { get; set; }
		public required string EnglishName { get; set; }
		public required string NativeName { get; set; }
		public required bool IsEnabled { get; set; }
	}
}
