using System;
using System.Windows.Forms;
using Yozh.Interop;

namespace Yozh.Hotkeys
{
    /// <summary>Невидимое окно, которое принимает глобальную горячую клавишу.</summary>
    internal sealed class HotkeyListener : NativeWindow, IDisposable
    {
        private const int HotkeyId = 0x5A4F;

        public event Action Pressed;

        public HotkeyListener()
        {
            CreateHandle(new CreateParams());
        }

        /// <summary>Занимает клавишу. Возвращает false, если её уже держит другая программа.</summary>
        public bool Register(HotkeySpec spec)
        {
            Unregister();
            if (spec == null || !spec.IsValid) return false;
            return Win32.RegisterHotKey(Handle, HotkeyId, spec.Modifiers | Win32.MOD_NOREPEAT, spec.Vk);
        }

        public void Unregister()
        {
            if (Handle != IntPtr.Zero) Win32.UnregisterHotKey(Handle, HotkeyId);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Win32.WM_HOTKEY && m.WParam.ToInt64() == HotkeyId)
            {
                try
                {
                    Action handler = Pressed;
                    if (handler != null) handler();
                }
                catch (Exception ex)
                {
                    Yozh.Core.Logger.Error(ex);
                }
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Handle == IntPtr.Zero) return;
            Unregister();
            DestroyHandle();
        }
    }
}
