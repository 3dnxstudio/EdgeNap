using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using EdgeNap.Display;

namespace EdgeNap.UI
{
    /// <summary>
    /// Covers the screen in black and waits for a touch or a click. It also keeps touches away from the
    /// widgets underneath, so waking the screen never presses one of them. A plain Win32 window: WPF does
    /// not reliably receive touches in a window that never takes the focus.
    /// </summary>
    internal sealed class BlackoutWindow : IBlackout
    {
        public const string Title = "EdgeNap blackout";
        private const string ClassName = "EdgeNapBlackout";

        /// <summary>Fingers still leaving the screen must not wake it at once.</summary>
        private const int ArmingMilliseconds = 700;

        private const int WM_CLOSE = 0x10, WM_SETCURSOR = 0x20, WM_MOUSEACTIVATE = 0x21, WM_POINTERDOWN = 0x246;
        private const int WM_LBUTTONDOWN = 0x201, WM_RBUTTONDOWN = 0x204, WM_MBUTTONDOWN = 0x207;
        private const int MA_NOACTIVATE = 3;
        private const uint WS_POPUP = 0x80000000;
        private const uint WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        private const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        private const int BLACK_BRUSH = 4;
        private static readonly IntPtr HwndTopmost = new IntPtr(-1);

        private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        private readonly DispatcherTimer keepOnTop;
        private readonly Stopwatch shown = new Stopwatch();
        private readonly WindowProcedure procedure;
        private IntPtr window;
        private ScreenBounds bounds;

        public BlackoutWindow()
        {
            procedure = OnMessage;
            var description = new WNDCLASSEX
            {
                Size = Marshal.SizeOf(typeof(WNDCLASSEX)),
                Procedure = procedure,
                Instance = GetModuleHandle(null),
                Background = GetStockObject(BLACK_BRUSH),
                ClassName = ClassName,
            };
            if (RegisterClassEx(ref description) == 0) throw new Win32Exception();

            // iCUE and others like to come back on top.
            keepOnTop = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            keepOnTop.Tick += (_, _) => Place();
        }

        public event Action? Touched;

        public void Show(ScreenBounds target)
        {
            bounds = target;
            if (window == IntPtr.Zero)
            {
                window = CreateWindowEx(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, ClassName, Title, WS_POPUP,
                    target.Left, target.Top, target.Width, target.Height,
                    IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
                shown.Restart();
            }

            Place();
            keepOnTop.Start();
        }

        public void Hide()
        {
            keepOnTop.Stop();
            if (window != IntPtr.Zero) DestroyWindow(window);
            window = IntPtr.Zero;
        }

        private void Place() => Shell.NativeMethods.SetWindowPos(window, HwndTopmost,
            bounds.Left, bounds.Top, bounds.Width, bounds.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);

        private IntPtr OnMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam)
        {
            switch (message)
            {
                case WM_POINTERDOWN:
                case WM_LBUTTONDOWN:
                case WM_RBUTTONDOWN:
                case WM_MBUTTONDOWN:
                    if (shown.ElapsedMilliseconds > ArmingMilliseconds)
                        dispatcher.BeginInvoke(new Action(() => Touched?.Invoke()));
                    return IntPtr.Zero;
                case WM_MOUSEACTIVATE:
                    return new IntPtr(MA_NOACTIVATE);
                case WM_SETCURSOR:
                    SetCursor(IntPtr.Zero);
                    return new IntPtr(1);
                case WM_CLOSE:
                    return IntPtr.Zero;
                default:
                    return DefWindowProc(handle, message, wParam, lParam);
            }
        }

        private delegate IntPtr WindowProcedure(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASSEX
        {
            public int Size;
            public uint Style;
            public WindowProcedure Procedure;
            public int ClassExtra;
            public int WindowExtra;
            public IntPtr Instance;
            public IntPtr Icon;
            public IntPtr Cursor;
            public IntPtr Background;
            public string? MenuName;
            public string ClassName;
            public IntPtr SmallIcon;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ushort RegisterClassEx(ref WNDCLASSEX description);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(uint extendedStyle, string className, string title, uint style,
            int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool DestroyWindow(IntPtr window);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr DefWindowProc(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr SetCursor(IntPtr cursor);

        [DllImport("gdi32.dll")]
        private static extern IntPtr GetStockObject(int index);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string? name);
    }
}
