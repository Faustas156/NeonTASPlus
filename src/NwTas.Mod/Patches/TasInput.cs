using NwTas.Core.Playback;

namespace NwTas.Mod.Patches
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

        public static bool Frozen => Enabled && Feed.Frozen;
        public static bool Inject => Enabled && Feed.Inject;
    }
}
