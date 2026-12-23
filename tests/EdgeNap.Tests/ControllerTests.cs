using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using EdgeNap.Core;
using EdgeNap.Display;
using Xunit;

namespace EdgeNap.Tests
{
    /// <summary>The controller and its worker against a simulated screen, with a clock we move by hand.</summary>
    public abstract class ControllerTestBase : IDisposable
    {
        internal sealed class FakeBlackout : IBlackout
        {
            public event Action? Touched;
            public bool Visible { get; private set; }
            public void Show(ScreenBounds bounds) => Visible = true;
            public void Hide() => Visible = false;
            public void Touch() => Touched?.Invoke();
        }

        private protected readonly DemoTransport screen = new DemoTransport(quietAfterOff: 40, quietAfterOn: 150);
        private protected readonly FakeBlackout blackout = new FakeBlackout();
        private readonly ConcurrentQueue<Action> posted = new ConcurrentQueue<Action>();
        private protected readonly string file = Path.Combine(Path.GetTempPath(), "EdgeNapTests-" + Guid.NewGuid().ToString("N"), "settings.json");
        private protected DateTime now = new DateTime(2026, 1, 5, 12, 0, 0);
        private protected long idle;
        private protected EdgeController controller;

        protected ControllerTestBase() => controller = Create();

        public void Dispose()
        {
            controller.Dispose();
            string folder = Path.GetDirectoryName(file)!;
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private protected EdgeController Create(bool wait = true)
        {
            while (posted.TryDequeue(out _))
            {
            }

            var created = new EdgeController(screen, new SettingsStore(file), blackout, posted.Enqueue, () => idle, () => now);
            created.Start();
            controller = created;
            if (wait) Until(() => created.State == EdgeState.On);
            return created;
        }

        private protected bool IsAbout(int expected, byte code) => Math.Abs(screen[code] - expected) <= 1;

        private protected void Settle() => Pump(() => false, 500);

        private protected void Until(Func<bool> condition) => Assert.True(Pump(condition, 8000), "Timed out, state: " + controller.StatusJson());

        private bool Pump(Func<bool> condition, int milliseconds)
        {
            var time = Stopwatch.StartNew();
            while (time.ElapsedMilliseconds < milliseconds)
            {
                while (posted.TryDequeue(out Action? action)) action();
                if (condition()) return true;
                Thread.Sleep(5);
            }

            return false;
        }
    }

    public sealed class PowerTests : ControllerTestBase
    {
        [Fact]
        public void Standby_turns_the_screen_off_and_on()
        {
            controller.Toggle();
            Until(() => screen[Vcp.Power] != Vcp.PowerOn);
            Assert.Equal(EdgeState.Off, controller.State);
            Assert.False(blackout.Visible);

            controller.Toggle();
            Until(() => controller.State == EdgeState.On);
            Assert.Equal(Vcp.PowerOn, screen[Vcp.Power]);
        }

        [Fact]
        public void Quick_toggles_end_in_the_last_state_asked()
        {
            for (int i = 0; i < 7; i++) controller.Toggle();
            Until(() => screen[Vcp.Power] != Vcp.PowerOn);
            controller.Toggle();
            Until(() => controller.State == EdgeState.On && screen[Vcp.Power] == Vcp.PowerOn);
        }

        [Fact]
        public void Changing_the_way_to_turn_off_while_off_moves_to_the_other_one()
        {
            controller.TurnOff();
            Until(() => screen[Vcp.Power] != Vcp.PowerOn);
            controller.OffMode = OffMode.Blackout;
            Until(() => screen[Vcp.Power] == Vcp.PowerOn && screen[Vcp.Backlight] == 0);
            Assert.True(blackout.Visible);
            Assert.Equal(EdgeState.Off, controller.State);
        }

        [Fact]
        public void A_screen_already_off_at_start_is_shown_as_off()
        {
            controller.TurnOff();
            Until(() => screen[Vcp.Power] != Vcp.PowerOn);
            controller.Dispose();
            controller = Create(wait: false);
            Until(() => controller.State == EdgeState.Off);
            controller.Toggle();
            Until(() => controller.State == EdgeState.On && screen[Vcp.Power] == Vcp.PowerOn);
        }

