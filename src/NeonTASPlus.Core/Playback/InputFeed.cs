namespace NeonTASPlus.Core.Playback
{
    /// <summary>
    /// What the game should see on one rendered frame. <see cref="Prepare"/> runs once per frame; the mod's
    /// input patches then only read these fields.
    ///
    /// Press/release edges (GetButtonDown/Up) are delivered only on the first rendered frame that simulates a
    /// given script frame. If game time doesn't move on that frame (hit-stop, the game's own pause), the same
    /// script frame repeats held-only, like a player who pressed once, so nothing fires twice.
    /// </summary>
    public sealed class InputFeed
    {
        private int _lastEdgeFrame = -1;

        /// <summary>TAS pause: input-reading gameplay Updates should be skipped entirely.</summary>
        public bool Frozen { get; private set; }

        /// <summary>True when the TAS (script or neutral) drives gameplay input instead of the real devices.</summary>
        public bool Inject { get; private set; }

        public InputFrame Frame { get; private set; }
        public TasButtons Pressed { get; private set; }
        public TasButtons Released { get; private set; }

        /// <summary>Snap the aim to <see cref="Frame"/>'s yaw/pitch this frame (first simulation of a look line).</summary>
        public bool ApplyLook { get; private set; }

        /// <summary>Forget which frame already delivered its edges (call when the level restarts).</summary>
        public void ResetEdges() => _lastEdgeFrame = -1;

        /// <summary>
        /// Aim yaw (degrees) a <c>dir=</c> heading is measured against this frame: the scripted yaw when the frame snaps
        /// the look, else the aim the game ended the previous frame with. Fixed here so it never depends on whether
        /// the look or the movement component updates first.
        /// </summary>
        public float AimYaw { get; private set; }

        /// <param name="currentYaw">The game's current aim yaw, read before this call.</param>
        public void Prepare(FrameStep step, Timeline timeline, float currentYaw = 0f)
        {
            PrepareFrame(step, timeline);
            AimYaw = ApplyLook ? Frame.Yaw : currentYaw;
        }

        /// <summary>
        /// True while recording a simulated frame: the game reads the player's real controls, but buttons and movement
        /// are quantized to one value per simulated frame (<see cref="SetCaptured"/>) so the game sees exactly what
        /// the recording will replay. Look and card swapping stay live.
        /// </summary>
        public bool Capture { get; private set; }

        /// <summary>True once this rendered frame's controls were sampled (the first gameplay read does it, lazily).</summary>
        public bool CaptureReady { get; private set; }

        private int _captureIndex;
        private TasButtons _capturePrevious;

        /// <summary>
        /// Start capturing for simulated frame <paramref name="frameIndex"/> (call after <see cref="Prepare"/>).
        /// <paramref name="previousButtons"/> are the buttons of the frame before it as the script will replay them.
        /// </summary>
        public void BeginCapture(int frameIndex, TasButtons previousButtons)
        {
            Capture = true;
            CaptureReady = false;
            _captureIndex = frameIndex;
            _capturePrevious = previousButtons;
        }

        /// <summary>
        /// Install the sampled controls for this rendered frame. Edges (what GetButtonDown/Up return) come from comparing
        /// with the previous recorded frame, once per frame index, exactly like script playback: a release and re-press
        /// inside one frame is one continuous hold to the game now, and to the replay later.
        /// </summary>
        public void SetCaptured(InputFrame sampled)
        {
            Frame = sampled;
            CaptureReady = true;
            if (_captureIndex == _lastEdgeFrame) return;
            _lastEdgeFrame = _captureIndex;
            Pressed = sampled.Buttons & ~_capturePrevious;
            Released = _capturePrevious & ~sampled.Buttons;
        }

        private void PrepareFrame(FrameStep step, Timeline timeline)
        {
            Capture = false;
            CaptureReady = false;
            Frozen = !step.Simulate;
            Pressed = TasButtons.None;
            Released = TasButtons.None;
            ApplyLook = false;
            Frame = default;
            Inject = step.Source != InputSource.Live;

            if (step.Source != InputSource.Script) return;

            int f = step.Frame;
            if (f >= timeline.Count) return;

            if (Frozen)
            {
                // Readers are skipped while frozen; anything that still asks (coroutines) sees the last
                // simulated frame held.
                if (f > 0) Frame = timeline[f - 1];
                return;
            }

            Frame = timeline[f];
            if (f == _lastEdgeFrame) return;

            _lastEdgeFrame = f;
            TasButtons prev = f > 0 ? timeline[f - 1].Buttons : TasButtons.None;
            Pressed = Frame.Buttons & ~prev;
            Released = prev & ~Frame.Buttons;
            ApplyLook = timeline.LookSetAt(f);
        }
    }
}
