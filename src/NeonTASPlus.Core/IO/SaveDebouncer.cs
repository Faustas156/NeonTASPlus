namespace NeonTASPlus.Core.IO
{
    /// <summary>
    /// Editors often fire several change events per save (truncate, write, rename). Collect them and fire once
    /// after the file has been quiet for <see cref="QuietSeconds"/>. Times are plain seconds so this is testable.
    /// </summary>
    public sealed class SaveDebouncer
    {
        private double? _lastChange;

        public SaveDebouncer(double quietSeconds = 0.15)
        {
            QuietSeconds = quietSeconds;
        }

        public double QuietSeconds { get; }
        public bool Pending => _lastChange.HasValue;

        public void Notify(double now) => _lastChange = now;

        /// <summary>True exactly once per burst of changes, when the quiet period has passed.</summary>
        public bool TryFire(double now)
        {
            if (!_lastChange.HasValue || now - _lastChange.Value < QuietSeconds) return false;
            _lastChange = null;
            return true;
        }
    }
}
