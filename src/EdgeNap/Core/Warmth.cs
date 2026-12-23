using System;

namespace EdgeNap.Core
{
    /// <summary>Red, green and blue gains of the panel, as the monitor stores them.</summary>
    public readonly struct RgbGain : IEquatable<RgbGain>
    {
        public RgbGain(int red, int green, int blue)
        {
            Red = red;
            Green = green;
            Blue = blue;
        }

        public int Red { get; }
        public int Green { get; }
        public int Blue { get; }

        public bool Equals(RgbGain other) => Red == other.Red && Green == other.Green && Blue == other.Blue;
        public override bool Equals(object? obj) => obj is RgbGain other && Equals(other);
        public override int GetHashCode() => (Red << 16) ^ (Green << 8) ^ Blue;
        public override string ToString() => $"{Red}/{Green}/{Blue}";
    }

    public static class Warmth
    {
        private const double BlueCut = 0.60;
        private const double GreenCut = 0.22;

        /// <summary>
        /// Warms a picture by lowering blue, and green a little, from the user's own calibration.
        /// Red never moves, so 0 % gives the original gains back exactly.
        /// </summary>
        public static RgbGain Apply(RgbGain original, int percent)
        {
            double amount = Math.Max(0, Math.Min(100, percent)) / 100.0;
            return new RgbGain(
                original.Red,
                (int)Math.Round(original.Green * (1 - GreenCut * amount)),
                (int)Math.Round(original.Blue * (1 - BlueCut * amount)));
        }
    }
}