        [Fact]
        public void Commands_answer_with_the_state()
        {
            string answer = controller.Execute(CommandLine.Parse(new[] { "--backlight", "40" }));
            Assert.Contains("\"backlight\":40", answer);
            Assert.Contains("\"state\":\"on\"", answer);
            answer = controller.Execute(CommandLine.Parse(new[] { "--off" }));
            Assert.Contains("\"state\":\"off\"", answer);
            Assert.Contains("\"reason\":\"manual\"", answer);
        }
    }

    public sealed class BlackoutTests : ControllerTestBase
    {
        [Fact]
        public void Blackout_covers_the_screen_and_a_touch_wakes_it()
        {
            controller.OffMode = OffMode.Blackout;
            controller.TurnOff();
            Until(() => screen[Vcp.Backlight] == 0);
            Assert.True(blackout.Visible);
            Assert.Equal(Vcp.PowerOn, screen[Vcp.Power]);
            Assert.Equal(80, new SettingsStore(file).Load().RestoreBacklight);

            blackout.Touch();
            Until(() => screen[Vcp.Backlight] == 80);
            Assert.False(blackout.Visible);
            Assert.Null(new SettingsStore(file).Load().RestoreBacklight);
        }

        [Fact]
        public void Gives_the_backlight_back_after_a_crash_in_blackout()
        {
            controller.OffMode = OffMode.Blackout;
            controller.TurnOff();
            Until(() => screen[Vcp.Backlight] == 0);

            controller.Dispose();
            controller = Create();
            Until(() => screen[Vcp.Backlight] == 80);
            Assert.Equal(80, controller.Backlight);
        }

        [Fact]
        public void Says_when_the_screen_is_missing_and_when_it_is_back()
        {
            screen.Present = false;
            controller.Refresh();
            Until(() => controller.State == EdgeState.Missing);
            screen.Present = true;
            controller.OnDisplaysChanged();
            Until(() => controller.State == EdgeState.On);
        }
    }

    public sealed class AutomationTests : ControllerTestBase
    {
        [Fact]
        public void Follows_the_lock_only_when_asked()
        {
            controller.OnLockChanged(true);
            Assert.False(controller.IsOff);
            controller.OnLockChanged(false);

            controller.OffWhenLocked = true;
            controller.OnLockChanged(true);
            Assert.Equal(OffReason.Locked, controller.AutomaticReason);
            Until(() => screen[Vcp.Power] != Vcp.PowerOn);
            controller.OnLockChanged(false);
            Until(() => controller.State == EdgeState.On);
        }

        [Fact]
        public void Turns_off_when_idle_and_back_on_with_activity()
        {
            controller.IdleMinutes = 5;
            controller.OffWhenIdle = true;
            idle = 4 * 60_000;
            controller.Tick();
            Assert.False(controller.IsOff);
            idle = 5 * 60_000;
            controller.Tick();
            Assert.True(controller.IsOff);
            Assert.True(controller.WaitsForActivity);
            idle = 20;
            controller.Tick();
            Assert.False(controller.IsOff);
        }

        [Fact]
        public void Night_dims_and_warms_then_gives_the_day_back()
        {
            controller.NightBacklight = 20;
            controller.NightWarmth = 100;
            controller.NightEnabled = true;
            Assert.Equal(80, controller.Backlight);

            now = now.Date.AddHours(22);
            controller.Tick();
            Until(() => screen[Vcp.Backlight] == 20 && screen[Vcp.GainBlue] < 139);
            Assert.Equal(20, controller.Backlight);
            Assert.Equal(151, screen[Vcp.GainRed]);

            now = now.Date.AddHours(31);
            controller.Tick();
            Until(() => screen[Vcp.Backlight] == 80 && IsAbout(139, Vcp.GainBlue) && IsAbout(127, Vcp.GainGreen));
        }

        [Fact]
        public void Night_falling_while_the_screen_is_off_waits_for_it_to_be_on()
        {
            controller.NightBacklight = 20;
            controller.NightEnabled = true;
            controller.TurnOff();
            Until(() => screen[Vcp.Power] != Vcp.PowerOn);
            now = now.Date.AddHours(23);
            controller.Tick();
            Settle();
            Assert.Equal(80, screen[Vcp.Backlight]);
            controller.TurnOn();
            Until(() => screen[Vcp.Backlight] == 20);
        }
    }

