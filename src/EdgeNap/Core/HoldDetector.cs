namespace EdgeNap.Core
{
    /// <summary>
    /// Recognises "several fingers resting on the screen". Fires once, then waits for every finger
    /// to leave before it can fire again.
    /// </summary>
    public sealed class HoldDetector
    {
        private readonly int fingers;
        private readonly long holdMilliseconds;
        private long? since;
        private bool fired;

        public HoldDetector(int fingers, long holdMilliseconds)
        {
            this.fingers = fingers;
            this.holdMilliseconds = holdMilliseconds;
        }

        public bool IsPending => since != null && !fired;

        /// <summary>Call on every touch report, and on a timer while <see cref="IsPending"/>.</summary>
        public bool Update(int fingersDown, long now)
        {
            if (fingersDown == 0) fired = false;

            if (fingersDown < fingers)
            {
                since = null;
                return false;
            }

            since ??= now;
            if (fired || now - since.Value < holdMilliseconds) return false;

            fired = true;
            return true;
        }
    }
}
