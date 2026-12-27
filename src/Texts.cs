using System.Globalization;

namespace QuickFPS
{
    internal static class Texts
    {
        private static bool _french;

        /// <param name="language">"fr", "en" or "auto" (the language of Windows).</param>
        public static void Use(string language) =>
            _french = language == "fr" || (language != "en" && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr");

        public static string T(string french, string english) => _french ? french : english;
    }
}
