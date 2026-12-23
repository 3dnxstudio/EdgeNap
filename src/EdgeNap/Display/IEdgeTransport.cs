using System;

namespace EdgeNap.Display
{
    /// <summary>MCCS "VCP" codes the XENEON EDGE answers to over DDC/CI.</summary>
    internal static class Vcp
    {
        public const byte Backlight = 0x10;
        public const byte Contrast = 0x12;
        public const byte GainRed = 0x16;
        public const byte GainGreen = 0x18;
        public const byte GainBlue = 0x1A;
        public const byte Sharpness = 0x87;
        public const byte Power = 0xD6;

        public const int PowerOn = 1;

        /// <summary>
        /// Standby. The monitor keeps answering DDC/CI in this state, which is what makes waking it
        /// possible. It also offers 5 (hard off), left alone on purpose: some monitors stop listening.
        /// </summary>
        public const int PowerStandby = 4;

        public static readonly byte[] Readable =
            { Power, Backlight, Contrast, Sharpness, GainRed, GainGreen, GainBlue };

        public static bool IsGain(byte code) => code == GainRed || code == GainGreen || code == GainBlue;

        /// <summary>
        /// The screen reads its color gains back from 0 to 255 but expects them from 0 to 100: writing
        /// 50 reads 127, and writing 127 is taken as the maximum. Gives the percentage that reads back
        /// closest to the value wanted; the error is one step at most on the 0-255 scale.
        /// </summary>
        public static int GainToPercent(int value)
        {
            int low = Math.Max(0, Math.Min(100, value * 100 / 255));
            int high = Math.Min(100, low + 1);
            return Math.Abs(PercentToGain(high) - value) < Math.Abs(PercentToGain(low) - value) ? high : low;
        }

        public static int PercentToGain(int percent) => Math.Min(100, percent) * 255 / 100;
    }

    internal readonly struct VcpValue
    {
        public VcpValue(int current, int maximum)
        {
            Current = current;
            Maximum = maximum;
        }

        public int Current { get; }
        public int Maximum { get; }
    }

    /// <summary>Where the screen sits on the desktop, in physical pixels.</summary>
    internal readonly struct ScreenBounds
    {
        public ScreenBounds(int left, int top, int width, int height)
        {
            Left = left;
            Top = top;
            Width = width;
            Height = height;
        }

        public int Left { get; }
        public int Top { get; }
        public int Width { get; }
        public int Height { get; }
    }

    /// <summary>One attempt at talking to the screen. Any call may fail: the caller retries.</summary>
    internal interface IEdgeTransport
    {
        ScreenBounds? Locate();
        bool TryGet(byte code, out VcpValue value);
        bool TrySet(byte code, int value);

        /// <summary>Text for bug reports. Holds nothing about the user.</summary>
        string Describe();
    }
}
