using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using EdgeNap.Shell;
using Microsoft.Win32;

namespace EdgeNap.UI
{
    /// <summary>Follows the Windows theme: dark or light, accent color, transparency, high contrast.</summary>
    internal static class Theme
    {
        private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string AccentKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";
        private const int Windows11 = 22000;
        private const int Windows11Backdrops = 22621;

        public static bool IsDark { get; private set; } = true;

        /// <summary>The taskbar has its own light or dark setting, apart from the one of the apps.</summary>
        public static bool IsTaskbarLight => Read("SystemUsesLightTheme", 0) == 1 && !SystemParameters.HighContrast;

        /// <summary>For the screenshots: dark or light whatever Windows says.</summary>
        public static bool? Forced { get; set; }

        private static bool HasBackdrop =>
            Environment.OSVersion.Version.Build >= Windows11Backdrops
            && Read("EnableTransparency", 1) == 1
            && !SystemParameters.HighContrast
            && Forced == null;

        public static void Apply(ResourceDictionary resources)
        {
            IsDark = Forced ?? Read("AppsUseLightTheme", 0) == 0;
            foreach (KeyValuePair<string, Color> entry in SystemParameters.HighContrast ? HighContrast() : Palette(IsDark))
            {
                var brush = new SolidColorBrush(entry.Value);
                brush.Freeze();
                resources[entry.Key] = brush;
            }
        }

        /// <summary>Dark title bar, rounded corners and the Mica or acrylic material when Windows has them.</summary>
        public static void Dress(Window window, bool isFlyout)
        {
            IntPtr handle = new WindowInteropHelper(window).EnsureHandle();
            int dark = IsDark && !SystemParameters.HighContrast ? 1 : 0;
            NativeMethods.DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));

            if (isFlyout && Environment.OSVersion.Version.Build >= Windows11)
            {
                int round = 2;
                NativeMethods.DwmSetWindowAttribute(handle, 33, ref round, sizeof(int));
            }

            bool backdrop = HasBackdrop;
            if (Environment.OSVersion.Version.Build >= Windows11Backdrops)
            {
                int material = backdrop ? (isFlyout ? 3 : 2) : 1;
                NativeMethods.DwmSetWindowAttribute(handle, 38, ref material, sizeof(int));
            }

            if (backdrop)
            {
                var margins = new NativeMethods.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                NativeMethods.DwmExtendFrameIntoClientArea(handle, ref margins);
                HwndSource.FromHwnd(handle)!.CompositionTarget.BackgroundColor = Colors.Transparent;
                window.Background = Brushes.Transparent;
            }
            else window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, isFlyout ? "PopupBackground" : "WindowBackground");
        }

        private static Dictionary<string, Color> Palette(bool dark)
        {
            Color accent = Accent(dark);
            // Whichever is easier to read: both contrasts are equal at a luminance of 0.18.
            Color onAccent = Luminance(accent) > 0.18 ? Colors.Black : Colors.White;
            return new Dictionary<string, Color>
            {
                ["TextPrimary"] = dark ? Rgb(0xFFFFFFFF) : Rgb(0xE4000000),
                ["TextSecondary"] = dark ? Rgb(0xC5FFFFFF) : Rgb(0x9E000000),
                ["TextDisabled"] = dark ? Rgb(0x5DFFFFFF) : Rgb(0x5C000000),
                ["WindowBackground"] = dark ? Rgb(0xFF202020) : Rgb(0xFFF3F3F3),
                ["PopupBackground"] = dark ? Rgb(0xFF2C2C2C) : Rgb(0xFFF9F9F9),
                ["PopupBorder"] = dark ? Rgb(0x33000000) : Rgb(0x1F000000),
                ["CardBackground"] = dark ? Rgb(0x0DFFFFFF) : Rgb(0xB3FFFFFF),
                ["CardBorder"] = dark ? Rgb(0x19000000) : Rgb(0x0F000000),
                ["ControlBackground"] = dark ? Rgb(0x0FFFFFFF) : Rgb(0xB3FFFFFF),
                ["ControlHover"] = dark ? Rgb(0x18FFFFFF) : Rgb(0x80F0F0F0),
                ["ControlPressed"] = dark ? Rgb(0x08FFFFFF) : Rgb(0x4DE8E8E8),
                ["ControlBorder"] = dark ? Rgb(0x18FFFFFF) : Rgb(0x24000000),
                ["SubtleHover"] = dark ? Rgb(0x0FFFFFFF) : Rgb(0x0A000000),
                ["StrongBorder"] = dark ? Rgb(0x8BFFFFFF) : Rgb(0x9C000000),
                ["Divider"] = dark ? Rgb(0x15FFFFFF) : Rgb(0x0F000000),
                ["SliderThumb"] = dark ? Rgb(0xFF454545) : Rgb(0xFFFFFFFF),
                ["Accent"] = accent,
                ["AccentHover"] = Color.FromArgb(0xE6, accent.R, accent.G, accent.B),
                ["AccentPressed"] = Color.FromArgb(0xCC, accent.R, accent.G, accent.B),
                ["OnAccent"] = onAccent,
                ["Warning"] = dark ? Rgb(0xFFFCE100) : Rgb(0xFF9D5D00),
            };
        }

        private static Dictionary<string, Color> HighContrast() => new Dictionary<string, Color>
        {
            ["TextPrimary"] = SystemColors.WindowTextColor,
            ["TextSecondary"] = SystemColors.WindowTextColor,
            ["TextDisabled"] = SystemColors.GrayTextColor,
            ["WindowBackground"] = SystemColors.WindowColor,
            ["PopupBackground"] = SystemColors.WindowColor,
            ["PopupBorder"] = SystemColors.WindowTextColor,
            ["CardBackground"] = SystemColors.WindowColor,
            ["CardBorder"] = SystemColors.WindowTextColor,
            ["ControlBackground"] = SystemColors.WindowColor,
            ["ControlHover"] = SystemColors.WindowColor,
            ["ControlPressed"] = SystemColors.WindowColor,
            ["ControlBorder"] = SystemColors.WindowTextColor,
            ["SubtleHover"] = SystemColors.WindowColor,
            ["StrongBorder"] = SystemColors.WindowTextColor,
            ["Divider"] = SystemColors.WindowTextColor,
            ["SliderThumb"] = SystemColors.WindowColor,
            ["Accent"] = SystemColors.HighlightColor,
            ["AccentHover"] = SystemColors.HighlightColor,
            ["AccentPressed"] = SystemColors.HighlightColor,
            ["OnAccent"] = SystemColors.HighlightTextColor,
            ["Warning"] = SystemColors.WindowTextColor,
        };

        /// <summary>The shade of the user's accent color that Windows itself uses on this theme.</summary>
        private static Color Accent(bool dark)
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(AccentKey);
            if (Forced == null && key?.GetValue("AccentPalette") is byte[] palette && palette.Length >= 32)
            {
                int shade = (dark ? 1 : 4) * 4;
                return Color.FromRgb(palette[shade], palette[shade + 1], palette[shade + 2]);
            }

            return dark ? Rgb(0xFF60CDFF) : Rgb(0xFF005FB8);
        }

        private static double Luminance(Color color) => 0.2126 * color.ScR + 0.7152 * color.ScG + 0.0722 * color.ScB;

        private static Color Rgb(uint argb) =>
            Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

        private static int Read(string name, int fallback)
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue(name) is int value ? value : fallback;
        }
    }
}
