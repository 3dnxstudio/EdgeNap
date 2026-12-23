using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Web.Script.Serialization;
using EdgeNap.Core;
using EdgeNap.Display;

namespace EdgeNap
{
    internal enum EdgeState
    {
        /// <summary>First contact, nothing known yet.</summary>
        Searching,

        /// <summary>Windows does not see the screen.</summary>
        Missing,

        /// <summary>Windows sees it but it does not answer DDC/CI.</summary>
        Silent,
        On,
        Off,
        WakingUp,
    }

    /// <summary>The black window that covers the screen in <see cref="OffMode.Blackout"/>.</summary>
    internal interface IBlackout
    {
        event Action? Touched;
        void Show(ScreenBounds bounds);
        void Hide();
    }

    /// <summary>
    /// Ties everything together: what the user wants, what the automations want, and what the screen
    /// really does. Lives on the UI thread; the windows bind to it.
    /// </summary>
    internal sealed class EdgeController : INotifyPropertyChanged, IDisposable
    {
        /// <summary>After an order, what the screen reports is not trusted for this long.</summary>
        private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan PollWhileOff = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan SystemWakeWindow = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan EditGrace = TimeSpan.FromSeconds(1.5);

        private readonly IEdgeTransport transport;
        private readonly SettingsStore store;
        private readonly IBlackout blackout;
        private readonly Func<long> idleMilliseconds;
        private readonly Func<DateTime> clock;
        private readonly EdgeWorker worker;
        private readonly PowerArbiter arbiter = new PowerArbiter();

        private EdgeSnapshot? snapshot;
        private bool firstRead;
        private bool locked;
        private bool nightNow;
        private bool appliedOff;
        private OffMode appliedMode;
        private bool changedWhileOff;
        private int? contrastWhileOff;
        private bool saveNeeded;
        private RgbGain? originalGains;
        private DateTime offSince;
        private DateTime lastOrder = DateTime.MinValue;
        private DateTime lastPoll = DateTime.MinValue;
        private DateTime lastEdit = DateTime.MinValue;
        private DateTime lastSystemWake = DateTime.MinValue;

