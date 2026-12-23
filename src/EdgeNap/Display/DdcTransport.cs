using System;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace EdgeNap.Display
{
    /// <summary>Finds the XENEON EDGE among the monitors and talks to it over DDC/CI.</summary>
    internal sealed class DdcTransport : IEdgeTransport
    {
        private sealed class Target
        {
            public IntPtr Monitor;
            public int Index;
            public ScreenBounds Bounds;
            public string DeviceId = "";
        }

        public ScreenBounds? Locate() => Find()?.Bounds;

        public bool TryGet(byte code, out VcpValue value)
        {
            VcpValue result = default;
            bool ok = WithMonitor(handle =>
            {
                if (!GetVCPFeatureAndVCPFeatureReply(handle, code, out _, out uint current, out uint maximum)) return false;
                result = new VcpValue((int)current, (int)maximum);
                return true;
            });
            value = result;
            return ok;
        }

        public bool TrySet(byte code, int value) => WithMonitor(handle => SetVCPFeature(handle, code, (uint)value));

        public string Describe()
        {
            Target? target = Find();
            if (target == null) return "Screen: not found";

            var text = new StringBuilder();
            string[] id = target.DeviceId.Split('#');
            text.AppendLine($"Screen: {(id.Length > 1 ? id[1] : "?")}, {target.Bounds.Width}x{target.Bounds.Height}, name \"{EdidName(target.DeviceId)}\"");
            WithMonitor(handle =>
            {
                if (!GetCapabilitiesStringLength(handle, out uint length) || length == 0) return false;
                var capabilities = new StringBuilder((int)length + 1);
                if (CapabilitiesRequestAndCapabilitiesReply(handle, capabilities, length))
                    text.AppendLine("Capabilities: " + capabilities);
                return true;
            });
            return text.ToString();
        }

        private static bool WithMonitor(Func<IntPtr, bool> action)
        {
            Target? target = Find();
            if (target == null || !GetNumberOfPhysicalMonitorsFromHMONITOR(target.Monitor, out uint count) || count == 0)
                return false;

            var monitors = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(target.Monitor, count, monitors)) return false;
            try
            {
                // Several physical monitors share one HMONITOR when the desktop is duplicated.
                return action(monitors[Math.Min(target.Index, monitors.Length - 1)].Handle);
            }
            finally
            {
                DestroyPhysicalMonitors(count, monitors);
            }
        }

        private static Target? Find()
        {
            Target? found = null;
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
            {
                var info = new MONITORINFOEX { Size = Marshal.SizeOf(typeof(MONITORINFOEX)) };
                if (!GetMonitorInfo(monitor, ref info)) return true;

                int index = 0;
                var device = new DISPLAY_DEVICE { Size = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
                for (uint i = 0; EnumDisplayDevices(info.Device, i, ref device, EDD_GET_DEVICE_INTERFACE_NAME); i++)
                {
                    if ((device.StateFlags & DISPLAY_DEVICE_ACTIVE) == 0) continue;
                    if (IsEdge(device.DeviceId))
                    {
                        found = new Target
                        {
                            Monitor = monitor,
                            Index = index,
                            DeviceId = device.DeviceId,
                            Bounds = new ScreenBounds(info.Monitor.Left, info.Monitor.Top,
                                info.Monitor.Right - info.Monitor.Left, info.Monitor.Bottom - info.Monitor.Top),
                        };
                        return false;
                    }

                    index++;
                }

                return true;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>
        /// "CRX" is Corsair's maker code. Units seen so far report CRXED00; for any other Corsair
        /// monitor, the name stored in its EDID decides.
        /// </summary>
        private static bool IsEdge(string deviceId)
        {
            if (deviceId.IndexOf("#CRXED", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return deviceId.IndexOf("#CRX", StringComparison.OrdinalIgnoreCase) >= 0
                   && EdidName(deviceId).IndexOf("XENEON EDGE", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string EdidName(string deviceId)
        {
            // \\?\DISPLAY#CRXED00#5&27d77620&0&UID4358#{guid}
            string[] parts = deviceId.Split('#');
            if (parts.Length < 3) return "";
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{parts[1]}\{parts[2]}\Device Parameters");
            return key?.GetValue("EDID") is byte[] edid ? ParseEdidName(edid) : "";
        }

        internal static string ParseEdidName(byte[] edid)
        {
            for (int offset = 54; offset + 18 <= Math.Min(edid.Length, 126); offset += 18)
            {
                bool isName = edid[offset] == 0 && edid[offset + 1] == 0 && edid[offset + 3] == 0xFC;
                if (isName) return Encoding.ASCII.GetString(edid, offset + 5, 13).Split('\n')[0].Trim();
            }

            return "";
        }

        private const uint EDD_GET_DEVICE_INTERFACE_NAME = 1;
        private const uint DISPLAY_DEVICE_ACTIVE = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MONITORINFOEX
        {
            public int Size;
            public RECT Monitor;
            public RECT Work;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DISPLAY_DEVICE
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public uint StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PHYSICAL_MONITOR
        {
            public IntPtr Handle;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        }

        private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);

        [DllImport("user32.dll")]
        private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplayDevices(string device, uint index, ref DISPLAY_DEVICE result, uint flags);

        [DllImport("dxva2.dll")]
        private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);

        [DllImport("dxva2.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] PHYSICAL_MONITOR[] monitors);

        [DllImport("dxva2.dll", CharSet = CharSet.Unicode)]
        private static extern bool DestroyPhysicalMonitors(uint count, PHYSICAL_MONITOR[] monitors);

        [DllImport("dxva2.dll")]
        private static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr monitor, byte code, out uint type, out uint current, out uint maximum);

        [DllImport("dxva2.dll")]
        private static extern bool SetVCPFeature(IntPtr monitor, byte code, uint value);

        [DllImport("dxva2.dll")]
        private static extern bool GetCapabilitiesStringLength(IntPtr monitor, out uint length);

        [DllImport("dxva2.dll", CharSet = CharSet.Ansi)]
        private static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr monitor, StringBuilder text, uint length);
    }
}
