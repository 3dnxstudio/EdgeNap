using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using EdgeNap.Core;
using EdgeNap.Display;
using EdgeNap.Shell;
using EdgeNap.UI;

namespace EdgeNap
{
    /// <summary>The resident app: tray icon, windows, and the events of Windows wired to the controller.</summary>
    internal sealed class App : Application
    {
        private const int FingersToSleep = 4;
        private const int HoldToSleep = 600;

        private readonly CommandLine options;
        private readonly HoldDetector hold = new HoldDetector(FingersToSleep, HoldToSleep);
        private readonly Stopwatch clock = Stopwatch.StartNew();

        private MessageWindow messages = null!;
        private EdgeController controller = null!;
        private ViewModel model = null!;
        private TrayIcon tray = null!;
        private GlobalHotkey hotkey = null!;
        private SystemEvents system = null!;
        private TouchInput touch = null!;
        private CommandPipe? pipe;
        private Flyout flyout = null!;
        private DispatcherTimer ticker = null!;
        private DispatcherTimer settle = null!;
        private DispatcherTimer holdTimer = null!;
        private SettingsWindow? settings;
        private int fingers;
        private string trayState = "";
        private bool released;

        public App(CommandLine options)
        {
            this.options = options;
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/EdgeNap;component/UI/Fluent.xaml", UriKind.Relative) });
            Theme.Apply(Resources);

            messages = new MessageWindow();
            hotkey = new GlobalHotkey(messages);
            var store = new SettingsStore(options.Demo ? null : SettingsStore.DefaultPath);
            controller = new EdgeController(
                CreateTransport(),
                store,
                new BlackoutWindow(),
                action => Dispatcher.BeginInvoke(action),
                NativeMethods.IdleMilliseconds,
                () => DateTime.Now);
            L10n.Current.Use(controller.Settings.Language);

            touch = new TouchInput(messages);
            model = new ViewModel(controller, gesture => options.ShotsFolder != null || hotkey.Register(gesture), ListenToTouch, options.Demo);
            tray = new TrayIcon(messages);
            flyout = new Flyout(model);
            system = new SystemEvents(messages);

            hotkey.Pressed += controller.Toggle;
            tray.Clicked += () => flyout.Toggle(TrayBounds());
            tray.MiddleClicked += controller.Toggle;
            tray.MenuRequested += OpenMenu;
            flyout.SettingsRequested += OpenSettings;
            system.LockChanged += controller.OnLockChanged;
            system.Resumed += () =>
            {
                controller.OnSystemResumed();
                Settle();
            };
            system.DisplaysChanged += Settle;
            messages.Received += OnMessage;
            touch.FingersChanged += OnFingers;
            controller.PropertyChanged += (_, _) => UpdateTray();
            L10n.Current.PropertyChanged += (_, _) => UpdateTray();
            // Not Release(): another program may still cancel the shutdown, and this app then goes on.
            SessionEnding += (_, _) => controller.Release(1500);
            DispatcherUnhandledException += (_, _) => Release(3000);

            ticker = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            ticker.Tick += (_, _) => Tick();
            settle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            settle.Tick += (_, _) =>
            {
                settle.Stop();
                controller.OnDisplaysChanged();
            };
            holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            holdTimer.Tick += (_, _) => CheckHold();

            controller.Start();
            ticker.Start();
            ListenToTouch();
            UpdateTray();
            if (!options.Demo) Autostart.RefreshPath();
            if (options.ShotsFolder != null)
            {
                new Screenshots(this, controller, model).Take(options.ShotsFolder, options.ShotsTheme);
                return;
            }

            pipe = new CommandPipe(options.Demo, message => (string)Dispatcher.Invoke(new Func<string>(() => Execute(message))));

            if (!options.Tray) OpenSettings();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            pipe?.Dispose();
            tray.Dispose();
            hotkey.Dispose();
            touch.Dispose();
            system.Dispose();
            Release(4000);
            controller.Dispose();
            messages.Dispose();
            base.OnExit(e);
        }

        private IEdgeTransport CreateTransport() =>
            options.ShotsFolder != null ? new DemoTransport(20, 60)
            : options.Demo ? new DemoTransport()
            : (IEdgeTransport)new DdcTransport();

