using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Input;
using EdgeNap.Core;
using EdgeNap.Display;
using Xunit;

namespace EdgeNap.Tests
{
    public class PowerArbiterTests
    {
        private readonly PowerArbiter arbiter = new PowerArbiter();

        [Fact]
        public void An_automatic_reason_turns_off_then_on_again()
        {
            arbiter.Set(OffReason.Locked, true);
            Assert.True(arbiter.ShouldBeOff);
            arbiter.Set(OffReason.Locked, false);
            Assert.False(arbiter.ShouldBeOff);
        }

        [Fact]
        public void Turning_on_by_hand_beats_the_reasons_of_the_moment()
        {
            arbiter.Set(OffReason.Night, true);
            arbiter.Toggle();
            Assert.False(arbiter.ShouldBeOff);

            // Still night a moment later: do not turn it off again.
            arbiter.Set(OffReason.Night, true);
            Assert.False(arbiter.ShouldBeOff);

            // The next night counts again.
            arbiter.Set(OffReason.Night, false);
            arbiter.Set(OffReason.Night, true);
            Assert.True(arbiter.ShouldBeOff);
        }

        [Fact]
        public void A_silenced_reason_does_not_silence_a_new_one()
        {
            arbiter.Set(OffReason.Night, true);
            arbiter.TurnOn();
            arbiter.Set(OffReason.Locked, true);
            Assert.True(arbiter.ShouldBeOff);
            Assert.Equal(OffReason.Locked, arbiter.Reason);
        }

        [Fact]
        public void Turned_off_by_hand_stays_off_when_the_user_comes_back()
        {
            arbiter.TurnOff();
            arbiter.Set(OffReason.Idle, true);
            arbiter.Set(OffReason.Idle, false);
            Assert.True(arbiter.ShouldBeOff);
        }
    }

    public class NightScheduleTests
    {
        [Theory]
        [InlineData(23, 0, true)]
        [InlineData(0, 0, true)]
        [InlineData(6, 59, true)]
        [InlineData(7, 0, false)]
        [InlineData(12, 0, false)]
        [InlineData(21, 59, false)]
        [InlineData(22, 0, true)]
        public void Crosses_midnight(int hour, int minute, bool expected) =>
            Assert.Equal(expected, NightSchedule.Contains(hour * 60 + minute, 22 * 60, 7 * 60));

        [Fact]
        public void Works_within_a_day_and_never_when_empty()
        {
            Assert.True(NightSchedule.Contains(14 * 60, 13 * 60, 15 * 60));
            Assert.False(NightSchedule.Contains(15 * 60, 13 * 60, 15 * 60));
            Assert.False(NightSchedule.Contains(8 * 60, 8 * 60, 8 * 60));
        }
    }

    public class WarmthTests
    {
        private static readonly RgbGain Original = new RgbGain(151, 127, 139);

        [Fact]
        public void Zero_gives_the_original_back() => Assert.Equal(Original, Warmth.Apply(Original, 0));

        [Fact]
        public void Lowers_blue_most_and_never_red()
        {
            RgbGain warm = Warmth.Apply(Original, 100);
            Assert.Equal(Original.Red, warm.Red);
            Assert.True(warm.Green < Original.Green);
            Assert.True(warm.Blue < warm.Green);
            Assert.Equal(warm, Warmth.Apply(Original, 500));
        }
    }

    public class HoldDetectorTests
    {
        private readonly HoldDetector hold = new HoldDetector(4, 600);

        [Fact]
        public void Fires_once_after_the_delay()
        {
            Assert.False(hold.Update(4, 0));
            Assert.False(hold.Update(4, 599));
            Assert.True(hold.Update(5, 600));
            Assert.False(hold.Update(4, 5000));
        }

        [Fact]
        public void A_tap_or_three_fingers_do_nothing()
        {
            hold.Update(4, 0);
            hold.Update(0, 200);
            Assert.False(hold.Update(4, 700));
            hold.Update(0, 800);
            hold.Update(3, 900);
            Assert.False(hold.Update(3, 9000));
        }

