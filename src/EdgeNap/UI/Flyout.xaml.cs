using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using EdgeNap.Shell;

namespace EdgeNap.UI
{
    /// <summary>The panel that opens from the notification area.</summary>
    internal partial class Flyout : Window
    {
        private const uint SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
        private const int DWMWA_CLOAK = 13;
        private const int Gap = 12;

        private readonly ViewModel model;
        private readonly Stopwatch sinceHidden = Stopwatch.StartNew();
        private bool opening;

        public Flyout(ViewModel model)
        {
            this.model = model;
            DataContext = model;
            InitializeComponent();
            Deactivated += (_, _) => Dismiss();
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) Dismiss();
            };
        }

        public event Action? SettingsRequested;

        /// <param name="near">The tray icon, in physical pixels.</param>
        public void Toggle(NativeMethods.RECT near)
        {
            // Clicking the icon while the panel is open first closes it by taking the focus away.
            if (IsVisible || sinceHidden.ElapsedMilliseconds < 250)
            {
                Dismiss();
                return;
            }

            Open(near);
        }

        public void Open(NativeMethods.RECT near)
        {
            opening = true;
            model.C.Refresh();
            IntPtr handle = new WindowInteropHelper(this).EnsureHandle();
            Theme.Dress(this, isFlyout: true);

            // Stay invisible while the window moves to the right monitor and takes its scale.
            Cloak(handle, true);
            Show();
            Place(handle, near);
            UpdateLayout();
            Place(handle, near);
            Cloak(handle, false);

            NativeMethods.SetForegroundWindow(handle);
            Activate();
            PowerButton.Focus();
            opening = false;

            if (!SystemParameters.ClientAreaAnimation) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Slide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
                new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        }

        private void Dismiss()
        {
            if (opening || !IsVisible) return;
            Hide();
            sinceHidden.Restart();
        }

        /// <summary>Against the corner of the work area that is closest to the icon.</summary>
        private static void Place(IntPtr handle, NativeMethods.RECT near)
        {
            var center = new NativeMethods.POINT { X = (near.Left + near.Right) / 2, Y = (near.Top + near.Bottom) / 2 };
            var info = new NativeMethods.MONITORINFO { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.MONITORINFO)) };
            NativeMethods.GetMonitorInfo(NativeMethods.MonitorFromPoint(center, 2), ref info);
            NativeMethods.GetWindowRect(handle, out NativeMethods.RECT size);
            int width = size.Right - size.Left, height = size.Bottom - size.Top;

            NativeMethods.RECT work = info.Work;
            bool right = center.X > (info.Monitor.Left + info.Monitor.Right) / 2;
            bool bottom = center.Y > (info.Monitor.Top + info.Monitor.Bottom) / 2;
            NativeMethods.SetWindowPos(handle, IntPtr.Zero,
                right ? work.Right - width - Gap : work.Left + Gap,
                bottom ? work.Bottom - height - Gap : work.Top + Gap,
                0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        }

        private static void Cloak(IntPtr handle, bool cloaked)
        {
            int value = cloaked ? 1 : 0;
            NativeMethods.DwmSetWindowAttribute(handle, DWMWA_CLOAK, ref value, sizeof(int));
        }

        private void OnToggle(object sender, RoutedEventArgs e) => model.C.Toggle();

        private void OnRetry(object sender, RoutedEventArgs e) => model.C.Refresh();

        private void OnSettings(object sender, RoutedEventArgs e)
        {
            Dismiss();
            SettingsRequested?.Invoke();
        }

        private void OnWheel(object sender, MouseWheelEventArgs e)
        {
            var slider = (Slider)sender;
            slider.Value += Math.Sign(e.Delta) * 5;
            e.Handled = true;
        }
    }
}
