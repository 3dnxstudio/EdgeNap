using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace EdgeNap.UI
{
    /// <summary>A miniature of the screen that shows what the real one does: lit, dimmed, warm or asleep.</summary>
    public partial class EdgePreview : UserControl
    {
        public static readonly DependencyProperty IsLitProperty = Register(nameof(IsLit), true);
        public static readonly DependencyProperty LevelProperty = Register(nameof(Level), 100);
        public static readonly DependencyProperty WarmthProperty = Register(nameof(Warmth), 0);

        public EdgePreview()
        {
            InitializeComponent();
            Update(animate: false);
        }

        /// <summary>For the screenshots: always the same time.</summary>
        internal static DateTime? FixedTime { get; set; }

        public bool IsLit
        {
            get => (bool)GetValue(IsLitProperty);
            set => SetValue(IsLitProperty, value);
        }

        public int Level
        {
            get => (int)GetValue(LevelProperty);
            set => SetValue(LevelProperty, value);
        }

        public int Warmth
        {
            get => (int)GetValue(WarmthProperty);
            set => SetValue(WarmthProperty, value);
        }

        private static DependencyProperty Register<T>(string name, T fallback) =>
            DependencyProperty.Register(name, typeof(T), typeof(EdgePreview), new PropertyMetadata(fallback, OnChanged));

        private static void OnChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            var preview = (EdgePreview)sender;
            preview.Update(animate: e.Property == IsLitProperty && preview.IsVisible && SystemParameters.ClientAreaAnimation);
        }

        private void Update(bool animate)
        {
            double level = Level / 100.0;
            double warm = Warmth / 100.0;
            Clock.Text = (FixedTime ?? DateTime.Now).ToString("t", CultureInfo.CurrentCulture);

            // Never fully black while lit, as the real panel at its lowest backlight.
            Set(Dark, IsLit ? (1 - level) * 0.72 : 1, animate);
            Set(Amber, IsLit ? warm * 0.42 : 0, animate);
            Set(Night, IsLit ? 0 : 0.75, animate);
            Set(Glow, IsLit ? level * (1 - warm) : 0, animate);
            Set(WarmGlow, IsLit ? level * warm : 0, animate);
        }

        private static void Set(UIElement element, double opacity, bool animate)
        {
            if (animate)
            {
                element.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(280))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                });
                return;
            }

            element.BeginAnimation(OpacityProperty, null);
            element.Opacity = opacity;
        }
    }
}
