using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace EdgeNap.Shell
{
    internal enum TrayLook
    {
        On,
        Off,
        Missing,
    }

    /// <summary>The icon in the notification area. Drawn at run time so it is sharp at any scale.</summary>
    internal sealed class TrayIcon : IDisposable
    {
        private const int CallbackMessage = NativeMethods.WM_APP + 1;
        private const uint IconId = 1;

        private const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
        private const uint NIF_MESSAGE = 0x01, NIF_ICON = 0x02, NIF_TIP = 0x04, NIF_SHOWTIP = 0x80;
        private const int NIN_SELECT = 0x400, NIN_KEYSELECT = 0x401;
        private const int SM_CXSMICON = 49;

        private readonly MessageWindow window;
        private readonly int taskbarCreated = NativeMethods.RegisterWindowMessage("TaskbarCreated");
        private IntPtr icon;
        private string tip = "";

        public TrayIcon(MessageWindow window)
        {
            this.window = window;
            window.Received += OnMessage;
        }

        public event Action? Clicked;
        public event Action? MiddleClicked;
        public event Action? MenuRequested;

        public void Show(TrayLook look, bool lightTaskbar, string text)
        {
            IntPtr previous = icon;
            icon = Draw(look, lightTaskbar, NativeMethods.GetSystemMetrics(SM_CXSMICON));
            tip = text.Length > 127 ? text.Substring(0, 127) : text;

            NOTIFYICONDATA data = CreateData();
            if (!Shell_NotifyIcon(NIM_MODIFY, ref data)) Add();
            if (previous != IntPtr.Zero) NativeMethods.DestroyIcon(previous);
        }

        /// <summary>Where the icon is, in physical pixels. False when Windows keeps it out of sight.</summary>
        public bool TryGetBounds(out NativeMethods.RECT bounds)
        {
            var identifier = new NOTIFYICONIDENTIFIER
            {
                Size = Marshal.SizeOf(typeof(NOTIFYICONIDENTIFIER)),
                Window = window.Handle,
                Id = IconId,
            };
            return Shell_NotifyIconGetRect(ref identifier, out bounds) == 0;
        }

        public void Dispose()
        {
            window.Received -= OnMessage;
            NOTIFYICONDATA data = CreateData();
            Shell_NotifyIcon(NIM_DELETE, ref data);
            if (icon != IntPtr.Zero) NativeMethods.DestroyIcon(icon);
            icon = IntPtr.Zero;
        }

        private void Add()
        {
            NOTIFYICONDATA data = CreateData();
            Shell_NotifyIcon(NIM_ADD, ref data);
            data.Version = 4;
            Shell_NotifyIcon(NIM_SETVERSION, ref data);
        }

        private void OnMessage(int message, IntPtr wParam, IntPtr lParam)
        {
            if (message == taskbarCreated && icon != IntPtr.Zero)
            {
                Add();
                return;
            }

            if (message != CallbackMessage) return;
            switch ((int)(lParam.ToInt64() & 0xFFFF))
            {
                case NIN_SELECT:
                case NIN_KEYSELECT: Clicked?.Invoke(); break;
                case NativeMethods.WM_MBUTTONUP: MiddleClicked?.Invoke(); break;
                case NativeMethods.WM_CONTEXTMENU: MenuRequested?.Invoke(); break;
            }
        }

        private NOTIFYICONDATA CreateData() => new NOTIFYICONDATA
        {
            Size = Marshal.SizeOf(typeof(NOTIFYICONDATA)),
            Window = window.Handle,
            Id = IconId,
            Flags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP,
            CallbackMessage = CallbackMessage,
            Icon = icon,
            Tip = tip,
            Info = "",
            InfoTitle = "",
        };

        /// <summary>The strip-shaped screen: filled when on, outlined with a moon when off, faded when missing.</summary>
        internal static Bitmap DrawBitmap(TrayLook look, bool lightTaskbar, int size)
        {
            var bitmap = new Bitmap(size, size);
            using Graphics graphics = Graphics.FromImage(bitmap);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;

            float unit = size / 16f;
            Color ink = lightTaskbar ? Color.FromArgb(26, 26, 26) : Color.White;
            if (look == TrayLook.Missing) ink = Color.FromArgb(110, ink);

            using var pen = new Pen(ink, Math.Max(1f, (float)Math.Round(1.2f * unit)));
            using var brush = new SolidBrush(ink);
            float inset = pen.Width / 2;
            using GraphicsPath strip = Rounded(new RectangleF(inset, 4 * unit + inset, size - 2 * inset, 8 * unit - 2 * inset), 1.8f * unit);
            graphics.DrawPath(pen, strip);

            if (look == TrayLook.On)
            {
                using GraphicsPath lit = Rounded(new RectangleF(2.4f * unit, 6.4f * unit, 11.2f * unit, 3.2f * unit), 0.6f * unit);
                graphics.FillPath(brush, lit);
            }
            else if (look == TrayLook.Off)
            {
                using var moon = new GraphicsPath();
                moon.AddEllipse(6.2f * unit, 6.1f * unit, 3.8f * unit, 3.8f * unit);
                using var region = new Region(moon);
                using var bite = new GraphicsPath();
                bite.AddEllipse(7.8f * unit, 5.4f * unit, 3.4f * unit, 3.4f * unit);
                region.Exclude(bite);
                graphics.FillRegion(brush, region);
            }

            return bitmap;
        }

        private static IntPtr Draw(TrayLook look, bool lightTaskbar, int size)
        {
            using Bitmap bitmap = DrawBitmap(look, lightTaskbar, size);
            return bitmap.GetHicon();
        }

        private static GraphicsPath Rounded(RectangleF bounds, float radius)
        {
            float diameter = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NOTIFYICONDATA
        {
            public int Size;
            public IntPtr Window;
            public uint Id;
            public uint Flags;
            public int CallbackMessage;
            public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
            public uint State;
            public uint StateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
            public uint InfoFlags;
            public Guid Guid;
            public IntPtr BalloonIcon;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NOTIFYICONIDENTIFIER
        {
            public int Size;
            public IntPtr Window;
            public uint Id;
            public Guid Guid;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "Shell_NotifyIconW")]
        private static extern bool Shell_NotifyIcon(uint message, ref NOTIFYICONDATA data);

        [DllImport("shell32.dll")]
        private static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER identifier, out NativeMethods.RECT rect);
    }
}
