using System;
using System.Collections.Generic;

namespace NeonTASPlus.Core.Playback
{
    public enum TasMode
    {
        /// <summary>TAS not driving anything: normal play.</summary>
        Idle,
        /// <summary>Waiting for the mod to restart the level after a sync request.</summary>
        Syncing,
        /// <summary>Replaying script frames as fast as possible toward the sync target.</summary>
        FastForward,
        /// <summary>Replaying script frames at the chosen speed.</summary>
        Playing,
        Paused,
        /// <summary>Script finished; the player has live control with the timestep still locked.</summary>
        Live,
        /// <summary>Live control whose inputs are being captured for writing back into the script.</summary>
        Recording,
    }

    public enum InputSource
    {
        /// <summary>Let the game read the real keyboard/mouse.</summary>
        Live,
        /// <summary>Feed <see cref="Timeline"/> frame <see cref="FrameStep.Frame"/>.</summary>
        Script,
        /// <summary>Feed "nothing pressed" (used while a sync restart is loading).</summary>
        Neutral,
    }

    /// <summary>What the mod should do on this rendered frame.</summary>
    public readonly struct FrameStep
    {
        public FrameStep(bool simulate, InputSource source, int frame)
        {
            Simulate = simulate;
            Source = source;
            Frame = frame;
        }

        /// <summary>False = hold game time still (paused); true = advance exactly one timestep.</summary>
        public bool Simulate { get; }
        public InputSource Source { get; }
        public int Frame { get; }
    }

    /// <summary>Frames captured by a recording session, to be spliced into the script at <see cref="StartFrame"/>.</summary>
    public sealed class Recording
    {
        public Recording(int startFrame, IReadOnlyList<InputFrame> frames)
        {
            StartFrame = startFrame;
            Frames = frames;
        }

        public int StartFrame { get; }
        public IReadOnlyList<InputFrame> Frames { get; }
    }

    /// <summary>
    /// Engine-free TAS state machine. The mod calls <see cref="Begin"/> once per rendered frame, applies the
    /// returned <see cref="FrameStep"/>, and calls <see cref="End"/> after a simulated frame. Keeping this out
    /// of Unity means every transition (pause, advance, sync, end-of-file) is unit-tested with plain dotnet test.
    /// </summary>
    public sealed class TasController
    {
        public static readonly float[] SpeedPresets = { 1f, 0.5f, 0.25f, 0.1f };

        private readonly List<InputFrame> _recorded = new List<InputFrame>();
        private TasMode _resumeMode = TasMode.Playing;
        private bool _advanceRequested;
        private int? _syncTarget;
        private int _recordStart;
        private bool _recordFromStart;
        private bool _endPause;
        private bool _markerPause;

        public Timeline Timeline { get; private set; } = Timeline.Empty;
        public bool HasScript { get; private set; }
        public TasMode Mode { get; private set; } = TasMode.Idle;

        /// <summary>Number of simulated frames since the level (re)started (also counted during normal play).</summary>
        public int Frame { get; private set; }

        public int SpeedIndex { get; private set; }
        public float Speed => SpeedPresets[SpeedIndex];
        public int Rerecords { get; private set; }

        /// <summary>
        /// true (default): pause on the last script frame so you can inspect the end state.
        /// false: hand control straight back to the player and keep the game running.
        /// </summary>
        public bool PauseAtScriptEnd { get; set; } = true;

        /// <summary>
        /// What continuing does after a <c>pause</c> marker stopped a fast-forward. true (default): keep fast-forwarding
        /// to the next marker or the sync target. false: play at the chosen speed from there (the sync target is dropped).
        /// </summary>
        public bool ResumeFastForwardAfterPause { get; set; } = true;

        /// <summary>True while paused because the script just finished (cleared by unpause, advance or restart).</summary>
        public bool PausedAtScriptEnd => _endPause && Mode == TasMode.Paused;

        /// <summary>
        /// True while paused with a recording running (F6 pressed while paused): the mouse may move the aim so F2 can
        /// record it. Everywhere else a pause keeps the aim frozen, because the aim is simulation state.
        /// </summary>
        public bool AimWhilePaused => Mode == TasMode.Paused && _resumeMode == TasMode.Recording;

        /// <summary>True while paused on a <c>pause</c> marker (cleared by unpause, advance or restart).</summary>
        public bool PausedAtMarker => _markerPause && Mode == TasMode.Paused;

        /// <summary>Mode that unpausing returns to.</summary>
        public TasMode ResumeMode => _resumeMode;

        /// <summary>True when the mod must restart the level and then call <see cref="OnLevelStarted"/>.</summary>
        public bool NeedsRestart => Mode == TasMode.Syncing;

        /// <summary>Frame count where fast-forward stops, or null to play from the start at normal speed.</summary>
        public int? SyncTarget => _syncTarget;

