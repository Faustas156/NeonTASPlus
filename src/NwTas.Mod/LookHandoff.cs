using MelonLoader;
using NwTas.Core.Playback;

namespace NwTas.Mod
{
    /// <summary>
    /// Decides the camera aim at the moment the script hands control back to the player.
    /// keepScriptLookOnEnd = true: leave the aim exactly as the run left it. Script look lines only snap the
    /// aim on their first frame and the mouse is zeroed during playback, so the current aim is the script's
    /// last yaw/pitch plus any turns the game itself made afterwards (discard abilities, teleports) - which is
    /// what real play would have. Re-applying the last scripted angle here would undo those turns.
    /// false: restore the aim the player had on frame 0 of the level, before the script turned it.
    /// </summary>
    internal sealed class LookHandoff
    {
        private readonly MelonPreferences_Entry<bool> _keep;
        private InputSource _lastSource = InputSource.Live;
        private bool _hasStartLook;
        private float _startYaw, _startPitch;

        public LookHandoff()
        {
            MelonPreferences_Category cat = MelonPreferences.CreateCategory("NwTas", "NwTas");
            _keep = cat.CreateEntry("keepScriptLookOnEnd", true, "Keep script aim at end",
                "true: when the script ends you keep the aim it left you with. false: aim returns to where it was at level start.");
        }

        /// <summary>Remember the player's aim at frame 0 (call on level start, before any script look).</summary>
        public void OnLevelStarted() => _hasStartLook = TryGetLook(out _startYaw, out _startPitch);

        /// <summary>Call once per frame with the step about to run.</summary>
        public void Update(FrameStep next)
        {
            if (_lastSource == InputSource.Script && next.Source == InputSource.Live && !_keep.Value && _hasStartLook)
                Apply(_startYaw, _startPitch);
            _lastSource = next.Source;
        }

        private static bool TryGetLook(out float yaw, out float pitch)
        {
            yaw = pitch = 0f;
            FirstPersonDrifter d = RM.drifter;
            if (d == null || d.mouseLookX == null || d.mouseLookY == null) return false;
            yaw = d.mouseLookX.RotationX;
            pitch = d.mouseLookY.RotationY;
            return true;
        }

        private static void Apply(float yaw, float pitch)
        {
            FirstPersonDrifter d = RM.drifter;
            if (d == null || d.mouseLookX == null || d.mouseLookY == null) return;
            d.mouseLookX.SetRotationX(yaw);
            d.mouseLookY.SetRotationY(pitch);
        }
    }
}
