using System;

namespace db_model.Translations
{
    /// <summary>
    /// A target language available for translation. English is never a row here — it's
    /// the source language every TranslationToken.Text is written in, so it never needs
    /// a Translation row either.
    /// </summary>
    public class Language
    {
        public const string English = "en";

        public required string Code { get; set; }
        public required string EnglishName { get; set; }
        public required string NativeName { get; set; }
        public bool IsEnabled { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
