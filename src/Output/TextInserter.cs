using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Yozh.Core;
using Yozh.Interop;

namespace Yozh.Output
{
    internal enum PasteResult
    {
        /// <summary>Текст вставлен (Ctrl+V отправлен).</summary>
        Pasted,

        /// <summary>Текст лежит в буфере обмена, но вставить автоматически не удалось.</summary>
        CopiedOnly,

        /// <summary>Буфер обмена занят другой программой, текст не скопирован.</summary>
        ClipboardBusy
    }

    /// <summary>Вставляет текст туда, где стоит курсор: кладёт его в буфер обмена и нажимает Ctrl+V.</summary>
    internal static class TextInserter
    {
        /// <summary>Нужен вызов из потока окон.</summary>
        public static async Task<PasteResult> PasteAsync(string text, CancellationToken ct)
        {
            try
            {
                // true - оставить текст в буфере после выхода; 10 попыток, если буфер занят другой программой.
                Clipboard.SetDataObject(text, true, 10, 50);
            }
            catch (ExternalException ex)
            {
                Logger.Error(ex);
                return PasteResult.ClipboardBusy;
            }

            // Пока зажаты Ctrl/Alt/Shift/Win, вместо Ctrl+V получится другое сочетание. Ждём не дольше 1,5 секунды.
            for (int waited = 0; !Win32.AllModifiersReleased(); waited += 25)
            {
                if (waited >= 1500) return PasteResult.CopiedOnly;
                await Task.Delay(25, ct);
            }

            return Win32.SendCtrlV() ? PasteResult.Pasted : PasteResult.CopiedOnly;
        }
    }
}
