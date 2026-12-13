using System;
using System.Diagnostics;
using Yozh.Core;

namespace Yozh.Shell
{
    /// <summary>Открывает папку или ссылку средствами Windows (проводник, браузер по умолчанию).</summary>
    internal static class ShellOpen
    {
        /// <summary>Возвращает false, если открыть не удалось (причина записана в журнал).</summary>
        public static bool Open(string target)
        {
            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                return false;
            }
        }
    }
}
