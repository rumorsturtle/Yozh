using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using Yozh.Core;
using Yozh.Interop;

namespace Yozh.UI
{
    /// <summary>Значки трея: обычный, «идёт запись» и «распознаю». Вызывающий обязан освободить Icon.</summary>
    internal static class TrayIcons
    {
        public static Icon Idle() { return Load("app.ico", Color.FromArgb(120, 80, 40)); }
        public static Icon Recording() { return Load("app_rec.ico", Color.Firebrick); }
        public static Icon Busy() { return Load("app_busy.ico", Color.DarkOrange); }

        private static Icon Load(string resource, Color fallbackColor)
        {
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                {
                    if (stream != null) return new Icon(stream, SystemInformation.SmallIconSize);
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
            return Fallback(fallbackColor);
        }

        /// <summary>Запасной значок (цветной круг) на случай, если встроенный не загрузился.</summary>
        private static Icon Fallback(Color color)
        {
            using (var bitmap = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bitmap))
                using (var brush = new SolidBrush(color))
                {
                    g.Clear(Color.Transparent);
                    g.FillEllipse(brush, 2, 2, 28, 28);
                }

                // Icon.FromHandle не владеет дескриптором: делаем копию и сразу освобождаем исходный.
                IntPtr handle = bitmap.GetHicon();
                try
                {
                    using (Icon temporary = Icon.FromHandle(handle))
                    {
                        return (Icon)temporary.Clone();
                    }
                }
                finally
                {
                    Win32.DestroyIcon(handle);
                }
            }
        }
    }
}
