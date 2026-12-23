using System;
using System.Collections.Generic;
using System.Globalization;

namespace EdgeNap.Core
{
    public enum CommandKind
    {
        /// <summary>No command: start the app, or show the one already running.</summary>
        None,
        On,
        Off,
        Toggle,
        Status,
        Backlight,
        Contrast,
        Warmth,
        Settings,
        Quit,

        /// <summary>For the uninstaller: closes the app and removes it from the startup programs.</summary>
        Cleanup,
        Help,
    }

    /// <summary>What the exe was asked to do. Also the message sent to the instance already running.</summary>
    public sealed class CommandLine
    {
        public CommandKind Kind { get; private set; }
        public int Value { get; private set; }

        /// <summary>Start hidden in the notification area (used when starting with Windows).</summary>
        public bool Tray { get; private set; }

        /// <summary>Use a simulated screen and never touch the real one or the saved settings.</summary>
        public bool Demo { get; private set; }

        /// <summary>With --demo: folder where every window is drawn as PNG, then exit.</summary>
        public string? ShotsFolder { get; private set; }

        /// <summary>With --shots: "dark" or "light" only. Lets two copies share the work.</summary>
        public string? ShotsTheme { get; private set; }

        public string? Error { get; private set; }

        public const string Usage =
            "EdgeNap: turn the XENEON EDGE off and on.\r\n\r\n"
            + "  EdgeNap.exe                  open the settings\r\n"
            + "  EdgeNap.exe --tray           start hidden in the notification area\r\n"
            + "  EdgeNap.exe --toggle         turn the screen off, or on again\r\n"
            + "  EdgeNap.exe --on | --off     turn the screen on or off\r\n"
            + "  EdgeNap.exe --backlight 40   set the backlight (0-100)\r\n"
            + "  EdgeNap.exe --contrast 50    set the contrast (0-100)\r\n"
            + "  EdgeNap.exe --warmth 60      set the warm tone (0-100)\r\n"
            + "  EdgeNap.exe --status         print the state as JSON\r\n"
            + "  EdgeNap.exe --quit           close the running app\r\n";

        public static CommandLine Parse(IReadOnlyList<string> args)
        {
            var result = new CommandLine();
            for (int i = 0; i < args.Count; i++)
            {
                string name = args[i].TrimStart('-', '/').ToLowerInvariant();
                switch (name)
                {
                    case "tray": result.Tray = true; break;
                    case "demo": result.Demo = true; break;
                    case "shots":
                        if (i + 1 >= args.Count) return Fail("--shots needs a folder");
                        result.ShotsFolder = args[++i];
                        break;
                    case "theme":
                        if (i + 1 >= args.Count || (args[i + 1] != "dark" && args[i + 1] != "light"))
                            return Fail("--theme needs dark or light");
                        result.ShotsTheme = args[++i];
                        break;
                    case "on": result.Kind = CommandKind.On; break;
                    case "off": result.Kind = CommandKind.Off; break;
                    case "toggle": result.Kind = CommandKind.Toggle; break;
                    case "status": result.Kind = CommandKind.Status; break;
                    case "settings": result.Kind = CommandKind.Settings; break;
                    case "quit": result.Kind = CommandKind.Quit; break;
                    case "cleanup": result.Kind = CommandKind.Cleanup; break;
                    case "help":
                    case "h":
                    case "?": result.Kind = CommandKind.Help; break;
                    case "backlight":
                    case "contrast":
                    case "warmth":
                        if (i + 1 >= args.Count
                            || !int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                            || value > 100)
                            return Fail($"--{name} needs a number from 0 to 100");
                        i++;
                        result.Kind = (CommandKind)Enum.Parse(typeof(CommandKind), name, true);
                        result.Value = value;
                        break;
                    default:
                        return Fail($"Unknown option: {args[i]}");
                }
            }

            return result;
        }

        /// <summary>The command alone, in the form <see cref="Parse"/> reads back.</summary>
        public string ToMessage()
        {
            string name = "--" + Kind.ToString().ToLowerInvariant();
            return Kind == CommandKind.Backlight || Kind == CommandKind.Contrast || Kind == CommandKind.Warmth
                ? name + " " + Value.ToString(CultureInfo.InvariantCulture)
                : name;
        }

        private static CommandLine Fail(string message) => new CommandLine { Error = message };
    }
}
