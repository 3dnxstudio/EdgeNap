using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace EdgeNap.Core
{
    /// <summary>A global shortcut, stored as text such as "Ctrl+Alt+F9".</summary>
    public sealed class HotkeyGesture
    {
        public HotkeyGesture(ModifierKeys modifiers, Key key)
        {
            Modifiers = modifiers;
            Key = key;
        }

        public ModifierKeys Modifiers { get; }
        public Key Key { get; }

        /// <summary>A shortcut needs Ctrl, Alt or Win, unless it is a function key or Pause.</summary>
        public bool IsUsable =>
            Key != Key.None
            && !IsModifier(Key)
            && ((Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0
                || (Key >= Key.F1 && Key <= Key.F24)
                || Key == Key.Pause);

        public static bool IsModifier(Key key) =>
            key == Key.LeftCtrl || key == Key.RightCtrl
            || key == Key.LeftAlt || key == Key.RightAlt
            || key == Key.LeftShift || key == Key.RightShift
            || key == Key.LWin || key == Key.RWin
            || key == Key.System;

        public static HotkeyGesture? Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;

            var modifiers = ModifierKeys.None;
            var key = Key.None;
            foreach (string raw in text!.Split('+'))
            {
                string part = raw.Trim();
                switch (part.ToLowerInvariant())
                {
                    case "ctrl": modifiers |= ModifierKeys.Control; break;
                    case "alt": modifiers |= ModifierKeys.Alt; break;
                    case "shift": modifiers |= ModifierKeys.Shift; break;
                    case "win": modifiers |= ModifierKeys.Windows; break;
                    default:
                        if (key != Key.None || !Enum.TryParse(part, true, out key)) return null;
                        break;
                }
            }

            var gesture = new HotkeyGesture(modifiers, key);
            return gesture.IsUsable ? gesture : null;
        }

        public override string ToString() => string.Join("+", Parts("Ctrl", "Alt", "Shift", "Win", Key.ToString()));

        /// <summary>Text for the user, with the key names of their language and keyboard layout.</summary>
        public string ToDisplayString(string ctrl, string shift) =>
            string.Join(" + ", Parts(ctrl, "Alt", shift, "Win", KeyName(Key)));

        private IEnumerable<string> Parts(string ctrl, string alt, string shift, string win, string key)
        {
            if ((Modifiers & ModifierKeys.Windows) != 0) yield return win;
            if ((Modifiers & ModifierKeys.Control) != 0) yield return ctrl;
            if ((Modifiers & ModifierKeys.Alt) != 0) yield return alt;
            if ((Modifiers & ModifierKeys.Shift) != 0) yield return shift;
            yield return key;
        }

        private static string KeyName(Key key)
        {
            if (key >= Key.D0 && key <= Key.D9) return ((char)('0' + (key - Key.D0))).ToString();
            if (key >= Key.NumPad0 && key <= Key.NumPad9) return "Num " + (key - Key.NumPad0);
            if (key >= Key.OemSemicolon && key <= Key.Oem102)
            {
                uint character = Shell.NativeMethods.MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(key), 2) & 0xFFFF;
                if (character > 32) return char.ToUpperInvariant((char)character).ToString();
            }

            return key.ToString();
        }
    }
}
