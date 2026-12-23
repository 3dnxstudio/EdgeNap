using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EdgeNap.Core;

namespace EdgeNap.UI
{
    /// <summary>
    /// --demo --shots folder: draws every window, in every language, dark and light, on a simulated
    /// screen. Used for the README and to spot a translation that does not fit.
    /// </summary>
    internal sealed class Screenshots
    {
        private const double Scale = 2;

        private readonly App app;
        private readonly EdgeController controller;
        private readonly ViewModel model;

        public Screenshots(App app, EdgeController controller, ViewModel model)
        {
            this.app = app;
            this.controller = controller;
            this.model = model;
        }

        public void Take(string folder, string? onlyTheme)
        {
            Directory.CreateDirectory(folder);
            EdgePreview.FixedTime = DateTime.Today.AddHours(10).AddMinutes(42);
            Pump(500);

            foreach (bool dark in new[] { true, false })
            {
                string theme = dark ? "dark" : "light";
                if (onlyTheme != null && onlyTheme != theme) continue;
                Theme.Forced = dark;
                Theme.Apply(app.Resources);
                foreach (LanguageInfo language in L10n.Current.Languages)
                {
                    L10n.Current.Use(language.Code);
                    controller.NightEnabled = true;
                    Shoot(new SettingsWindow(model), 760, Path.Combine(folder, $"settings-{theme}-{language.Code}.png"));
                    controller.NightEnabled = false;
                    Shoot(new Flyout(model), 360, Path.Combine(folder, $"flyout-{theme}-{language.Code}.png"));
                }

                L10n.Current.Use("en");
                controller.TurnOff();
                Pump(700);
                Shoot(new Flyout(model), 360, Path.Combine(folder, $"flyout-{theme}-off.png"));
                controller.TurnOn();
                Pump(600);
            }

            app.Shutdown();
        }

        private static void Shoot(Window window, double width, string file)
        {
            var content = (FrameworkElement)window.Content;
            if (content is ScrollViewer scroller) content = (FrameworkElement)scroller.Content;
            Brush background = window.Background;
            object context = window.DataContext;
            if (window.Content is ScrollViewer owner) owner.Content = null;
            else window.Content = null;

            var frame = new Border
            {
                Background = background,
                Child = content,
                DataContext = context,
                Width = width,
                UseLayoutRounding = true,
            };
            System.Windows.Documents.TextElement.SetFontFamily(frame, window.FontFamily);
            frame.SetResourceReference(Border.BackgroundProperty, window is Flyout ? "PopupBackground" : "WindowBackground");
            frame.Measure(new Size(width, double.PositiveInfinity));
            frame.Arrange(new Rect(frame.DesiredSize));
            Pump(150);
            frame.UpdateLayout();

            var bitmap = new RenderTargetBitmap((int)(frame.ActualWidth * Scale), (int)(frame.ActualHeight * Scale),
                96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
            bitmap.Render(frame);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using FileStream stream = File.Create(file);
            encoder.Save(stream);
            window.Close();
        }

        /// <summary>Lets the interface and the simulated screen live for a moment.</summary>
        private static void Pump(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
    }
}