        /// <param name="post">Runs an action on the UI thread.</param>
        public EdgeController(IEdgeTransport transport, SettingsStore store, IBlackout blackout,
            Action<Action> post, Func<long> idleMilliseconds, Func<DateTime> clock)
        {
            this.transport = transport;
            this.store = store;
            this.blackout = blackout;
            this.idleMilliseconds = idleMilliseconds;
            this.clock = clock;
            Settings = store.Load();
            blackout.Touched += TurnOn;
            worker = new EdgeWorker(transport);
            worker.Published += s => post(() => OnSnapshot(s));
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public AppSettings Settings { get; }

        // ---------------------------------------------------------------- state shown to the user

        public EdgeState State
        {
            get
            {
                if (snapshot == null) return EdgeState.Searching;
                if (!snapshot.Present && !snapshot.Changing) return EdgeState.Missing;
                if (appliedOff) return EdgeState.Off;
                if (snapshot.Changing) return EdgeState.WakingUp;
                return snapshot.Responding ? EdgeState.On : EdgeState.Silent;
            }
        }

        public bool IsOff => appliedOff;
        public bool IsReachable => State != EdgeState.Missing && State != EdgeState.Silent && State != EdgeState.Searching;
        public bool CanAdjust => State == EdgeState.On;
        public OffReason? AutomaticReason => arbiter.ManualOff ? null : arbiter.Reason;
        public DateTime OffSince => offSince;
        public bool NightDimming => nightNow && Settings.NightAction == NightAction.Dim;

        /// <summary>True when the quick timer is needed to notice at once that the user is back.</summary>
        public bool WaitsForActivity => arbiter.Has(OffReason.Idle);

        public int Backlight
        {
            get => NightDimming ? Settings.NightBacklight : Settings.DayBacklight ?? Known(Vcp.Backlight, 50);
            set
            {
                if (value == Backlight) return;
                if (NightDimming) Settings.NightBacklight = value;
                else Settings.DayBacklight = value;
                Edited();
                SendBacklight();
                Changed();
            }
        }

        public int Warmth
        {
            get => NightDimming ? Settings.NightWarmth : Settings.DayWarmth;
            set
            {
                if (value == Warmth) return;
                if (NightDimming) Settings.NightWarmth = value;
                else Settings.DayWarmth = value;
                Edited();
                SendWarmth();
                Changed();
            }
        }

        public int Contrast
        {
            get => contrastWhileOff ?? Known(Vcp.Contrast, 50);
            set
            {
                if (value == Contrast) return;
                Edited();
                if (appliedOff) contrastWhileOff = value;
                else Send(Vcp.Contrast, value);
                Changed();
            }
        }

        public int Sharpness
        {
            get => Known(Vcp.Sharpness, 2);
            set
            {
                if (value == Sharpness) return;
                Edited();
                Send(Vcp.Sharpness, value);
                Changed();
            }
        }

        public int SharpnessMaximum =>
            snapshot != null && snapshot.Values.TryGetValue(Vcp.Sharpness, out VcpValue v) && v.Maximum > 0 ? v.Maximum : 4;

        // ---------------------------------------------------------------- options

        public OffMode OffMode
        {
            get => Settings.OffMode;
            set => Option(() => Settings.OffMode = value);
        }

        public bool OffWhenLocked
        {
            get => Settings.OffWhenLocked;
            set => Option(() => Settings.OffWhenLocked = value);
        }

        public bool OffWhenIdle
        {
            get => Settings.OffWhenIdle;
            set => Option(() => Settings.OffWhenIdle = value);
        }

        public int IdleMinutes
        {
            get => Settings.IdleMinutes;
            set => Option(() => Settings.IdleMinutes = value);
        }

        public bool NightEnabled
        {
            get => Settings.NightEnabled;
            set => Option(() => Settings.NightEnabled = value);
        }

        public int NightFrom
        {
            get => Settings.NightFrom;
            set => Option(() => Settings.NightFrom = value);
        }

        public int NightTo
        {
            get => Settings.NightTo;
            set => Option(() => Settings.NightTo = value);
        }

        public NightAction NightAction
        {
            get => Settings.NightAction;
            set => Option(() => Settings.NightAction = value);
        }

        public int NightBacklight
        {
            get => Settings.NightBacklight;
            set
            {
                if (value == Settings.NightBacklight) return;
                Settings.NightBacklight = value;
                Edited();
                if (NightDimming) SendBacklight();
                Changed();
            }
        }

        public int NightWarmth
        {
            get => Settings.NightWarmth;
            set
            {
                if (value == Settings.NightWarmth) return;
                Settings.NightWarmth = value;
                Edited();
                if (NightDimming) SendWarmth();
                Changed();
            }
        }

        // ---------------------------------------------------------------- actions

        public void Start()
        {
            if (Settings.RestoreBacklight is int backlight)
            {
                // The app was killed while the screen was blacked out.
                worker.SetValue(Vcp.Backlight, backlight);
                Settings.RestoreBacklight = null;
            }

            Tick();
            worker.Refresh();
        }

        public void TurnOn()
        {
            arbiter.TurnOn();
            Evaluate();
        }

        public void TurnOff()
        {
            arbiter.TurnOff();
            Evaluate();
        }

        public void Toggle()
        {
            arbiter.Toggle();
            Evaluate();
        }

        public void Refresh() => worker.Refresh();

        /// <summary>The settings were changed directly: write them at the next tick.</summary>
        public void SaveSoon() => saveNeeded = true;

        /// <summary>Call every second or two: follows the clock and the user's activity.</summary>
        public void Tick()
        {
            DateTime now = clock();

            bool night = Settings.NightEnabled
                         && NightSchedule.Contains(now.Hour * 60 + now.Minute, Settings.NightFrom, Settings.NightTo);
            bool wasDimming = NightDimming;
            nightNow = night;
            arbiter.Set(OffReason.Night, night && Settings.NightAction == NightAction.TurnOff);
            arbiter.Set(OffReason.Locked, locked && Settings.OffWhenLocked);
            arbiter.Set(OffReason.Idle, Settings.OffWhenIdle && idleMilliseconds() >= Settings.IdleMinutes * 60_000L);
            if (NightDimming != wasDimming && firstRead) SendProfile();

            Evaluate();

            if (appliedOff && appliedMode == OffMode.Standby
                && now - lastPoll > PollWhileOff && now - lastOrder > SettleTime)
            {
                lastPoll = now;
                worker.Refresh();
            }

            if (saveNeeded) Save();
        }

        public void OnLockChanged(bool isLocked)
        {
            locked = isLocked;
            Tick();
        }

        /// <summary>The PC or its displays just woke up, which may have lit the screen again.</summary>
        public void OnSystemResumed() => lastSystemWake = clock();

        /// <summary>Screens were added, removed or moved. Call once things have settled.</summary>
        public void OnDisplaysChanged()
        {
            if (appliedOff && appliedMode == OffMode.Blackout && transport.Locate() is ScreenBounds bounds)
                blackout.Show(bounds);
            worker.Refresh();
        }

        /// <summary>Gives the screen back lit and with the user's own picture. Used before leaving.</summary>
        public void Release(int waitMilliseconds)
        {
            nightNow = false;
            foreach (OffReason reason in Enum.GetValues(typeof(OffReason))) arbiter.Set(reason, false);
            arbiter.TurnOn();
            Evaluate();
            if (Settings.NightApplied) SendProfile();
            Save();
            worker.WaitIdle(waitMilliseconds);
        }

        public void Dispose()
        {
            blackout.Touched -= TurnOn;
            worker.Dispose();
        }

        /// <summary>Runs a command that came from the command line, and answers with the state.</summary>
        public string Execute(CommandLine command)
        {
            switch (command.Kind)
            {
                case CommandKind.On: TurnOn(); break;
                case CommandKind.Off: TurnOff(); break;
                case CommandKind.Toggle: Toggle(); break;
                case CommandKind.Backlight: Backlight = command.Value; break;
                case CommandKind.Contrast: Contrast = command.Value; break;
                case CommandKind.Warmth: Warmth = command.Value; break;
            }

            return StatusJson();
        }

        public string StatusJson() => new JavaScriptSerializer().Serialize(new Dictionary<string, object?>
        {
            ["state"] = State.ToString().ToLowerInvariant(),
            ["reason"] = !appliedOff ? null : AutomaticReason?.ToString().ToLowerInvariant() ?? "manual",
            ["backlight"] = Backlight,
            ["contrast"] = Contrast,
            ["warmth"] = Warmth,
            ["night"] = nightNow,
        });

        /// <summary>Text for bug reports. Slow: call it away from the UI thread.</summary>
        public string Diagnostics()
        {
            var lines = new List<string>
            {
                $"{AppInfo.Name} {AppInfo.Version}, Windows {Environment.OSVersion.Version}",
                transport.Describe().TrimEnd(),
                "State: " + StatusJson(),
            };
            if (snapshot != null)
                foreach (KeyValuePair<byte, VcpValue> value in snapshot.Values)
                    lines.Add($"VCP {value.Key:X2}: {value.Value.Current} / {value.Value.Maximum}");
            return string.Join(Environment.NewLine, lines);
        }

        // ---------------------------------------------------------------- inside

        private void Evaluate()
        {
            bool off = arbiter.ShouldBeOff;
            if (off && appliedOff && appliedMode != Settings.OffMode) Wake();
            if (off != appliedOff)
            {
                if (off) Sleep();
                else Wake();
            }

            Changed();
        }

        private void Sleep()
        {
            appliedOff = true;
            appliedMode = Settings.OffMode;
            offSince = lastOrder = clock();

            if (appliedMode == OffMode.Standby)
            {
                worker.SetPower(PowerState.Standby);
                return;
            }

            Settings.RestoreBacklight = Backlight;
            Save();
            if (transport.Locate() is ScreenBounds bounds) blackout.Show(bounds);
            worker.SetValue(Vcp.Backlight, 0);
        }

        private void Wake()
        {
            appliedOff = false;
            lastOrder = clock();
            blackout.Hide();

            if (appliedMode == OffMode.Standby || snapshot?.Power == PowerState.Standby)
                worker.SetPower(PowerState.On);

            if (Settings.RestoreBacklight != null)
            {
                Settings.RestoreBacklight = null;
                worker.SetValue(Vcp.Backlight, Backlight);
                Save();
            }

            if (contrastWhileOff is int contrast) worker.SetValue(Vcp.Contrast, contrast);
            contrastWhileOff = null;
            if (changedWhileOff) SendProfile();
            changedWhileOff = false;
        }

        private void OnSnapshot(EdgeSnapshot latest)
        {
            snapshot = latest;
            if (latest.IsRefresh)
            {
                DateTime now = clock();
                if (!firstRead) FirstRead(latest);
                else if (appliedOff) CheckStillOff(latest, now);
                else if (latest.Power == PowerState.On && now - lastEdit > EditGrace) Adopt(latest);
            }

            Changed();
        }

        private void FirstRead(EdgeSnapshot latest)
        {
            firstRead = true;
            RememberGains(latest);

            if (latest.Power == PowerState.Standby && !appliedOff)
            {
                // Already off when the app starts: say so instead of lighting it up.
                arbiter.TurnOff();
                appliedOff = true;
                appliedMode = OffMode.Standby;
                offSince = lastOrder = clock();
            }

            bool leftFromNight = Settings.NightApplied;
            if (!leftFromNight && !appliedOff) Settings.DayBacklight = Known(Vcp.Backlight, 50);
            Settings.DayBacklight ??= Known(Vcp.Backlight, 50);
            if (leftFromNight || NightDimming) SendProfile();
            else SendWarmth();
        }

        /// <summary>Someone else turned the screen on: Windows waking up, or a person at the cable.</summary>
        private void CheckStillOff(EdgeSnapshot latest, DateTime now)
        {
            if (appliedMode != OffMode.Standby || latest.Power != PowerState.On || now - lastOrder <= SettleTime) return;

            if (now - lastSystemWake < SystemWakeWindow)
            {
                lastOrder = now;
                worker.SetPower(PowerState.Standby);
                return;
            }

            arbiter.TurnOn();
            appliedOff = false;
        }

        /// <summary>The picture was changed elsewhere, in iCUE for instance: follow it.</summary>
        private void Adopt(EdgeSnapshot latest)
        {
            RememberGains(latest);
            int backlight = Known(Vcp.Backlight, Backlight);
            if (backlight == Backlight) return;
            if (NightDimming) Settings.NightBacklight = backlight;
            else Settings.DayBacklight = backlight;
            saveNeeded = true;
        }

        private void RememberGains(EdgeSnapshot latest)
        {
            if (Settings.OriginalGains != null) return;
            if (latest.Values.TryGetValue(Vcp.GainRed, out VcpValue red)
                && latest.Values.TryGetValue(Vcp.GainGreen, out VcpValue green)
                && latest.Values.TryGetValue(Vcp.GainBlue, out VcpValue blue))
                originalGains = new RgbGain(red.Current, green.Current, blue.Current);
        }

        private void SendProfile()
        {
            SendBacklight();
            SendWarmth();
            if (appliedOff || Settings.NightApplied == NightDimming) return;
            Settings.NightApplied = NightDimming;
            Save();
        }

        private void SendBacklight()
        {
            if (!appliedOff)
            {
                worker.SetValue(Vcp.Backlight, Backlight);
                return;
            }

            if (Settings.RestoreBacklight == null) changedWhileOff = true;
            else Settings.RestoreBacklight = Backlight;
        }

        private void SendWarmth()
        {
            if (appliedOff)
            {
                changedWhileOff = true;
                return;
            }

            int[]? saved = Settings.OriginalGains;
            if (saved == null && Warmth == 0) return;

            RgbGain original;
            if (saved != null) original = new RgbGain(saved[0], saved[1], saved[2]);
            else if (originalGains != null) original = originalGains.Value;
            else return;

            if (saved == null)
            {
                Settings.OriginalGains = new[] { original.Red, original.Green, original.Blue };
                Save();
            }

            RgbGain wanted = Core.Warmth.Apply(original, Warmth);
            worker.SetValue(Vcp.GainGreen, wanted.Green);
            worker.SetValue(Vcp.GainBlue, wanted.Blue);

            if (Warmth == 0)
            {
                originalGains = original;
                Settings.OriginalGains = null;
                saveNeeded = true;
            }
        }

        private void Send(byte code, int value)
        {
            overrides[code] = value;
            worker.SetValue(code, value);
        }

        /// <summary>Values sent but not yet confirmed, so that sliders do not jump back meanwhile.</summary>
        private readonly Dictionary<byte, int> overrides = new Dictionary<byte, int>();

        private int Known(byte code, int fallback)
        {
            if (snapshot != null && snapshot.Values.TryGetValue(code, out VcpValue value))
            {
                if (overrides.TryGetValue(code, out int sent))
                {
                    if (sent != value.Current && clock() - lastEdit < EditGrace) return sent;
                    overrides.Remove(code);
                }

                return value.Current;
            }

            return overrides.TryGetValue(code, out int pending) ? pending : fallback;
        }

        private void Edited()
        {
            lastEdit = clock();
            saveNeeded = true;
        }

        private void Option(Action change)
        {
            change();
            saveNeeded = true;
            Tick();
        }

        private void Save()
        {
            saveNeeded = false;
            store.Save(Settings);
        }

        private void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }
}
