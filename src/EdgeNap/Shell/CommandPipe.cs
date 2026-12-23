using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

namespace EdgeNap.Shell
{
    /// <summary>Carries one command line from a second launch of the exe to the instance already running.</summary>
    internal sealed class CommandPipe : IDisposable
    {
        private readonly string name;
        private readonly Func<string, string> handler;
        private volatile bool stopping;

        /// <param name="handler">Called on the pipe thread with the command, returns the answer.</param>
        public CommandPipe(bool demo, Func<string, string> handler)
        {
            name = PipeName(demo);
            this.handler = handler;
            new Thread(Serve) { IsBackground = true, Name = "CommandPipe" }.Start();
        }

        /// <summary>One instance per Windows session, so that two users logged on do not mix.</summary>
        public static string InstanceName(bool demo) =>
            "EdgeNap" + (demo ? "-demo" : "") + "-" + Process.GetCurrentProcess().SessionId;

        public static string? Send(bool demo, string message)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", PipeName(demo), PipeDirection.InOut);
                pipe.Connect(400);
                Write(pipe, message);
                return Read(pipe);
            }
            catch (Exception e) when (e is IOException || e is TimeoutException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        public void Dispose()
        {
            stopping = true;
            try
            {
                using var self = new NamedPipeClientStream(".", name, PipeDirection.InOut);
                self.Connect(100);
            }
            catch (Exception e) when (e is IOException || e is TimeoutException || e is UnauthorizedAccessException)
            {
                // Already gone.
            }
        }

        private static string PipeName(bool demo) => InstanceName(demo) + "-commands";

        private void Serve()
        {
            while (!stopping)
            {
                try
                {
                    using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1);
                    pipe.WaitForConnection();
                    if (stopping) return;
                    string command = Read(pipe);
                    if (command.Length > 0) Write(pipe, handler(command));
                    pipe.WaitForPipeDrain();
                }
                catch (IOException)
                {
                    // The other side left early: wait for the next one.
                    Thread.Sleep(50);
                }
            }
        }

        private static void Write(Stream stream, string text)
        {
            var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, leaveOpen: true);
            writer.WriteLine(text);
            writer.Flush();
        }

        private static string Read(Stream stream)
        {
            var reader = new StreamReader(stream, new UTF8Encoding(false), false, 1024, leaveOpen: true);
            return reader.ReadLine() ?? "";
        }
    }
}
