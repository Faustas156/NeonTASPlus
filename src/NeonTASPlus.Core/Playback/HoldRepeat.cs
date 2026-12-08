using System;

namespace NeonTASPlus.Core.Playback
{
    /// <summary>
    /// Key auto-repeat in real time: fires once on press, then after the key has been held for
    /// <see cref="HoldDelay"/> seconds keeps firing once per <c>interval</c> until it is released.
    /// Used for "hold F2 to keep frame-advancing".
    /// </summary>
    public sealed class HoldRepeat
    {
        private bool _wasDown;
        private double _nextAt;

        public HoldRepeat(double holdDelay)
        {
            HoldDelay = Math.Max(0, holdDelay);
        }

        public double HoldDelay { get; set; }

        /// <summary>True while the key has been held long enough to be repeating.</summary>
        public bool Repeating { get; private set; }

        /// <param name="down">Is the key held right now.</param>
        /// <param name="now">Real time in seconds (any monotonic clock).</param>
        /// <param name="interval">Seconds between repeats once repeating; 0 = every call.</param>
        /// <returns>True when the action should fire this call.</returns>
        public bool Update(bool down, double now, double interval)
        {
            if (!down)
            {
                _wasDown = false;
                Repeating = false;
                return false;
            }

            if (!_wasDown)
            {
                _wasDown = true;
                _nextAt = now + HoldDelay;
                return true;
            }

            if (now < _nextAt) return false;

            Repeating = true;
            // Schedule from the previous slot so the average rate stays exact; at most one fire per call,
            // so a hitch never turns into a burst of catch-up advances.
            _nextAt = Math.Max(_nextAt + Math.Max(0, interval), now);
            return true;
        }
    }
}
