using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace EdgeNap.Display
{
    /// <summary>
    /// A simulated screen with the quirks measured on a real one: it goes quiet for a moment after a
    /// power change, forgets what it is told while waking up, and has two scales for its color gains. Used by --demo and by the tests.
    /// </summary>
    internal sealed class DemoTransport : IEdgeTransport
    {
        private readonly object gate = new object();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly int quietAfterOff;
        private readonly int quietAfterOn;
        private readonly Dictionary<byte, VcpValue> values = new Dictionary<byte, VcpValue>
        {
            [Vcp.Power] = new VcpValue(Vcp.PowerOn, 5),
            [Vcp.Backlight] = new VcpValue(80, 100),
            [Vcp.Contrast] = new VcpValue(50, 100),
            [Vcp.Sharpness] = new VcpValue(2, 4),
            [Vcp.GainRed] = new VcpValue(151, 255),
            [Vcp.GainGreen] = new VcpValue(127, 255),
            [Vcp.GainBlue] = new VcpValue(139, 255),
        };

        private long quietUntil;
        private long deafUntil;

        public DemoTransport(int quietAfterOff = 300, int quietAfterOn = 1200)
        {
            this.quietAfterOff = quietAfterOff;
            this.quietAfterOn = quietAfterOn;
        }

        public bool Present { get; set; } = true;

        /// <summary>As on the real screen. False for a firmware that would use one scale both ways.</summary>
        public bool GainsInPercent { get; set; } = true;

        public int Writes { get; private set; }

        public int this[byte code]
        {
            get
            {
                lock (gate) return values[code].Current;
            }
        }

        /// <summary>Changes a value behind the app's back, as iCUE or a replugged cable would.</summary>
        public void Force(byte code, int value)
        {
            lock (gate) values[code] = new VcpValue(value, values[code].Maximum);
        }

        public ScreenBounds? Locate() => Present ? new ScreenBounds(0, 0, 2560, 720) : (ScreenBounds?)null;

        public bool TryGet(byte code, out VcpValue value)
        {
            lock (gate)
            {
                value = default;
                if (!Present || clock.ElapsedMilliseconds < quietUntil) return false;
                return values.TryGetValue(code, out value);
            }
        }

        public bool TrySet(byte code, int value)
        {
            lock (gate)
            {
                if (!Present || !values.TryGetValue(code, out VcpValue old)) return false;
                long now = clock.ElapsedMilliseconds;
                if (now < quietUntil) return false;

                Writes++;
                if (code != Vcp.Power)
                {
                    // Accepted but lost: seen on the real screen just after it wakes up.
                    if (Vcp.IsGain(code) && GainsInPercent) value = Vcp.PercentToGain(value);
                    if (now >= deafUntil) values[code] = new VcpValue(Math.Min(value, old.Maximum), old.Maximum);
                    return true;
                }

                bool on = value == Vcp.PowerOn;
                bool wasOn = old.Current == Vcp.PowerOn;
                values[code] = new VcpValue(on ? Vcp.PowerOn : 2, old.Maximum);
                if (on == wasOn) return true;
                quietUntil = now + (on ? quietAfterOn : quietAfterOff);
                deafUntil = on ? quietUntil + 200 : 0;
                return true;
            }
        }

        public string Describe() => "Screen: simulated\r\n";
    }
}
