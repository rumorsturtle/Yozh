using System;
using System.IO;

namespace Yozh.Core
{
    /// <summary>Все пути программы в одном месте. Данные лежат в %APPDATA%\Yozh.</summary>
    internal static class AppPaths
    {
        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Yozh");

        public static readonly string SettingsFile = Path.Combine(DataDir, "settings.json");
        public static readonly string ErrorLog = Path.Combine(DataDir, "error.log");
        public static readonly string ModelsDir = Path.Combine(DataDir, "models");
    }
}
