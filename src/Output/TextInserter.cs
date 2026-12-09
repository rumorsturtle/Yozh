using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Yozh.Interop;

namespace Yozh.Output
{
    /// <summary>Вставляет текст туда, где стоит курсор: кладёт его в буфер обмена и нажимает Ctrl+V.</summary>
    internal static class TextInserter
    {
        /// <summary>
        /// Возвращает false, если текст в буфере есть, но вставить его не удалось
        /// (например, пользователь всё ещё держит Ctrl/Alt). Нужен вызов из потока окон.
        /// </summary>
        public static async Task<bool> PasteAsync(string text, CancellationToken ct)
        {
            // true - оставить текст в буфере после выхода; 10 попыток, если буфер занят другой программой.
            Clipboard.SetDataObject(text, true, 10, 50);

            // Пока зажаты Ctrl/Alt/Shift/Win, вместо Ctrl+V получится другое сочетание. Ждём не дольше 1,5 секунды.
            for (int waited = 0; !Win32.AllModifiersReleased(); waited += 25)
            {
                if (waited >= 1500) return false;
                await Task.Delay(25, ct);
            }

            return Win32.SendCtrlV();
        }
    }
}
