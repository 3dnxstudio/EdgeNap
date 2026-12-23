namespace EdgeNap.Core
{
    public static class NightSchedule
    {
        public const int MinutesPerDay = 24 * 60;

        /// <summary>
        /// True when <paramref name="now"/> is inside [from, to), all in minutes since midnight.
        /// The range may cross midnight. An empty range (from == to) never matches.
        /// </summary>
        public static bool Contains(int now, int from, int to)
        {
            if (from == to) return false;
            return from < to
                ? now >= from && now < to
                : now >= from || now < to;
        }
    }
}
