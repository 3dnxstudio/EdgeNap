using System;
using System.Runtime.InteropServices;

namespace EdgeNap.Shell
{
    /// <summary>Session lock, wake-up of the PC or of the displays, and changes of the display setup.</summary>
    internal sealed class SystemEvents : IDisposable
    {
        private const int WTS_SESSION_LOCK = 7;
        private const int WTS_SESSION_UNLOCK = 8;
        private const int PBT_APMRESUMEAUTOMATIC = 0x12;
        private const int PBT_POWERSETTINGCHANGE = 0x8013;

        private static readonly Guid ConsoleDisplayState = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");

        private readonly MessageWindow window;
        private readonly IntPtr displayNotification;

        public SystemEvents(MessageWindow window)
        {
            this.window = window;
            window.Received += OnMessage;
            WTSRegisterSessionNotification(window.Handle, 0);
            Guid setting = ConsoleDisplayState;
            displayNotification = RegisterPowerSettingNotification(window.Handle, ref setting, 0);
        }

        public event Action<bool>? LockChanged;
        public event Action? Resumed;
        public event Action? DisplaysChanged;

        public void Dispose()
        {
            window.Received -= OnMessage;
            WTSUnRegisterSessionNotification(window.Handle);
            if (displayNotification != IntPtr.Zero) UnregisterPowerSettingNotification(displayNotification);
        }

        private void OnMessage(int message, IntPtr wParam, IntPtr lParam)
        {
            switch (message)
            {
                case NativeMethods.WM_WTSSESSION_CHANGE:
                    if (wParam.ToInt32() == WTS_SESSION_LOCK) LockChanged?.Invoke(true);
                    else if (wParam.ToInt32() == WTS_SESSION_UNLOCK) LockChanged?.Invoke(false);
                    break;

                case NativeMethods.WM_POWERBROADCAST:
                    if (wParam.ToInt32() == PBT_APMRESUMEAUTOMATIC) Resumed?.Invoke();
                    else if (wParam.ToInt32() == PBT_POWERSETTINGCHANGE && lParam != IntPtr.Zero)
                    {
                        var setting = (Guid)Marshal.PtrToStructure(lParam, typeof(Guid));
                        const int dataOffset = 20;
                        if (setting == ConsoleDisplayState && Marshal.ReadInt32(lParam, dataOffset) == 1) Resumed?.Invoke();
                    }

                    break;

                case NativeMethods.WM_DISPLAYCHANGE:
                    DisplaysChanged?.Invoke();
                    break;
            }
        }

        [DllImport("wtsapi32.dll")]
        private static extern bool WTSRegisterSessionNotification(IntPtr window, int flags);

        [DllImport("wtsapi32.dll")]
        private static extern bool WTSUnRegisterSessionNotification(IntPtr window);

        [DllImport("user32.dll")]
        private static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient, ref Guid setting, int flags);

        [DllImport("user32.dll")]
        private static extern bool UnregisterPowerSettingNotification(IntPtr handle);
    }
}
