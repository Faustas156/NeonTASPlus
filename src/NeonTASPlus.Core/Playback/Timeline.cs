using System;
using System.Collections.Generic;
using NeonTASPlus.Core.Script;

namespace NeonTASPlus.Core.Playback
{
    /// <summary>
    /// A script expanded to one resolved <see cref="InputFrame"/> per simulated frame, with sticky look applied.
    /// Expanding once up front keeps per-frame lookups allocation-free and O(1) inside the game loop.
    /// </summary>
    public sealed class Timeline
    {
        private readonly InputFrame[] _frames;
        private readonly int[] _frameToLine;
        private readonly bool[] _lookSet;

        private Timeline(ScriptHeader header, InputFrame[] frames, int[] frameToLine, bool[] lookSet,
            IReadOnlyList<int> breakpoints, IReadOnlyList<int> pauses, IReadOnlyCollection<int> pauseSpeed, IReadOnlyList<int> pauseFastForward)
        {
            Header = header;
            _frames = frames;
            _frameToLine = frameToLine;
            _lookSet = lookSet;
            BreakpointFrames = breakpoints;
            PauseFrames = pauses;
            _pauseSpeed = new HashSet<int>(pauseSpeed);
            PauseFastForwardFrames = pauseFastForward;
        }

        private readonly HashSet<int> _pauseSpeed;

        /// <summary>Frames of <c>pause fastforward</c> markers (ascending): sync targets, like breakpoints.</summary>
        public IReadOnlyList<int> PauseFastForwardFrames { get; }

        /// <summary>True if the <c>pause</c> marker at <paramref name="frame"/> asked to resume at normal speed.</summary>
        public bool PauseResumesAtSpeed(int frame) => _pauseSpeed.Contains(frame);

        /// <summary>Frames (ascending) where every replay stops, fast-forward included: one entry per <c>pause</c> line.</summary>
        public IReadOnlyList<int> PauseFrames { get; }

        /// <summary>First <c>pause</c> marker frame strictly after <paramref name="frame"/>, or null if none is left.</summary>
        public int? NextPauseFrame(int frame)
        {
            for (int i = 0; i < PauseFrames.Count; i++)
                if (PauseFrames[i] > frame) return PauseFrames[i];
            return null;
        }

        /// <summary>True if a <c>pause</c> marker sits before frame <paramref name="frame"/> (that many frames done).</summary>
        public bool IsPauseFrame(int frame)
        {
            for (int i = 0; i < PauseFrames.Count; i++)
            {
                if (PauseFrames[i] == frame) return true;
                if (PauseFrames[i] > frame) return false;
            }
            return false;
        }

        /// <summary>
        /// True on the first frame of a line that gives yaw/pitch: the aim snaps there and is then left alone,
        /// so turns the game makes itself (discard abilities, teleports) survive, as in real play.
        /// </summary>
        public bool LookSetAt(int frame) => frame >= 0 && frame < _lookSet.Length && _lookSet[frame];

        public ScriptHeader Header { get; }
        public int Count => _frames.Length;
        public IReadOnlyList<int> BreakpointFrames { get; }

        public InputFrame this[int frame] => _frames[frame];

        /// <summary>1-based source line that produced <paramref name="frame"/>, or 0 if out of range.</summary>
        public int LineOf(int frame) => frame >= 0 && frame < _frameToLine.Length ? _frameToLine[frame] : 0;

        /// <summary>Button went from up to down on this frame (what GetButtonDown must return).</summary>
        public bool Pressed(int frame, TasButtons b) => _frames[frame].Has(b) && (frame == 0 || !_frames[frame - 1].Has(b));

        /// <summary>Button went from down to up on this frame (what GetButtonUp must return).</summary>
        public bool Released(int frame, TasButtons b) => !_frames[frame].Has(b) && frame > 0 && _frames[frame - 1].Has(b);

        public static Timeline Empty { get; } =
            new Timeline(new ScriptHeader(), Array.Empty<InputFrame>(), Array.Empty<int>(), Array.Empty<bool>(), Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>());

        public static Timeline Build(TasScript script)
        {
            long total = 0;
            foreach (InputLine l in script.Lines) total += l.Count;
            if (total > int.MaxValue) throw new ArgumentException("script too long", nameof(script));

            var frames = new InputFrame[total];
            var lineMap = new int[total];
            var lookSet = new bool[total];
            bool hasLook = false;
            float yaw = 0f, pitch = 0f;
            int f = 0;

            foreach (InputLine l in script.Lines)
            {
                bool setsLook = l.Yaw.HasValue && l.Pitch.HasValue;
                if (setsLook)
                {
                    hasLook = true;
                    yaw = l.Yaw.GetValueOrDefault();
                    pitch = l.Pitch.GetValueOrDefault();
                    lookSet[f] = true;
                }

                var frame = new InputFrame(l.Buttons, l.AnalogX, l.AnalogY, hasLook, yaw, pitch, l.HeadingDeg, l.HeadingMag);
                for (int i = 0; i < l.Count; i++, f++)
                {
                    frames[f] = frame;
                    lineMap[f] = l.LineNumber;
                }
            }

            return new Timeline(script.Header, frames, lineMap, lookSet, script.BreakpointFrames, script.PauseFrames, script.PauseSpeedFrames, script.PauseFastForwardFrames);
        }

        /// <summary>Build directly from frames (used by the importer and recorder); look snaps where it changes.</summary>
        public static Timeline FromFrames(ScriptHeader header, IReadOnlyList<InputFrame> frames)
        {
            var arr = new InputFrame[frames.Count];
            var lookSet = new bool[frames.Count];
            for (int i = 0; i < arr.Length; i++)
            {
                arr[i] = frames[i];
                lookSet[i] = arr[i].HasLook && (i == 0 || !arr[i - 1].HasLook ||
                                                arr[i - 1].Yaw != arr[i].Yaw || arr[i - 1].Pitch != arr[i].Pitch);
            }
            return new Timeline(header, arr, new int[arr.Length], lookSet, Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>());
        }

        /// <summary>
        /// First frame index whose input differs between the two timelines (including one being longer),
        /// 0 if the header changes the simulation, or -1 if they replay identically.
        /// </summary>
        public static int FirstDifference(Timeline oldTl, Timeline newTl)
        {
            if (!oldTl.Header.SimulationEquals(newTl.Header)) return 0;

            int common = Math.Min(oldTl.Count, newTl.Count);
            for (int i = 0; i < common; i++)
                if (oldTl._frames[i] != newTl._frames[i] || oldTl._lookSet[i] != newTl._lookSet[i]) return i;

            return oldTl.Count == newTl.Count ? -1 : common;
        }
    }
}
