using System;
using System.Windows.Input;
using EdgeNap.Core;

namespace EdgeNap.Shell
{
    /// <summary>One system-wide keyboard shortcut.</summary>
    internal sealed class GlobalHotkey : IDisposable
    {
        private const int Id = 1;
        private const uint MOD_NOREPEAT = 0x4000;

        private readonly MessageWindow window;
        private bool registered;

        public GlobalHotkey(MessageWindow window)
        {
            this.window = window;
            window.Received += OnMessage;
        }

        public event Action? Pressed;

        /// <summary>False when another program already owns the shortcut. Null removes it.</summary>
        public bool Register(HotkeyGesture? gesture)
        {
            Unregister();
            if (gesture == null) return true;

            uint modifiers = MOD_NOREPEAT;
            if ((gesture.Modifiers & ModifierKeys.Alt) != 0) modifiers |= 1;
            if ((gesture.Modifiers & ModifierKeys.Control) != 0) modifiers |= 2;
            if ((gesture.Modifiers & ModifierKeys.Shift) != 0) modifiers |= 4;
            if ((gesture.Modifiers & ModifierKeys.Windows) != 0) modifiers |= 8;
            registered = NativeMethods.RegisterHotKey(window.Handle, Id, modifiers,
                (uint)KeyInterop.VirtualKeyFromKey(gesture.Key));
            return registered;
        }

        public void Unregister()
        {
            if (registered) NativeMethods.UnregisterHotKey(window.Handle, Id);
            registered = false;
        }

        public void Dispose()
        {
            window.Received -= OnMessage;
            Unregister();
        }

        private void OnMessage(int message, IntPtr wParam, IntPtr lParam)
        {
            if (message == NativeMethods.WM_HOTKEY && wParam.ToInt32() == Id) Pressed?.Invoke();
        }
    }
}
