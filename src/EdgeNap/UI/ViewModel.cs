using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using EdgeNap.Core;
using EdgeNap.Shell;

namespace EdgeNap.UI
{
    /// <summary>A value and the text that stands for it in a list.</summary>
    public sealed class Choice
    {
        public Choice(object value, string text)
        {
            Value = value;
            Text = text;
        }

        public object Value { get; }
        public string Text { get; }
        public override string ToString() => Text;
    }

    /// <summary>What the two windows show: the state of the controller, put into words.</summary>
    internal sealed class ViewModel : INotifyPropertyChanged
    {
        private static readonly int[] IdleSteps = { 1, 2, 5, 10, 15, 20, 30, 45, 60, 120, 180 };

        private readonly Func<HotkeyGesture?, bool> registerHotkey;
        private readonly bool demo;
        private bool demoAutostart = true;

        public ViewModel(EdgeController controller, Func<HotkeyGesture?, bool> registerHotkey, Action touchOptionChanged, bool demo)
        {
            C = controller;
            this.registerHotkey = registerHotkey;
            this.demo = demo;
            TouchOptionChanged = touchOptionChanged;
            Hotkey = HotkeyGesture.Parse(controller.Settings.Hotkey);
            HotkeyRefused = !registerHotkey(Hotkey);
            controller.PropertyChanged += (_, _) => Changed();
            L10n.Current.PropertyChanged += (_, _) => Changed(everything: true);
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private Action TouchOptionChanged { get; }

        /// <summary>The controller, for the bindings.</summary>
        public EdgeController C { get; }

        private static string T(string key) => L10n.Current[key];

        // ---------------------------------------------------------------- state

        public bool IsLit => C.State == EdgeState.On || C.State == EdgeState.WakingUp;

        public bool HasScreen => C.IsReachable;
        public bool HasProblem => C.State == EdgeState.Missing || C.State == EdgeState.Silent;

        public string StatusText
        {
            get
            {
                switch (C.State)
                {
                    case EdgeState.Searching: return T("status.searching");
                    case EdgeState.Missing: return T("status.missing");
                    case EdgeState.Silent: return T("status.silent");
                    case EdgeState.WakingUp: return T("status.waking");
                    case EdgeState.On:
                        return C.NightDimming ? L10n.Current.Format("status.night", Time(C.Settings.NightTo)) : T("status.on");
                    default:
                        switch (C.AutomaticReason)
                        {
                            case OffReason.Locked: return T("status.off.locked");
                            case OffReason.Idle: return T("status.off.idle");
                            case OffReason.Night: return L10n.Current.Format("status.off.night", Time(C.Settings.NightTo));
                            default: return L10n.Current.Format("status.off", C.OffSince.ToString("t", CultureInfo.CurrentCulture));
                        }
                }
            }
        }

        public string HelpText => C.State == EdgeState.Missing ? T("help.missing")
            : C.State == EdgeState.Silent ? T("help.silent")
            : "";

        public string ActionText => T(C.IsOff ? "action.on" : "action.off");

        // ---------------------------------------------------------------- shortcut

        public HotkeyGesture? Hotkey { get; private set; }
        public bool HotkeyRefused { get; private set; }

        public string HotkeyText => Hotkey?.ToDisplayString(T("key.ctrl"), T("key.shift")) ?? "";
        public string HotkeyBoxText => Hotkey == null ? T("hotkey.none") : HotkeyText;
        public string HotkeyHint => HotkeyRefused ? "" : HotkeyText;
        public string HotkeyWarning => HotkeyRefused ? T("hotkey.refused") : "";

        /// <summary>Lets go of the shortcut while the user types a new one.</summary>
        public void SuspendHotkey() => registerHotkey(null);

        public void SetHotkey(HotkeyGesture? gesture)
        {
            Hotkey = gesture;
            HotkeyRefused = !registerHotkey(gesture);
            C.Settings.Hotkey = gesture?.ToString() ?? "";
            C.SaveSoon();
            Changed();
        }

        // ---------------------------------------------------------------- options that are not the controller's

        public bool TouchToSleep
        {
            get => C.Settings.TouchToSleep;
            set
            {
                C.Settings.TouchToSleep = value;
                C.SaveSoon();
                TouchOptionChanged();
                Changed();
            }
        }

        public bool StartWithWindows
        {
            get => demo ? demoAutostart : Autostart.IsEnabled;
            set
            {
                if (demo) demoAutostart = value;
                else Autostart.Set(value);
                Changed();
            }
        }

        public string Language
        {
            get => C.Settings.Language;
            set
            {
                if (value == null || value == C.Settings.Language) return;
                C.Settings.Language = value;
                C.SaveSoon();
                L10n.Current.Use(value);
            }
        }

        // ---------------------------------------------------------------- lists

        public IReadOnlyList<Choice> Languages =>
            new[] { new Choice(L10n.Automatic, T("language.auto")) }
                .Concat(L10n.Current.Languages.Select(l => new Choice(l.Code, l.Name))).ToList();

        public IReadOnlyList<Choice> IdleChoices =>
            With(IdleSteps, C.Settings.IdleMinutes).Select(m => new Choice(m, Duration(m))).ToList();

        public IReadOnlyList<Choice> FromChoices => Times(C.Settings.NightFrom);
        public IReadOnlyList<Choice> ToChoices => Times(C.Settings.NightTo);

        public IReadOnlyList<Choice> NightActions => new[]
        {
            new Choice(NightAction.Dim, T("night.dim")),
            new Choice(NightAction.TurnOff, T("night.off")),
        };

        public bool NightDims => C.Settings.NightAction == NightAction.Dim;

        public string VersionText => L10n.Current.Format("about.version", AppInfo.Version);

        private static IReadOnlyList<Choice> Times(int selected) =>
            With(Enumerable.Range(0, 48).Select(i => i * 30), selected).Select(m => new Choice(m, Time(m))).ToList();

        /// <summary>Adds a value set by hand in the settings file, so that the list can show it.</summary>
        private static IEnumerable<int> With(IEnumerable<int> steps, int value) => steps.Union(new[] { value }).OrderBy(v => v);

        private static string Time(int minutes) => DateTime.Today.AddMinutes(minutes).ToString("t", CultureInfo.CurrentCulture);

        private static string Duration(int minutes) => minutes % 60 == 0
            ? L10n.Current.Format("duration.hours", minutes / 60)
            : L10n.Current.Format("duration.minutes", minutes);

        private static readonly string[] Live =
        {
            nameof(IsLit), nameof(HasScreen), nameof(HasProblem), nameof(StatusText), nameof(HelpText), nameof(ActionText),
            nameof(HotkeyText), nameof(HotkeyBoxText), nameof(HotkeyHint), nameof(HotkeyWarning), nameof(TouchToSleep),
            nameof(StartWithWindows), nameof(NightDims),
        };

        /// <summary>The lists are only rebuilt with the language: doing it at every change would close an open one.</summary>
        private void Changed(bool everything = false)
        {
            if (everything)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
                return;
            }

            foreach (string name in Live) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
