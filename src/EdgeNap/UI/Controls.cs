using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using EdgeNap.Core;

namespace EdgeNap.UI
{
    /// <summary>{ui:Tr some.key}: a text of the current language, updated when the language changes.</summary>
    [MarkupExtensionReturnType(typeof(object))]
    public sealed class TrExtension : MarkupExtension
    {
        public TrExtension(string key) => Key = key;

        [ConstructorArgument("key")]
        public string Key { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider) =>
            new Binding($"[{Key}]") { Source = L10n.Current, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
    }

    /// <summary>One row of the settings: icon, title, description, a control on the right, details below.</summary>
    public sealed class SettingCard : ContentControl
    {
        public static readonly DependencyProperty GlyphProperty = Register(nameof(Glyph), "");
        public static readonly DependencyProperty TitleProperty = Register(nameof(Title), "");
        public static readonly DependencyProperty DescriptionProperty = Register(nameof(Description), "");
        public static readonly DependencyProperty DetailsProperty = Register<object?>(nameof(Details), null);
        public static readonly DependencyProperty ShowDetailsProperty = Register(nameof(ShowDetails), true);

        public string Glyph
        {
            get => (string)GetValue(GlyphProperty);
            set => SetValue(GlyphProperty, value);
        }

        public string Title
        {
            get => (string)GetValue(TitleProperty);
            set => SetValue(TitleProperty, value);
        }

        public string Description
        {
            get => (string)GetValue(DescriptionProperty);
            set => SetValue(DescriptionProperty, value);
        }

        public object? Details
        {
            get => GetValue(DetailsProperty);
            set => SetValue(DetailsProperty, value);
        }

        public bool ShowDetails
        {
            get => (bool)GetValue(ShowDetailsProperty);
            set => SetValue(ShowDetailsProperty, value);
        }

        private static DependencyProperty Register<T>(string name, T fallback) =>
            DependencyProperty.Register(name, typeof(T), typeof(SettingCard), new PropertyMetadata(fallback));
    }

    /// <summary>Writes a level the way the current language writes percentages.</summary>
    public sealed class PercentConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            L10n.Current.Format("format.percent", System.Convert.ToInt32(value, CultureInfo.InvariantCulture));

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    /// <summary>True when the value equals the parameter: binds radio buttons to an enum.</summary>
    public sealed class EqualsConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Equals(value, parameter);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is true ? parameter : Binding.DoNothing;
    }

    /// <summary>Collapses an element when the value is false, null or an empty text.</summary>
    public sealed class ShowConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is true || (value is string text && text.Length > 0) ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
