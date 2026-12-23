using System;
using System.IO;
using System.Web.Script.Serialization;

namespace EdgeNap.Core
{
    public enum OffMode
    {
        /// <summary>The monitor's own standby: really off, about two seconds to come back, no touch.</summary>
        Standby,

        /// <summary>Backlight at zero under a black window: instant, and a touch wakes it.</summary>
        Blackout,
    }

    public enum NightAction
    {
        Dim,
        TurnOff,
    }

    public sealed class AppSettings
    {
        public const string DefaultHotkey = "Ctrl+Alt+F9";

        public string Language { get; set; } = "auto";
        public OffMode OffMode { get; set; } = OffMode.Standby;

        public bool OffWhenLocked { get; set; }
        public bool OffWhenIdle { get; set; }
        public int IdleMinutes { get; set; } = 15;

        public bool NightEnabled { get; set; }
        public int NightFrom { get; set; } = 22 * 60;
        public int NightTo { get; set; } = 7 * 60;
        public NightAction NightAction { get; set; } = NightAction.Dim;
        public int NightBacklight { get; set; } = 25;
        public int NightWarmth { get; set; } = 60;

        /// <summary>Null until the monitor has been read once.</summary>
        public int? DayBacklight { get; set; }
        public int DayWarmth { get; set; }

        public string Hotkey { get; set; } = DefaultHotkey;
        public bool TouchToSleep { get; set; }

        // What to give back to the monitor. Written to disk before the screen is changed, so that a
        // crash or a power cut never leaves someone with a black or orange screen.
        public int? RestoreBacklight { get; set; }
        public int[]? OriginalGains { get; set; }
        public bool NightApplied { get; set; }

        public void Normalize()
        {
            if (string.IsNullOrWhiteSpace(Language)) Language = "auto";
            Hotkey ??= "";
            IdleMinutes = Clamp(IdleMinutes, 1, 24 * 60);
            NightFrom = Clamp(NightFrom, 0, NightSchedule.MinutesPerDay - 1);
            NightTo = Clamp(NightTo, 0, NightSchedule.MinutesPerDay - 1);
            NightBacklight = Clamp(NightBacklight, 0, 100);
            NightWarmth = Clamp(NightWarmth, 0, 100);
            DayWarmth = Clamp(DayWarmth, 0, 100);
            if (DayBacklight is int day) DayBacklight = Clamp(day, 0, 100);
            if (RestoreBacklight is int restore) RestoreBacklight = Clamp(restore, 0, 100);
            if (OriginalGains != null && OriginalGains.Length != 3) OriginalGains = null;
            if (!Enum.IsDefined(typeof(OffMode), OffMode)) OffMode = OffMode.Standby;
            if (!Enum.IsDefined(typeof(NightAction), NightAction)) NightAction = NightAction.Dim;
        }

        private static int Clamp(int value, int min, int max) => Math.Max(min, Math.Min(max, value));
    }

    /// <summary>Loads and saves the settings. A missing or damaged file gives the defaults.</summary>
    public sealed class SettingsStore
    {
        private readonly string? path;

        /// <param name="path">Null keeps the settings in memory only (demo mode, tests).</param>
        public SettingsStore(string? path) => this.path = path;

        public static string DefaultPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Name, "settings.json");

        public AppSettings Load()
        {
            AppSettings? settings = null;
            try
            {
                if (path != null && File.Exists(path))
                    settings = new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(path));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException
                                      || e is ArgumentException || e is InvalidOperationException)
            {
                // Start again from the defaults rather than refuse to start.
            }

            settings ??= new AppSettings();
            settings.Normalize();
            return settings;
        }

        public void Save(AppSettings settings)
        {
            if (path == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, new JavaScriptSerializer().Serialize(settings));
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // A read-only profile must not stop the screen from being controlled.
            }
        }
    }
}
