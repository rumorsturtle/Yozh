using System;
using System.Collections.Generic;
using Yozh.Core;
using Yozh.Interop;

namespace Yozh.Input
{
    /// <summary>
    /// Язык речи по раскладке клавиатуры в окне, где стоит курсор. Если раскладку определить не удалось
    /// или язык не из списка, возвращается "auto" (Whisper определит язык по самой речи).
    /// </summary>
    internal static class KeyboardLanguage
    {
        public const string Auto = "auto";

        // Основной код языка Windows (младшие 10 бит) -> код языка Whisper.
        private static readonly Dictionary<int, string> Map = new Dictionary<int, string>
        {
            { 0x19, "ru" }, { 0x09, "en" }, { 0x22, "uk" }, { 0x23, "be" }, { 0x07, "de" },
            { 0x0C, "fr" }, { 0x0A, "es" }, { 0x10, "it" }, { 0x15, "pl" }, { 0x1F, "tr" },
            { 0x16, "pt" }, { 0x05, "cs" }, { 0x1D, "sv" }, { 0x13, "nl" }, { 0x04, "zh" },
            { 0x11, "ja" }, { 0x12, "ko" }, { 0x01, "ar" }, { 0x0D, "he" }, { 0x39, "hi" },
            { 0x08, "el" }, { 0x0E, "hu" }, { 0x18, "ro" }, { 0x02, "bg" }, { 0x1A, "hr" },
            { 0x1B, "sk" }, { 0x24, "sl" }, { 0x25, "et" }, { 0x26, "lv" }, { 0x27, "lt" },
            { 0x0B, "fi" }, { 0x06, "da" }, { 0x14, "no" }, { 0x21, "id" }, { 0x2A, "vi" },
            { 0x1E, "th" }, { 0x29, "fa" }, { 0x3F, "kk" }, { 0x2B, "hy" }, { 0x37, "ka" },
            { 0x2C, "az" }, { 0x43, "uz" }
        };

        public static string Detect()
        {
            try
            {
                int langId = Win32.ForegroundKeyboardLangId();
                if (langId == 0) return Auto;

                string code;
                return Map.TryGetValue(langId & 0x3FF, out code) ? code : Auto;
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                return Auto;
            }
        }
    }
}
