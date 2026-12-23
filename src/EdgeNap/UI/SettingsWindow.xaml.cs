using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using EdgeNap.Core;

namespace EdgeNap.UI
{
    internal partial class SettingsWindow : Window
    {
        private readonly ViewModel model;
        private bool recording;

        public SettingsWindow(ViewModel model)
        {
            this.model = model;
            DataContext = model;
            InitializeComponent();
            CenterOnMainScreen();
            Theme.Dress(this, isFlyout: false);
            PreviewKeyDown += OnKey;
            Activated += (_, _) => model.C.Refresh();
            Closed += (_, _) => StopRecording(keepCurrent: true);
        }

        /// <summary>Never on the XENEON EDGE, which is too low for this window and may be off.</summary>
        private void CenterOnMainScreen()
        {
            Rect area = SystemParameters.WorkArea;
            Height = Math.Min(Height, area.Height - 48);
            Width = Math.Min(Width, area.Width - 48);
            Left = area.Left + (area.Width - Width) / 2;
            Top = area.Top + (area.Height - Height) / 2;
        }

        private void OnToggle(object sender, RoutedEventArgs e) => model.C.Toggle();

        private void OnRetry(object sender, RoutedEventArgs e) => model.C.Refresh();

        // ---------------------------------------------------------------- shortcut

        private void OnRecordHotkey(object sender, RoutedEventArgs e)
        {
            if (recording) return;
            recording = true;
            model.SuspendHotkey();
            HotkeyBox.Content = L10n.Current["hotkey.press"];
        }

        private void OnHotkeyFocusLost(object sender, KeyboardFocusChangedEventArgs e) => StopRecording(keepCurrent: true);

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (!recording) return;
            e.Handled = true;

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None) StopRecording(keepCurrent: true);
            else if ((key == Key.Delete || key == Key.Back) && Keyboard.Modifiers == ModifierKeys.None)
            {
                StopRecording(keepCurrent: false);
                model.SetHotkey(null);
            }
            else
            {
                var gesture = new HotkeyGesture(Keyboard.Modifiers, key);
                if (!gesture.IsUsable) return;
                StopRecording(keepCurrent: false);
                model.SetHotkey(gesture);
            }
        }

        private void StopRecording(bool keepCurrent)
        {
            if (!recording) return;
            recording = false;
            HotkeyBox.SetBinding(ContentProperty, new Binding(nameof(ViewModel.HotkeyBoxText)));
            if (keepCurrent) model.SetHotkey(model.Hotkey);
        }

        // ---------------------------------------------------------------- copies and links

        private void OnCopyCommand(object sender, RoutedEventArgs e) =>
            Copy($"\"{Assembly.GetExecutingAssembly().Location}\" --toggle", CopyCommandButton, "command.copy");

        private async void OnCopyDiagnostics(object sender, RoutedEventArgs e)
        {
            DiagnosticsButton.IsEnabled = false;
            string text = await Task.Run(() => model.C.Diagnostics());
            DiagnosticsButton.IsEnabled = true;
            Copy(text, DiagnosticsButton, "about.diagnostics");
        }

        private static async void Copy(string text, Button button, string label)
        {
            try
            {
                Clipboard.SetDataObject(text, copy: true);
            }
            catch (COMException)
            {
                // Another program holds the clipboard: say nothing rather than "copied".
                return;
            }

            button.Content = L10n.Current["action.copied"];
            await Task.Delay(1600);
            button.SetBinding(ContentProperty, new Binding($"[{label}]") { Source = L10n.Current });
        }

        private void OnOpenProject(object sender, RoutedEventArgs e) => Process.Start(AppInfo.ProjectUrl);
    }
}
