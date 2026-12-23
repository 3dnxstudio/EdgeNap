using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;

namespace EdgeNap.Core
{
    public sealed class LanguageInfo
    {
        public LanguageInfo(string code, string name)
        {
            Code = code;
            Name = name;
        }

        public string Code { get; }
        public string Name { get; }
    }

    /// <summary>
    /// The texts of the app. Every Lang/*.json file is a language: adding one is enough to offer it.
    /// A text missing from a language falls back to English.
    /// </summary>
    public sealed class L10n : INotifyPropertyChanged
    {
        public const string Automatic = "auto";
        private const string Fallback = "en";
        private const string Prefix = "lang/";
        private const string NameKey = "language.name";

        private readonly Dictionary<string, Dictionary<string, string>> tables = new Dictionary<string, Dictionary<string, string>>();
        private Dictionary<string, string> current;

        private L10n()
        {
            Assembly assembly = typeof(L10n).Assembly;
            var json = new JavaScriptSerializer();
            foreach (string resource in assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)))
            {
                using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
                tables[Path.GetFileNameWithoutExtension(resource)] =
                    json.Deserialize<Dictionary<string, string>>(reader.ReadToEnd());
            }

            Languages = tables
                .Select(t => new LanguageInfo(t.Key, t.Value[NameKey]))
                .OrderBy(l => l.Name, StringComparer.InvariantCultureIgnoreCase)
                .ToList();
            Code = Fallback;
            current = tables[Fallback];
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public static L10n Current { get; } = new L10n();

        public IReadOnlyList<LanguageInfo> Languages { get; }

        /// <summary>The language in use, never "auto".</summary>
        public string Code { get; private set; }

        public string this[string key] =>
            current.TryGetValue(key, out string? text) || tables[Fallback].TryGetValue(key, out text) ? text : key;

        public string Format(string key, params object[] values) =>
            string.Format(CultureInfo.CurrentCulture, this[key], values);

        public IReadOnlyDictionary<string, string> Table(string code) => tables[code];

        public void Use(string code)
        {
            Code = code == Automatic || !tables.ContainsKey(code)
                ? Resolve(CultureInfo.CurrentUICulture, tables.Keys)
                : code;
            current = tables[Code];
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        }

        /// <summary>
        /// The language of Windows when the app has it, English otherwise. A regional variant counts as the
        /// same language (Portugal gets Brazilian Portuguese), another script does not (Traditional Chinese
        /// gets English, not Simplified Chinese).
        /// </summary>
        internal static string Resolve(CultureInfo culture, IEnumerable<string> available)
        {
            List<string> codes = available.ToList();
            for (CultureInfo c = culture; !string.IsNullOrEmpty(c.Name); c = c.Parent)
            {
                string? exact = codes.FirstOrDefault(code => code.Equals(c.Name, StringComparison.OrdinalIgnoreCase));
                if (exact != null) return exact;
            }

            string language = culture.TwoLetterISOLanguageName;
            return codes.FirstOrDefault(code => IsVariantOf(language, code)) ?? Fallback;
        }

        private static bool IsVariantOf(string language, string code)
        {
            string[] parts = code.Split('-');
            bool namesScript = parts.Length > 1 && parts[1].Length == 4;
            return !namesScript && parts[0].Equals(language, StringComparison.OrdinalIgnoreCase);
        }
    }
}
