using System;

namespace NeonTASPlus.Core.Playback
{
    /// <summary>
    /// Real-time pacing. Game time per frame is always 1/timestep (locked elsewhere), so slowdown only
    /// lowers how many frames are rendered per real second — the simulation itself never changes.
    /// </summary>
    public static class SpeedMath
    {
        /// <summary>Value for Application.targetFrameRate; -1 means uncapped (fast-forward).</summary>
        public static int TargetFrameRate(TasMode mode, int timestep, float speed)
        {
            if (mode == TasMode.FastForward || mode == TasMode.Syncing) return -1;
            if (mode == TasMode.Paused) return timestep; // keep the HUD and keys responsive while frozen
            return Math.Max(1, (int)Math.Round(timestep * speed));
        }

        /// <summary>Seconds of game time each simulated frame advances.</summary>
        public static float FrameSeconds(int timestep) => 1f / timestep;
    }
}
