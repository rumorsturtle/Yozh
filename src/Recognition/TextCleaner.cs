using System.Text.RegularExpressions;

namespace Yozh.Recognition
{
    /// <summary>Убирает из ответа Whisper служебные метки вроде [BLANK_AUDIO] и лишние пробелы.</summary>
    internal static class TextCleaner
    {
        private static readonly Regex Marks = new Regex(@"\[[^\]]*\]", RegexOptions.Compiled);
        private static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.Compiled);

        public static string Clean(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string text = Marks.Replace(raw, " ");
            text = Spaces.Replace(text, " ");
            return text.Trim();
        }
    }
}
