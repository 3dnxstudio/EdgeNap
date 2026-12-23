using System;
using System.IO;
using System.Threading;
using EdgeNap.Core;
using EdgeNap.Display;
using EdgeNap.Shell;

namespace EdgeNap
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            CommandLine options = CommandLine.Parse(args);
            if (options.Error != null)
            {
                Print(options.Error + "\r\n\r\n" + CommandLine.Usage);
                return 2;
            }

            switch (options.Kind)
            {
                case CommandKind.None:
                    return RunApp(options);
                case CommandKind.Help:
                    Print(CommandLine.Usage);
                    return 0;
                case CommandKind.Settings:
                    if (CommandPipe.Send(options.Demo, options.ToMessage()) != null) return 0;
                    return RunApp(options);
                case CommandKind.Cleanup:
                    Autostart.Set(false);
                    QuitAndWait();
                    return 0;
                default:
                    string? answer = CommandPipe.Send(options.Demo, options.ToMessage());
                    if (answer != null)
                    {
                        Print(answer);
                        return 0;
                    }

                    return options.Kind == CommandKind.Quit ? 0 : RunOnce(options);
            }
        }

        private static void QuitAndWait()
        {
            if (CommandPipe.Send(false, "--quit") == null) return;
            for (int i = 0; i < 100 && Mutex.TryOpenExisting(@"Local\" + CommandPipe.InstanceName(false), out Mutex open); i++)
            {
                open.Dispose();
                Thread.Sleep(100);
            }
        }

        private static int RunApp(CommandLine options)
        {
            if (options.ShotsFolder != null) return new App(options).Run();

            using var mutex = new Mutex(true, @"Local\" + CommandPipe.InstanceName(options.Demo), out bool isFirst);
            if (!isFirst)
            {
                if (!options.Tray) CommandPipe.Send(options.Demo, "--settings");
                return 0;
            }

            int code = new App(options).Run();
            GC.KeepAlive(mutex);
            return code;
        }

        /// <summary>
        /// A command while the app is not running: talk to the screen and leave. Only the real standby is
        /// possible here, since the black screen needs a window that stays.
        /// </summary>
        private static int RunOnce(CommandLine options)
        {
            IEdgeTransport transport = options.Demo ? new DemoTransport() : new DdcTransport();
            using var worker = new EdgeWorker(transport);
            EdgeSnapshot? last = null;
            worker.Published += s => last = s;

            worker.Refresh();
            worker.WaitIdle(5000);
            if (last == null || !last.Responding)
            {
                Print("{\"state\":\"missing\"}");
                return 1;
            }

            bool isOn = last.Power == PowerState.On;
            switch (options.Kind)
            {
                case CommandKind.On: worker.SetPower(PowerState.On); break;
                case CommandKind.Off: worker.SetPower(PowerState.Standby); break;
                case CommandKind.Toggle: worker.SetPower(isOn ? PowerState.Standby : PowerState.On); break;
                case CommandKind.Backlight: worker.SetValue(Vcp.Backlight, options.Value); break;
                case CommandKind.Contrast: worker.SetValue(Vcp.Contrast, options.Value); break;
                case CommandKind.Warmth:
                    Print("EdgeNap must be running to change the warm tone.");
                    return 1;
            }

            worker.WaitIdle(15000);
            EdgeSnapshot now = last;
            int Value(byte code) => now.Values.TryGetValue(code, out VcpValue v) ? v.Current : -1;
            Print($"{{\"state\":\"{(now.Power == PowerState.On ? "on" : "off")}\",\"backlight\":{Value(Vcp.Backlight)},\"contrast\":{Value(Vcp.Contrast)}}}");
            return 0;
        }

        /// <summary>A windowed exe has no console of its own: borrow the one it was started from.</summary>
        private static void Print(string text)
        {
            Stream output = Console.OpenStandardOutput();
            if (output == Stream.Null)
            {
                NativeMethods.AttachConsole(-1);
                output = Console.OpenStandardOutput();
            }

            using var writer = new StreamWriter(output);
            writer.WriteLine(text);
        }
    }
}
