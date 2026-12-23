using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace EdgeNap.Display
{
    internal enum PowerState
    {
        Unknown,
        On,
        Standby,
    }

    /// <summary>What is known of the screen at one moment. Never changes once published.</summary>
    internal sealed class EdgeSnapshot
    {
        public EdgeSnapshot(bool present, bool responding, bool changing, PowerState power,
            IReadOnlyDictionary<byte, VcpValue> values, bool isRefresh)
        {
            Present = present;
            Responding = responding;
            Changing = changing;
            Power = power;
            Values = values;
            IsRefresh = isRefresh;
        }

        /// <summary>Windows sees the screen.</summary>
        public bool Present { get; }

        /// <summary>The screen answers DDC/CI.</summary>
        public bool Responding { get; }

        /// <summary>It is going to standby or waking up.</summary>
        public bool Changing { get; }

        public PowerState Power { get; }
        public IReadOnlyDictionary<byte, VcpValue> Values { get; }

        /// <summary>The values were just read from the screen, not assumed from what was sent.</summary>
        public bool IsRefresh { get; }
    }

    /// <summary>
    /// The only thread that talks to the screen. DDC/CI takes some 60 ms per message, fails at random,
    /// and goes quiet for up to three seconds after a power change, so every order is retried until the
    /// screen confirms it. Orders that are replaced before being sent are dropped, which keeps sliders live.
    /// </summary>
    internal sealed class EdgeWorker : IDisposable
    {
        private const int PowerTimeout = 12000;
        private const int AbsentTimeout = 5000;
        private const int ResendAfter = 900;
        private const int RetryDelay = 120;

        private readonly IEdgeTransport transport;
        private readonly object gate = new object();
        private readonly AutoResetEvent signal = new AutoResetEvent(false);
        private readonly ManualResetEvent idle = new ManualResetEvent(true);
        private readonly Dictionary<byte, int> pending = new Dictionary<byte, int>();
        private readonly Dictionary<byte, VcpValue> known = new Dictionary<byte, VcpValue>();
        private readonly Thread thread;

        private PowerState? wantedPower;
        private bool wantRefresh;
        private bool stopping;

        private bool present;
        private bool responding;
        private PowerState power = PowerState.Unknown;
        private bool gainsInPercent = true;

        public EdgeWorker(IEdgeTransport transport)
        {
            this.transport = transport;
            thread = new Thread(Loop) { IsBackground = true, Name = "EdgeWorker" };
            thread.Start();
        }

        /// <summary>Raised on the worker thread.</summary>
        public event Action<EdgeSnapshot>? Published;

        public void SetPower(PowerState state) => Post(() => wantedPower = state);

        public void SetValue(byte code, int value) => Post(() => pending[code] = value);

        public void Refresh() => Post(() => wantRefresh = true);

        /// <summary>Waits until everything asked so far has been done or given up.</summary>
        public bool WaitIdle(int milliseconds) => idle.WaitOne(milliseconds);

        public void Dispose()
        {
            Post(() => stopping = true);
            thread.Join(2000);
        }

        private void Post(Action change)
        {
            lock (gate)
            {
                change();
                idle.Reset();
            }

            signal.Set();
        }

        private void Loop()
        {
            while (true)
            {
                PowerState? powerOrder;
                KeyValuePair<byte, int>? valueOrder = null;
                bool refresh = false;
                lock (gate)
                {
                    if (stopping) return;
                    powerOrder = wantedPower;
                    wantedPower = null;
                    if (powerOrder == null)
                    {
                        foreach (KeyValuePair<byte, int> order in pending)
                        {
                            valueOrder = order;
                            break;
                        }

                        if (valueOrder != null) pending.Remove(valueOrder.Value.Key);
                        else
                        {
                            refresh = wantRefresh;
                            wantRefresh = false;
                        }
                    }

                    if (powerOrder == null && valueOrder == null && !refresh) idle.Set();
                }

                if (powerOrder != null) ApplyPower(powerOrder.Value);
                else if (valueOrder != null) ApplyValue(valueOrder.Value.Key, valueOrder.Value.Value);
                else if (refresh) ReadAll();
                else signal.WaitOne();
            }
        }

        private void ApplyPower(PowerState target)
        {
            Publish(changing: true);
            var total = Stopwatch.StartNew();
            var absent = new Stopwatch();
            var sinceSent = new Stopwatch();
            bool sent = false;

            while (total.ElapsedMilliseconds < PowerTimeout && !IsReplaced(() => wantedPower != null))
            {
                // Windows drops the screen for a moment while it wakes up: only a long absence counts.
                present = transport.Locate() != null;
                if (!present)
                {
                    absent.Start();
                    if (absent.ElapsedMilliseconds > AbsentTimeout) break;
                    Thread.Sleep(RetryDelay);
                    continue;
                }

                absent.Reset();
                bool answered = ReadPower();
                if (answered && power == target) break;

                if (!sent || (answered && sinceSent.ElapsedMilliseconds > ResendAfter))
                {
                    if (transport.TrySet(Vcp.Power, target == PowerState.On ? Vcp.PowerOn : Vcp.PowerStandby))
                    {
                        sent = true;
                        sinceSent.Restart();
                    }
                }

                Thread.Sleep(RetryDelay);
            }

            Publish(changing: false);
        }

        private void ApplyValue(byte code, int value)
        {
            // Color gains cannot be hit exactly in percent: a step beside is as good as it gets.
            int tolerance = Vcp.IsGain(code) ? 2 : 0;

            for (int failures = 0, rejections = 0; failures < 25 && rejections < 10;)
            {
                if (IsReplaced(() => pending.ContainsKey(code) || wantedPower != null)) break;

                int sent = Vcp.IsGain(code) && gainsInPercent ? Vcp.GainToPercent(value) : value;
                if (!transport.TrySet(code, sent))
                {
                    failures++;
                    Thread.Sleep(RetryDelay);
                    continue;
                }

                int maximum = known.TryGetValue(code, out VcpValue old) ? old.Maximum : 100;
                known[code] = new VcpValue(value, maximum);

                // While it wakes up, the screen accepts values and forgets them: always read them back.
                if (IsReplaced(() => pending.ContainsKey(code))) break;
                Thread.Sleep(80);
                if (transport.TryGet(code, out VcpValue actual))
                {
                    known[code] = actual;
                    if (Math.Abs(actual.Current - value) <= tolerance) break;

                    // It took the percentage as it is: this firmware uses the same scale both ways.
                    if (sent != value && actual.Current == sent) gainsInPercent = false;
                }

                rejections++;
                Thread.Sleep(RetryDelay);
            }

            // A power order that came in between must not lose this one.
            lock (gate)
            {
                if (wantedPower != null && !pending.ContainsKey(code)) pending[code] = value;
            }

            Publish(changing: false);
        }

        private void ReadAll()
        {
            present = transport.Locate() != null;
            responding = false;
            if (present)
            {
                for (int attempt = 0; attempt < 6 && !responding; attempt++)
                {
                    responding = ReadPower();
                    if (!responding) Thread.Sleep(RetryDelay);
                }

                if (responding)
                {
                    foreach (byte code in Vcp.Readable)
                    {
                        for (int attempt = 0; attempt < 3; attempt++)
                        {
                            if (transport.TryGet(code, out VcpValue value))
                            {
                                known[code] = value;
                                break;
                            }

                            Thread.Sleep(40);
                        }
                    }
                }
            }

            if (!responding) power = PowerState.Unknown;
            Publish(changing: false, isRefresh: responding);
        }

        private bool ReadPower()
        {
            if (!transport.TryGet(Vcp.Power, out VcpValue value)) return false;
            power = value.Current == Vcp.PowerOn ? PowerState.On : PowerState.Standby;
            responding = true;
            return true;
        }

        private bool IsReplaced(Func<bool> condition)
        {
            lock (gate) return stopping || condition();
        }

        private void Publish(bool changing, bool isRefresh = false) =>
            Published?.Invoke(new EdgeSnapshot(present, responding, changing, power,
                new Dictionary<byte, VcpValue>(known), isRefresh));
    }
}
