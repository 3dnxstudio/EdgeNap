using System;
using System.Windows.Interop;

namespace EdgeNap.Shell
{
    /// <summary>
    /// The hidden window that receives what Windows sends the app: tray clicks, shortcut, session lock,
    /// touch input, display changes. A real top-level window, because message-only windows get no broadcasts.
    /// </summary>
    internal sealed class MessageWindow : IDisposable
    {
        private const int WS_POPUP = unchecked((int)0x80000000);
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private readonly HwndSource source;

        public MessageWindow()
        {
            source = new HwndSource(new HwndSourceParameters("EdgeNap")
            {
                Width = 0,
                Height = 0,
                WindowStyle = WS_POPUP,
                ExtendedWindowStyle = WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
            });
            source.AddHook(Hook);
        }

        public delegate void MessageHandler(int message, IntPtr wParam, IntPtr lParam);

        public event MessageHandler? Received;

        public IntPtr Handle => source.Handle;

        public void Dispose() => source.Dispose();

        private IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            Received?.Invoke(message, wParam, lParam);
            return IntPtr.Zero;
        }
    }
}