        [Fact]
        public void Every_finger_must_leave_before_it_fires_again()
        {
            hold.Update(4, 0);
            Assert.True(hold.Update(4, 700));
            hold.Update(2, 800);
            hold.Update(4, 900);
            Assert.False(hold.Update(4, 2000));
            hold.Update(0, 2100);
            hold.Update(4, 2200);
            Assert.True(hold.Update(4, 2900));
        }
    }

    public class HotkeyGestureTests
    {
        [Theory]
        [InlineData("Ctrl+Alt+F9")]
        [InlineData("Ctrl+Shift+D")]
        [InlineData("Win+Pause")]
        [InlineData("F13")]
        public void Survives_a_round_trip(string text)
        {
            HotkeyGesture? gesture = HotkeyGesture.Parse(text);
            Assert.NotNull(gesture);
            HotkeyGesture? again = HotkeyGesture.Parse(gesture!.ToString());
            Assert.Equal(gesture.Key, again!.Key);
            Assert.Equal(gesture.Modifiers, again.Modifiers);
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        [InlineData("D")]
        [InlineData("Shift+D")]
        [InlineData("Ctrl+Alt")]
        [InlineData("Ctrl+Nonsense")]
        [InlineData("Ctrl+A+B")]
        public void Refuses_what_would_steal_ordinary_typing(string? text) => Assert.Null(HotkeyGesture.Parse(text));

        [Fact]
        public void Shows_the_key_names_of_the_language() =>
            Assert.Equal("Strg + Alt + Umschalt + F9",
                new HotkeyGesture(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift, Key.F9).ToDisplayString("Strg", "Umschalt"));
    }

    public class CommandLineTests
    {
        [Theory]
        [InlineData("--toggle", CommandKind.Toggle, 0)]
        [InlineData("/off", CommandKind.Off, 0)]
        [InlineData("--backlight 40", CommandKind.Backlight, 40)]
        [InlineData("--warmth 0", CommandKind.Warmth, 0)]
        public void Reads_a_command_and_the_message_made_from_it(string text, CommandKind kind, int value)
        {
            CommandLine first = CommandLine.Parse(text.Split(' '));
            CommandLine second = CommandLine.Parse(first.ToMessage().Split(' '));
            foreach (CommandLine command in new[] { first, second })
            {
                Assert.Null(command.Error);
                Assert.Equal(kind, command.Kind);
                Assert.Equal(value, command.Value);
            }
        }

        [Theory]
        [InlineData("--backlight")]
        [InlineData("--backlight 101")]
        [InlineData("--backlight -5")]
        [InlineData("--backlight abc")]
        [InlineData("--explode")]
        public void Explains_what_is_wrong(string text) => Assert.NotNull(CommandLine.Parse(text.Split(' ')).Error);
    }

    public class SettingsStoreTests : IDisposable
    {
        private readonly string folder = Path.Combine(Path.GetTempPath(), "EdgeNapTests-" + Guid.NewGuid().ToString("N"));

        private string FilePath => Path.Combine(folder, "settings.json");

        public void Dispose()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        [Fact]
        public void Keeps_everything()
        {
            var store = new SettingsStore(FilePath);
            AppSettings settings = store.Load();
            settings.OffMode = OffMode.Blackout;
            settings.NightAction = NightAction.TurnOff;
            settings.DayBacklight = 73;
            settings.OriginalGains = new[] { 1, 2, 3 };
            settings.Hotkey = "";
            store.Save(settings);
            store.Save(settings);

            AppSettings again = new SettingsStore(FilePath).Load();
            Assert.Equal(OffMode.Blackout, again.OffMode);
            Assert.Equal(NightAction.TurnOff, again.NightAction);
            Assert.Equal(73, again.DayBacklight);
            Assert.Equal(new[] { 1, 2, 3 }, again.OriginalGains);
            Assert.Equal("", again.Hotkey);
            Assert.Null(again.RestoreBacklight);
        }

        [Theory]
        [InlineData("")]
        [InlineData("not json")]
        [InlineData("{\"IdleMinutes\":-3,\"NightBacklight\":900,\"OffMode\":42,\"OriginalGains\":[1]}")]
        public void A_damaged_file_gives_usable_settings(string content)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(FilePath, content);
            AppSettings settings = new SettingsStore(FilePath).Load();
            Assert.InRange(settings.IdleMinutes, 1, 1440);
            Assert.InRange(settings.NightBacklight, 0, 100);
            Assert.Equal(OffMode.Standby, settings.OffMode);
            Assert.Null(settings.OriginalGains);
        }
    }

