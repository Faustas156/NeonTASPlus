using System;
using System.IO;
using MelonLoader;
using NeonTASPlus.Core.IO;

namespace NeonTASPlus.Mod
{
    /// <summary>
    /// Notices when the script file is saved. Polls the last-write time a few times per second on the main
    /// thread instead of using FileSystemWatcher: the watcher raises events on a background thread (Unity APIs
    /// are main-thread only), fires several times per save, and misses some editors' save styles.
    /// Our own write-backs (rerecord count) are remembered so they don't trigger a reload.
    /// </summary>
    internal sealed class ScriptWatcher
    {
        private const double PollSeconds = 0.25;

        private readonly SaveDebouncer _debounce = new SaveDebouncer();
        private readonly MelonLogger.Instance _log;
        private double _nextPoll;
        private DateTime _lastSeenWrite;
        private bool _warned;

        public ScriptWatcher(MelonLogger.Instance log)
        {
            _log = log;
        }

        /// <summary>Start watching from the file's current state (call after loading it).</summary>
        public void Reset(string path) => _lastSeenWrite = SafeWriteTime(path);

        /// <summary>Call after we wrote the file ourselves.</summary>
        public void MarkSelfWrite(string path) => _lastSeenWrite = SafeWriteTime(path);

        /// <summary>True once per save, after the file has been quiet briefly.</summary>
        public bool Poll(string path, double now)
        {
            if (now >= _nextPoll)
            {
                _nextPoll = now + PollSeconds;
                DateTime t = SafeWriteTime(path);
                if (t != _lastSeenWrite)
                {
                    _lastSeenWrite = t;
                    _debounce.Notify(now);
                }
            }
            return _debounce.TryFire(now);
        }

        private DateTime SafeWriteTime(string path)
        {
            try
            {
                return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            }
            catch (IOException e)
            {
                WarnOnce(e);
                return _lastSeenWrite;
            }
            catch (UnauthorizedAccessException e)
            {
                WarnOnce(e);
                return _lastSeenWrite;
            }
        }

        private void WarnOnce(Exception e)
        {
            if (_warned) return;
            _warned = true;
            _log.Warning("Could not check the script file for changes: " + e.Message);
        }
    }
}
