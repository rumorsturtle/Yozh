using System;
using System.Runtime.InteropServices;

namespace Yozh.Interop
{
    /// <summary>Все обращения к Windows API собраны здесь.</summary>
    internal static class Win32
    {
        public const int WM_HOTKEY = 0x0312;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_NOREPEAT = 0x4000;

        /// <summary>Клавиша Ё на русской раскладке (тильда на английской).</summary>
        public const uint VK_OEM_3 = 0xC0;

        private const int VK_SHIFT = 0x10;
        private const int VK_CONTROL = 0x11;
        private const int VK_MENU = 0x12;
        private const int VK_LWIN = 0x5B;
        private const int VK_RWIN = 0x5C;
        private const ushort VK_V = 0x56;

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        // Объединение нужно целиком (с самым большим полем), иначе размер INPUT будет неверным.
        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public INPUTUNION u;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint idThread);

        /// <summary>Код языка текущей раскладки в окне, где стоит курсор (0 - не удалось определить).</summary>
        public static int ForegroundKeyboardLangId()
        {
            IntPtr window = GetForegroundWindow();
            if (window == IntPtr.Zero) return 0;

            uint processId;
            uint threadId = GetWindowThreadProcessId(window, out processId);
            if (threadId == 0) return 0;

            IntPtr layout = GetKeyboardLayout(threadId);
            return (int)((long)layout & 0xFFFF);
        }

        /// <summary>Нажата ли сейчас клавиша (читается состояние «железа», окно не важно).</summary>
        public static bool IsKeyDown(uint vk)
        {
            return (GetAsyncKeyState((int)vk) & 0x8000) != 0;
        }

        /// <summary>Отпущены ли Ctrl, Alt, Shift и Win. Иначе вставка превратится в другое сочетание.</summary>
        public static bool AllModifiersReleased()
        {
            return !IsKeyDown(VK_SHIFT) && !IsKeyDown(VK_CONTROL) && !IsKeyDown(VK_MENU) &&
                   !IsKeyDown(VK_LWIN) && !IsKeyDown(VK_RWIN);
        }

        /// <summary>Нажимает Ctrl+V в окне, которое сейчас в фокусе.</summary>
        public static bool SendCtrlV()
        {
            INPUT[] inputs =
            {
                Key(VK_CONTROL, false),
                Key(VK_V, false),
                Key(VK_V, true),
                Key(VK_CONTROL, true)
            };

            uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
            return sent == inputs.Length;
        }

        private static INPUT Key(int vk, bool up)
        {
            var input = new INPUT();
            input.type = INPUT_KEYBOARD;
            input.u.ki.wVk = (ushort)vk;
            input.u.ki.dwFlags = up ? KEYEVENTF_KEYUP : 0u;
            return input;
        }
    }
}
