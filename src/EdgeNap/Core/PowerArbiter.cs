using System.Collections.Generic;
using System.Linq;

namespace EdgeNap.Core
{
    /// <summary>Automatic reasons that can keep the screen off, most important first.</summary>
    public enum OffReason
    {
        Locked,
        Idle,
        Night,
    }

    /// <summary>
    /// Decides whether the screen should be off, from what the user asked and what the automations say.
    /// The user always wins: turning the screen on by hand silences the reasons active at that moment,
    /// until each of them ends. Turning it off by hand lasts until it is turned on by hand.
    /// </summary>
    public sealed class PowerArbiter
    {
        private readonly HashSet<OffReason> active = new HashSet<OffReason>();
        private readonly HashSet<OffReason> silenced = new HashSet<OffReason>();

        public bool ManualOff { get; private set; }

        public bool ShouldBeOff => ManualOff || Reason != null;

        /// <summary>The automatic reason that applies now, or null.</summary>
        public OffReason? Reason =>
            active.Except(silenced).OrderBy(r => r).Select(r => (OffReason?)r).FirstOrDefault();

        public bool Has(OffReason reason) => active.Contains(reason);

        public void TurnOff() => ManualOff = true;

        public void TurnOn()
        {
            ManualOff = false;
            silenced.UnionWith(active);
        }

        public void Toggle()
        {
            if (ShouldBeOff) TurnOn();
            else TurnOff();
        }

        public void Set(OffReason reason, bool isActive)
        {
            if (isActive)
            {
                active.Add(reason);
                return;
            }

            active.Remove(reason);
            silenced.Remove(reason);
        }
    }
}