        /// <summary>
        /// Load or reload a script. If one was loaded before and the inputs changed, this counts a rerecord and
        /// starts a sync: restart, fast-forward to the last breakpoint (or else the first changed frame), pause.
        /// Returns true if a sync was started.
        /// </summary>
        public bool LoadScript(Timeline timeline)
        {
            if (timeline == null) throw new ArgumentNullException(nameof(timeline));
            Timeline old = Timeline;
            bool hadScript = HasScript;
            Timeline = timeline;
            HasScript = true;
            Rerecords = Math.Max(Rerecords, timeline.Header.Rerecords);

            // While recording, the recording owns the file's future; don't restart under the player.
            if (!hadScript || IsRecording) return false;

            int diff = Timeline.FirstDifference(old, timeline);
            if (diff < 0) return false;

            Rerecords++;
            RequestSync(LastBreakpoint() ?? diff);
            return true;
        }

        /// <summary>Restart the level and replay. Null target = play from the start at the chosen speed.</summary>
        public void RequestSync(int? targetFrame)
        {
            if (!HasScript) return;
            if (Mode == TasMode.Recording) StopRecording();
            _recordFromStart = false;
            _syncTarget = targetFrame.HasValue ? Math.Max(0, targetFrame.Value) : (int?)null;
            _advanceRequested = false;
            _endPause = false;
            _markerPause = false;
            Mode = TasMode.Syncing;
        }

        /// <summary>"Play" key: replay from the start, fast-forwarding to the last breakpoint if there is one.</summary>
        public void PlayFromStart() => RequestSync(LastBreakpoint());

        /// <summary>
        /// Restart the level and record live play from frame 0 (the mod replaces the script's inputs with it).
        /// Works without a loaded script.
        /// </summary>
        public void RecordFromStart()
        {
            if (IsRecording) StopRecording();
            _recordFromStart = true;
            _syncTarget = null;
            _advanceRequested = false;
            _endPause = false;
            _markerPause = false;
            Mode = TasMode.Syncing;
        }

        /// <summary>
        /// Take the script the mod just wrote from a recording as the current one, without a rerecord or sync:
        /// the game is already in the state that script produces.
        /// </summary>
        public void AdoptRecordedScript(Timeline timeline)
        {
            Timeline = timeline ?? throw new ArgumentNullException(nameof(timeline));
            HasScript = true;
            Rerecords = Math.Max(Rerecords, timeline.Header.Rerecords);
        }

        /// <summary>The mod calls this on the first frame the level accepts input after any restart.</summary>
        public void OnLevelStarted()
        {
            Frame = 0;
            _advanceRequested = false;
            _endPause = false;
            _markerPause = false;
            switch (Mode)
            {
                case TasMode.Syncing when _recordFromStart:
                    _recordFromStart = false;
                    _recorded.Clear();
                    _recordStart = 0;
                    Mode = TasMode.Recording;
                    break;
                case TasMode.Syncing:
                    if (_syncTarget is int target)
                    {
                        if (target == 0) Pause(TasMode.Playing);
                        else Mode = TasMode.FastForward;
                    }
                    else
                    {
                        Mode = TasMode.Playing;
                    }
                    break;
                case TasMode.Recording:
                    // The level reset under the recording: the captured frames no longer line up with anything.
                    _recorded.Clear();
                    Mode = TasMode.Live;
                    break;
                case TasMode.Paused when _resumeMode == TasMode.Live || _resumeMode == TasMode.Recording:
                    _resumeMode = TasMode.Live;
                    break;
            }

            // A marker before the very first frame stops the replay before it simulates anything.
            if ((Mode == TasMode.FastForward || Mode == TasMode.Playing) && Timeline.IsPauseFrame(0))
                PauseAtMarker(Mode);
        }

        public FrameStep Begin()
        {
            switch (Mode)
            {
                case TasMode.Idle:
                case TasMode.Live:
                case TasMode.Recording:
                    return new FrameStep(true, InputSource.Live, Frame);
                case TasMode.Syncing:
                    return new FrameStep(true, InputSource.Neutral, Frame);
                case TasMode.FastForward:
                case TasMode.Playing:
                    return new FrameStep(true, InputSource.Script, Frame);
                case TasMode.Paused:
                    bool step = _advanceRequested;
                    _advanceRequested = false;
                    return new FrameStep(step, PausedSource(), Frame);
                default:
                    throw new InvalidOperationException("unknown mode " + Mode);
            }
        }

