namespace NwTas.Core.Playback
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

        public void Prepare(FrameStep step, Timeline timeline)
        {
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
