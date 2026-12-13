using System;
using Microsoft.Win32;

namespace Yozh.Core
{
    /// <summary>
    /// Запуск вместе с Windows: запись в разделе автозапуска текущего пользователя (HKCU\...\Run).
    /// Права администратора не нужны. Источник истины - сам реестр, в настройках состояние не дублируется.
    /// </summary>
    internal static class AutoStart
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "Yozh";
        private const string QuietFlag = "--autostart";

        /// <summary>Программа запущена самим Windows при входе в систему (а не вручную).</summary>
        public static bool StartedByWindows
        {
            get { return Array.IndexOf(Environment.GetCommandLineArgs(), QuietFlag) >= 0; }
        }

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    string value = key == null ? null : key.GetValue(ValueName) as string;
                    return !string.IsNullOrWhiteSpace(value);
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                return false;
            }
        }

        /// <summary>Включает или выключает автозапуск. Возвращает false, если не получилось.</summary>
        public static bool Set(bool enable)
        {
            try
            {
                if (enable)
                {
                    string command = Command();
                    if (command == null) return false;

                    using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                    {
                        if (key == null) return false;
                        key.SetValue(ValueName, command, RegistryValueKind.String);
                    }
                }
                else
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                    {
                        if (key != null) key.DeleteValue(ValueName, false);
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                return false;
            }
        }

        /// <summary>
        /// Если автозапуск включён, но папку с программой перенесли, исправляет путь в реестре
        /// (вызывается при каждом запуске программы).
        /// </summary>
        public static void RepairPathIfNeeded()
        {
            try
            {
                string command = Command();
                if (command == null) return;

                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return;

                    string current = key.GetValue(ValueName) as string;
                    if (string.IsNullOrWhiteSpace(current)) return;   // автозапуск не включён

                    if (!string.Equals(current, command, StringComparison.OrdinalIgnoreCase))
                        key.SetValue(ValueName, command, RegistryValueKind.String);
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
        }

        /// <summary>Команда запуска: полный путь к Yozh.exe в кавычках (путь может содержать пробелы) и флаг тихого старта.</summary>
        private static string Command()
        {
            string path = Environment.ProcessPath;
            return string.IsNullOrEmpty(path) ? null : "\"" + path + "\" " + QuietFlag;
        }
    }
}