        private void Release(int milliseconds)
        {
            if (released) return;
            released = true;
            controller.Release(milliseconds);
        }

        private string Execute(string message)
        {
            CommandLine command = CommandLine.Parse(message.Split(' '));
            if (command.Kind == CommandKind.Settings || command.Kind == CommandKind.None) OpenSettings();
            else if (command.Kind == CommandKind.Quit) Dispatcher.BeginInvoke(new Action(Shutdown));
            return controller.Execute(command);
        }

        private void Tick()
        {
            controller.Tick();
            ticker.Interval = controller.WaitsForActivity ? TimeSpan.FromMilliseconds(250) : TimeSpan.FromSeconds(2);
        }

        /// <summary>Display changes come in bursts: act once they have stopped.</summary>
        private void Settle()
        {
            settle.Stop();
            settle.Start();
        }

        private void OnMessage(int message, IntPtr wParam, IntPtr lParam)
        {
            if (message != NativeMethods.WM_SETTINGCHANGE && message != NativeMethods.WM_DWMCOLORIZATIONCOLORCHANGED) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                Theme.Apply(Resources);
                if (settings != null) Theme.Dress(settings, isFlyout: false);
                trayState = "";
                UpdateTray();
            }), DispatcherPriority.Background);
        }

        // ---------------------------------------------------------------- touch

        private void ListenToTouch() => touch.Listening = controller.Settings.TouchToSleep;

        private void OnFingers(int count)
        {
            fingers = count;
            CheckHold();
            holdTimer.IsEnabled = hold.IsPending;
        }

        private void CheckHold()
        {
            if (hold.Update(fingers, clock.ElapsedMilliseconds) && !controller.IsOff) controller.TurnOff();
            if (!hold.IsPending) holdTimer.Stop();
        }

        // ---------------------------------------------------------------- tray and windows

        private void UpdateTray()
        {
            TrayLook look = !controller.IsReachable ? TrayLook.Missing : controller.IsOff ? TrayLook.Off : TrayLook.On;
            string text = "XENEON EDGE\r\n" + model.StatusText;
            bool light = Theme.IsTaskbarLight;
            string state = look + "|" + light + "|" + text;
            if (state == trayState) return;
            trayState = state;
            tray.Show(look, light, text);
        }

        private NativeMethods.RECT TrayBounds()
        {
            if (tray.TryGetBounds(out NativeMethods.RECT bounds)) return bounds;
            var info = new NativeMethods.MONITORINFO { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.MONITORINFO)) };
            NativeMethods.GetMonitorInfo(NativeMethods.MonitorFromPoint(default, 1), ref info);
            return new NativeMethods.RECT
            {
                Left = info.Monitor.Right - 2, Right = info.Monitor.Right,
                Top = info.Monitor.Bottom - 2, Bottom = info.Monitor.Bottom,
            };
        }

        private void OpenMenu()
        {
            ContextMenu menu = CreateMenu();
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
            // Without a foreground window of ours, the menu would not close when clicking elsewhere.
            if (PresentationSource.FromVisual(menu) is HwndSource source) NativeMethods.SetForegroundWindow(source.Handle);
        }

        internal ContextMenu CreateMenu()
        {
            var menu = new ContextMenu();
            menu.Items.Add(Item("\uE7E8", model.ActionText, controller.Toggle, controller.IsReachable, model.HotkeyHint));
            menu.Items.Add(Item("\uE713", L10n.Current["action.settings"], OpenSettings));
            menu.Items.Add(new Separator { Style = (Style)Resources["MenuSeparator"] ?? (Style)FindResource("MenuSeparator") });
            menu.Items.Add(Item("\uE711", L10n.Current["action.quit"], Shutdown));
            return menu;
        }

        private static MenuItem Item(string glyph, string text, Action action, bool enabled = true, string gesture = "")
        {
            var item = new MenuItem { Tag = glyph, Header = text, IsEnabled = enabled, InputGestureText = gesture };
            item.Click += (_, _) => action();
            return item;
        }

        private void OpenSettings()
        {
            if (settings == null)
            {
                settings = new SettingsWindow(model);
                settings.Closed += (_, _) => settings = null;
                settings.Show();
            }

            if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal;
            settings.Activate();
            NativeMethods.SetForegroundWindow(new WindowInteropHelper(settings).Handle);
        }
    }
}