    public sealed class RecoveryTests : ControllerTestBase
    {
        [Fact]
        public void Night_levels_left_by_a_crash_do_not_become_the_day_ones()
        {
            controller.NightBacklight = 20;
            controller.NightEnabled = true;
            now = now.Date.AddHours(22);
            controller.Tick();
            Until(() => screen[Vcp.Backlight] == 20 && screen[Vcp.GainBlue] < 139);

            controller.Dispose();
            now = now.Date.AddHours(34);
            controller = Create();
            Until(() => screen[Vcp.Backlight] == 80 && IsAbout(139, Vcp.GainBlue));
        }

        [Fact]
        public void Admits_the_screen_is_on_when_someone_replugs_it()
        {
            controller.TurnOff();
            Until(() => screen[Vcp.Power] != Vcp.PowerOn);
            Settle();
            screen.Force(Vcp.Power, Vcp.PowerOn);
            now = now.AddSeconds(30);
            controller.Tick();
            Until(() => controller.State == EdgeState.On);
        }

        [Fact]
        public void Turns_it_off_again_when_Windows_woke_it_by_waking_up()
        {
            controller.TurnOff();
            Until(() => screen[Vcp.Power] != Vcp.PowerOn);
            Settle();
            screen.Force(Vcp.Power, Vcp.PowerOn);
            now = now.AddSeconds(30);
            controller.OnSystemResumed();
            controller.OnDisplaysChanged();
            Until(() => screen[Vcp.Power] != Vcp.PowerOn);
            Assert.True(controller.IsOff);
        }

        [Fact]
        public void Leaving_gives_the_screen_back_lit_with_the_day_picture()
        {
            controller.NightBacklight = 20;
            controller.NightEnabled = true;
            now = now.Date.AddHours(23);
            controller.Tick();
            Until(() => screen[Vcp.Backlight] == 20);
            controller.TurnOff();
            Until(() => screen[Vcp.Power] != Vcp.PowerOn);

            controller.Release(8000);
            Assert.Equal(Vcp.PowerOn, screen[Vcp.Power]);
            Assert.Equal(80, screen[Vcp.Backlight]);
            Assert.True(IsAbout(139, Vcp.GainBlue));
        }
    }

    public sealed class PictureTests : ControllerTestBase
    {
        [Fact]
        public void Warm_tone_goes_back_to_the_calibration()
        {
            foreach (int warmth in new[] { 30, 100, 55, 0, 80, 0 }) controller.Warmth = warmth;
            Until(() => IsAbout(139, Vcp.GainBlue) && IsAbout(127, Vcp.GainGreen));
            Settle();
            controller.Refresh();
            Settle();
            controller.Warmth = 100;
            Until(() => IsAbout(56, Vcp.GainBlue));
            controller.Warmth = 0;
            Until(() => IsAbout(139, Vcp.GainBlue));
        }

        [Fact]
        public void Warm_tone_does_not_drift_from_night_to_night()
        {
            for (int night = 0; night < 2; night++)
            {
                controller.Warmth = 70;
                Until(() => screen[Vcp.GainBlue] < 100);
                controller.Warmth = 0;
                Until(() => IsAbout(139, Vcp.GainBlue) && IsAbout(127, Vcp.GainGreen));
                Settle();
                now = now.AddSeconds(30);
                controller.Refresh();
                Settle();
            }

            Assert.Equal(151, screen[Vcp.GainRed]);
        }

        [Fact]
        public void Warm_tone_adapts_to_a_firmware_with_a_single_scale()
        {
            screen.GainsInPercent = false;
            controller.Warmth = 100;
            Until(() => screen[Vcp.GainBlue] == 56 && screen[Vcp.GainGreen] == 99);
            controller.Warmth = 0;
            Until(() => screen[Vcp.GainBlue] == 139 && screen[Vcp.GainGreen] == 127);
        }

        [Fact]
        public void A_slider_only_sends_what_the_screen_can_follow()
        {
            int before = screen.Writes;
            for (int level = 79; level >= 10; level--) controller.Backlight = level;
            Until(() => screen[Vcp.Backlight] == 10);
            Settle();
            Assert.Equal(10, controller.Backlight);
            Assert.InRange(screen.Writes - before, 1, 40);
        }

        [Fact]
        public void Follows_a_change_made_in_iCUE()
        {
            screen.Force(Vcp.Backlight, 33);
            now = now.AddSeconds(30);
            controller.Refresh();
            Until(() => controller.Backlight == 33);
        }
    }
}