    public class LanguageTests
    {
        private static readonly Regex Placeholder = new Regex(@"\{\d+\}");

        [Fact]
        public void Every_language_has_every_text_with_the_same_placeholders()
        {
            var english = L10n.Current.Table("en");
            foreach (LanguageInfo language in L10n.Current.Languages)
            {
                var table = L10n.Current.Table(language.Code);
                Assert.Equal(english.Keys.OrderBy(k => k), table.Keys.OrderBy(k => k));
                foreach (string key in english.Keys)
                {
                    Assert.False(string.IsNullOrWhiteSpace(table[key]), $"{language.Code}: {key} is empty");
                    Assert.True(Marks(english[key]) == Marks(table[key]), $"{language.Code}: {key} has other placeholders");
                }
            }
        }

        [Theory]
        [InlineData("fr-CA", "fr")]
        [InlineData("pt-PT", "pt-BR")]
        [InlineData("zh-CN", "zh-Hans")]
        [InlineData("de-AT", "de")]
        [InlineData("ja-JP", "ja")]
        [InlineData("fr-FR", "fr")]
        [InlineData("en-GB", "en")]
        [InlineData("zh-SG", "zh-Hans")]
        [InlineData("zh-TW", "en")]
        [InlineData("sv-SE", "en")]
        [InlineData("ru-RU", "en")]
        [InlineData("", "en")]
        public void Finds_the_closest_language(string culture, string expected) =>
            Assert.Equal(expected, L10n.Resolve(new CultureInfo(culture), L10n.Current.Languages.Select(l => l.Code)));

        [Theory]
        [InlineData("ru-RU", "en", "Settings")]
        [InlineData("fr-FR", "fr", "Paramètres")]
        public void Starts_in_the_language_of_Windows_or_in_English(string windows, string code, string settings)
        {
            CultureInfo before = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentUICulture = new CultureInfo(windows);
                L10n.Current.Use(new AppSettings().Language);
                Assert.Equal(code, L10n.Current.Code);
                Assert.Equal(settings, L10n.Current["action.settings"]);
            }
            finally
            {
                CultureInfo.CurrentUICulture = before;
                L10n.Current.Use("en");
            }
        }

        private static string Marks(string text) =>
            string.Join(",", Placeholder.Matches(text).Cast<Match>().Select(m => m.Value).OrderBy(v => v));
    }

    public class GainScaleTests
    {
        /// <summary>Written and read back on a real XENEON EDGE.</summary>
        [Theory]
        [InlineData(0, 0)]
        [InlineData(1, 2)]
        [InlineData(10, 25)]
        [InlineData(50, 127)]
        [InlineData(54, 137)]
        [InlineData(55, 140)]
        [InlineData(59, 150)]
        [InlineData(75, 191)]
        [InlineData(99, 252)]
        [InlineData(100, 255)]
        [InlineData(120, 255)]
        public void Matches_the_real_screen(int written, int read) => Assert.Equal(read, Vcp.PercentToGain(written));

        [Fact]
        public void Every_gain_comes_back_within_one_step_and_then_stays()
        {
            for (int value = 0; value <= 255; value++)
            {
                int first = Vcp.PercentToGain(Vcp.GainToPercent(value));
                Assert.InRange(first - value, -1, 1);
                Assert.Equal(first, Vcp.PercentToGain(Vcp.GainToPercent(first)));
            }
        }
    }

    public class EdidTests
    {
        [Fact]
        public void Reads_the_monitor_name()
        {
            var edid = new byte[128];
            edid[72 + 3] = 0xFC;
            byte[] name = System.Text.Encoding.ASCII.GetBytes("XENEON EDGE\n ");
            Array.Copy(name, 0, edid, 72 + 5, name.Length);
            Assert.Equal("XENEON EDGE", DdcTransport.ParseEdidName(edid));
            Assert.Equal("", DdcTransport.ParseEdidName(new byte[10]));
        }
    }
}
