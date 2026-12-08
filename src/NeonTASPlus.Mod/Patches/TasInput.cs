using NeonTASPlus.Core.Playback;

namespace NeonTASPlus.Mod.Patches
{
    /// <summary>
    /// Static bridge to the Harmony patches (patch methods must be static). The mod fills
    /// <see cref="Feed"/> once per frame in OnLateUpdate for the next frame.
    /// </summary>
    internal static class TasInput
    {
        /// <summary>Patches do nothing until the mod is fully enabled (NeonLite registration succeeded).</summary>
        public static bool Enabled;

        public static readonly InputFeed Feed = new InputFeed();

        /// <summary>Set by the mod; samples the real controls while recording.</summary>
        public static RecordingCapture? Capturer;

        // True while Capturer reads the real devices: those reads go through the patched GameInput methods and must
        // reach the original, not be answered from the (not yet filled) feed.
        private static bool _sampling;

        /// <summary>Paused with a recording running: <c>MouseLook</c> may follow the mouse (set by the mod each frame).</summary>
        public static bool AimWhilePaused;

        /// <summary>Seconds one simulated frame lasts; the paused aim scales mouse movement by it, as a running frame would.</summary>
        public static float AimSeconds = 1f / 60f;

        /// <summary>Multiplier on the paused mouse aim (pref <c>pausedAimSpeed</c>).</summary>
        public static float AimSpeed = 1f;

        public static bool Frozen => Enabled && Feed.Frozen;
        public static bool Inject => Enabled && Feed.Inject;

        /// <summary>Recording this frame: buttons and movement come from the quantized sample, the rest stays live.</summary>
        public static bool CaptureActive => Enabled && Feed.Capture && !_sampling;

        /// <summary>First gameplay read of a recorded frame takes the sample (lazily, so it sees every press up to this moment).</summary>
        public static void EnsureCaptured()
        {
            if (!CaptureActive || Feed.CaptureReady || Capturer == null) return;
            _sampling = true;
            try
            {
                Feed.SetCaptured(Capturer.Sample());
            }
            finally
            {
                _sampling = false;
            }
        }
    }
}
