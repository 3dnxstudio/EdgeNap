using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace EdgeNap.Shell
{
    /// <summary>
    /// Counts the fingers on the XENEON EDGE by listening to its touch reports. It only listens: iCUE and
    /// the other programs keep receiving the touches. Other touch screens are ignored.
    /// </summary>
    internal sealed class TouchInput : IDisposable
    {
        private const string EdgeDigitizer = "VID_27C0&PID_0859";
        private const ushort DigitizerPage = 0x0D, TouchScreen = 0x04, Finger = 0x22, TipSwitch = 0x42;
        private const uint RIDEV_INPUTSINK = 0x100, RIDEV_REMOVE = 0x01, RIDEV_DEVNOTIFY = 0x2000;
        private const uint RID_INPUT = 0x10000003, RIDI_DEVICENAME = 0x20000007, RIDI_PREPARSEDDATA = 0x20000005;
        private const int WM_INPUT_DEVICE_CHANGE = 0x00FE;
        private const int HidSuccess = 0x00110000;

        private readonly MessageWindow window;
        private readonly Dictionary<IntPtr, TouchReportReader?> readers = new Dictionary<IntPtr, TouchReportReader?>();
        private bool listening;

        public TouchInput(MessageWindow window) => this.window = window;

        public event Action<int>? FingersChanged;

        public bool Listening
        {
            get => listening;
            set
            {
                if (value == listening) return;
                listening = value;
                if (value) window.Received += OnMessage;
                else window.Received -= OnMessage;

                var device = new RAWINPUTDEVICE
                {
                    UsagePage = DigitizerPage,
                    Usage = TouchScreen,
                    Flags = value ? RIDEV_INPUTSINK | RIDEV_DEVNOTIFY : RIDEV_REMOVE,
                    Target = value ? window.Handle : IntPtr.Zero,
                };
                RegisterRawInputDevices(new[] { device }, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
            }
        }

        public void Dispose() => Listening = false;

        private void OnMessage(int message, IntPtr wParam, IntPtr lParam)
        {
            // The digitizer leaves and comes back with the screen: its handles do not survive that.
            if (message == WM_INPUT_DEVICE_CHANGE) readers.Clear();
            if (message != NativeMethods.WM_INPUT) return;

            int headerSize = 8 + 2 * IntPtr.Size;
            uint size = 0;
            GetRawInputData(lParam, RID_INPUT, null, ref size, (uint)headerSize);
            if (size == 0) return;
            var buffer = new byte[size];
            if (GetRawInputData(lParam, RID_INPUT, buffer, ref size, (uint)headerSize) != size) return;

            var device = (IntPtr)(IntPtr.Size == 8 ? BitConverter.ToInt64(buffer, 8) : BitConverter.ToInt32(buffer, 8));
            if (!readers.TryGetValue(device, out TouchReportReader? reader))
                readers[device] = reader = CreateReader(device);
            if (reader == null) return;

            int reportSize = BitConverter.ToInt32(buffer, headerSize);
            int count = BitConverter.ToInt32(buffer, headerSize + 4);
            for (int i = 0; i < count; i++)
            {
                var report = new byte[reportSize];
                Buffer.BlockCopy(buffer, headerSize + 8 + i * reportSize, report, 0, reportSize);
                FingersChanged?.Invoke(reader.CountFingers(report));
            }
        }

        private static TouchReportReader? CreateReader(IntPtr device)
        {
            uint length = 512;
            var name = new StringBuilder((int)length);
            GetRawInputDeviceInfo(device, RIDI_DEVICENAME, name, ref length);
            if (name.ToString().IndexOf(EdgeDigitizer, StringComparison.OrdinalIgnoreCase) < 0) return null;

            uint size = 0;
            GetRawInputDeviceInfo(device, RIDI_PREPARSEDDATA, (byte[]?)null, ref size);
            if (size == 0) return null;
            var preparsed = new byte[size];
            GetRawInputDeviceInfo(device, RIDI_PREPARSEDDATA, preparsed, ref size);
            return new TouchReportReader(preparsed);
        }

        /// <summary>Reads how many fingers a touch report says are pressed.</summary>
        internal sealed class TouchReportReader
        {
            private readonly byte[] preparsed;
            private readonly List<ushort> fingers = new List<ushort>();

            public TouchReportReader(byte[] preparsed)
            {
                this.preparsed = preparsed;
                var caps = new byte[64];
                if (HidP_GetCaps(preparsed, caps) != HidSuccess) return;
                uint count = BitConverter.ToUInt16(caps, 44);
                var nodes = new LinkCollectionNode[count];
                if (count == 0 || HidP_GetLinkCollectionNodes(nodes, ref count, preparsed) != HidSuccess) return;
                for (ushort i = 0; i < count; i++)
                    if (nodes[i].UsagePage == DigitizerPage && nodes[i].Usage == Finger) fingers.Add(i);
            }

            public int MaximumFingers => fingers.Count;

            public int CountFingers(byte[] report)
            {
                int down = 0;
                var usages = new ushort[8];
                foreach (ushort collection in fingers)
                {
                    uint count = (uint)usages.Length;
                    if (HidP_GetUsages(0, DigitizerPage, collection, usages, ref count, preparsed, report, (uint)report.Length) != HidSuccess)
                        continue;
                    if (Array.IndexOf(usages, TipSwitch, 0, (int)count) >= 0) down++;
                }

                return down;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTDEVICE
        {
            public ushort UsagePage;
            public ushort Usage;
            public uint Flags;
            public IntPtr Target;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LinkCollectionNode
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort Parent;
            public ushort NumberOfChildren;
            public ushort NextSibling;
            public ushort FirstChild;
            public uint Flags;
            public IntPtr UserContext;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);

        [DllImport("user32.dll")]
        private static extern uint GetRawInputData(IntPtr input, uint command, [Out] byte[]? data, ref uint size, uint headerSize);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetRawInputDeviceInfoW")]
        private static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, StringBuilder data, ref uint size);

        [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")]
        private static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, [Out] byte[]? data, ref uint size);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(byte[] preparsed, [Out] byte[] caps);

        [DllImport("hid.dll")]
        private static extern int HidP_GetLinkCollectionNodes([Out] LinkCollectionNode[] nodes, ref uint count, byte[] preparsed);

        [DllImport("hid.dll")]
        private static extern int HidP_GetUsages(int reportType, ushort usagePage, ushort collection, [Out] ushort[] usages,
            ref uint count, byte[] preparsed, byte[] report, uint reportLength);
    }
}