        /// <summary>
        /// Call after a simulated frame. <paramref name="liveInput"/> is what the player actually pressed this
        /// frame (only used while recording).
        /// </summary>
        public void End(InputFrame liveInput)
        {
            if (Mode == TasMode.Syncing) return;

            if (Mode == TasMode.Recording || (Mode == TasMode.Paused && _resumeMode == TasMode.Recording))
                _recorded.Add(liveInput);

            Frame++;

            switch (Mode)
            {
                case TasMode.FastForward:
                    // A sync always stops here, even with PauseAtScriptEnd off: you asked to see this point.
                    if (Frame >= Timeline.Count)
                    {
                        Pause(TasMode.Live);
                        _endPause = true;
                    }
                    else if (_syncTarget is int target && Frame >= target)
                    {
                        Pause(TasMode.Playing);
                        _markerPause = Timeline.IsPauseFrame(Frame); // landed on a marker: show it as one
                    }
                    else if (Timeline.IsPauseFrame(Frame)) PauseAtMarker(TasMode.FastForward);
                    break;
                case TasMode.Playing:
                    if (Frame < Timeline.Count)
                    {
                        if (Timeline.IsPauseFrame(Frame)) PauseAtMarker(TasMode.Playing);
                        break;
                    }
                    if (PauseAtScriptEnd)
                    {
                        Pause(TasMode.Live);
                        _endPause = true;
                    }
                    else
                    {
                        Mode = TasMode.Live;
                    }
                    break;
                case TasMode.Paused:
                    if (ReplaysScript(_resumeMode) && Frame >= Timeline.Count) _resumeMode = TasMode.Live;
                    break;
            }
        }

        public void TogglePause()
        {
            if (Mode == TasMode.Paused)
            {
                _endPause = false;
                _markerPause = false;
                Mode = _resumeMode;
                return;
            }

            if (Mode == TasMode.Syncing) return;
            Pause(Mode == TasMode.FastForward ? TasMode.Playing : Mode);
        }

        /// <summary>Pause if running; if already paused, simulate exactly one frame on the next <see cref="Begin"/>.</summary>
        public void FrameAdvance()
        {
            if (Mode == TasMode.Paused)
            {
                _advanceRequested = true;
                _endPause = false;
                _markerPause = false;
            }
            else TogglePause();
        }

        public void Slower() => SpeedIndex = Math.Min(SpeedIndex + 1, SpeedPresets.Length - 1);

        public void Faster() => SpeedIndex = Math.Max(SpeedIndex - 1, 0);

        /// <summary>
        /// Start recording from the current frame (allowed while live, while a script is replaying, or while paused
        /// anywhere in the script: the script will be cut at this frame and the recording appended, so recording
        /// during a replay takes over from it with live control). Returns false if not allowed now.
        /// </summary>
        public bool StartRecording()
        {
            bool fromPause = Mode == TasMode.Paused;
            if (!(Mode == TasMode.Live || Mode == TasMode.Playing || Mode == TasMode.FastForward || fromPause)) return false;
            _recorded.Clear();
            _recordStart = Frame;
            _endPause = false;
            if (fromPause) _resumeMode = TasMode.Recording;
            else Mode = TasMode.Recording;
            return true;
        }

        /// <summary>Stop recording and hand back the captured frames (null if not recording).</summary>
        public Recording? StopRecording()
        {
            bool recording = Mode == TasMode.Recording || (Mode == TasMode.Paused && _resumeMode == TasMode.Recording);
            if (!recording) return null;

            var result = new Recording(_recordStart, _recorded.ToArray());
            _recorded.Clear();
            if (Mode == TasMode.Recording) Mode = TasMode.Live;
            else _resumeMode = TasMode.Live;
            return result;
        }

        public bool IsRecording => Mode == TasMode.Recording || (Mode == TasMode.Paused && _resumeMode == TasMode.Recording);

        public int RecordedFrameCount => _recorded.Count;

        /// <summary>Give control back to normal play (TAS off).</summary>
        public void Stop()
        {
            StopRecording();
            _recordFromStart = false;
            Mode = TasMode.Idle;
            _advanceRequested = false;
        }

        private void Pause(TasMode resume)
        {
            _resumeMode = resume;
            Mode = TasMode.Paused;
        }

        /// <summary>Stop on a <c>pause</c> marker. A fast-forward resumes as one unless the pref says play at speed.</summary>
        private void PauseAtMarker(TasMode runningMode)
        {
            TasMode resume = runningMode;
            if (runningMode == TasMode.FastForward && (!ResumeFastForwardAfterPause || Timeline.PauseResumesAtSpeed(Frame)))
            {
                resume = TasMode.Playing;
                _syncTarget = null;
            }
            Pause(resume);
            _markerPause = true;
        }

        private static bool ReplaysScript(TasMode m) => m == TasMode.Playing || m == TasMode.FastForward;

        private InputSource PausedSource() =>
            ReplaysScript(_resumeMode) && Frame < Timeline.Count ? InputSource.Script : InputSource.Live;

        private int? LastBreakpoint()
        {
            // Sync target: the last *** or `pause fastforward` marker, whichever is later.
            IReadOnlyList<int> bps = Timeline.BreakpointFrames;
            IReadOnlyList<int> ffs = Timeline.PauseFastForwardFrames;
            int? last = bps.Count > 0 ? bps[bps.Count - 1] : (int?)null;
            if (ffs.Count > 0 && (last == null || ffs[ffs.Count - 1] > last)) last = ffs[ffs.Count - 1];
            return last;
        }
    }
}
