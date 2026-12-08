using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NeonTASPlus.Mod.Patches
{
    /// <summary>
    /// A TAS pause sets timeScale to 0, but Unity still calls every Update. These components read the controls
    /// in Update (found by scanning the game for GameInput calls), so while frozen their Update is skipped:
    /// otherwise a queued jump/fire could be overwritten or fire again during the pause, making a paused
    /// replay differ from an unpaused one.
    /// </summary>
    [HarmonyPatch]
    internal static class FreezePatches
    {
        // Stacked [HarmonyPatch(type, "Update")] attributes would merge into ONE target, so list them here.
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(FirstPersonDrifter), "Update");
            yield return AccessTools.Method(typeof(MechController), "Update");
            yield return AccessTools.Method(typeof(MouseLook), "Update");
            yield return AccessTools.Method(typeof(TargetAssist), "Update");
            yield return AccessTools.Method(typeof(HeadBob), "Update");
            yield return AccessTools.Method(typeof(EvilEye), "Update");
        }

        // One exception to the freeze: while paused with a recording running, the mouse aims (MouseLook only), so F2
        // can record the aim you set. The game's own MouseLook.Update can't do it (it multiplies the mouse by
        // Time.deltaTime and zeroes it below timeScale 0.1), so PausedAim does the same job with the fixed frame time.
        private static bool Prefix(object __instance)
        {
            if (!TasInput.Frozen)
            {
                PausedAim.Release();
                return true;
            }
            if (TasInput.AimWhilePaused && __instance is MouseLook look) PausedAim.Apply(look, TasInput.AimSeconds, TasInput.AimSpeed);
            return false;
        }
    }

    /// <summary>
    /// Mouse aim while the TAS is paused and recording. Mirrors what MouseLook.Update does for a mouse (add the
    /// look axes times one frame of time to the pending rotation, then apply it), minus the parts that need time to
    /// pass; the smoothing history is refilled so the next simulated frame starts from exactly this aim.
    /// </summary>
    internal static class PausedAim
    {
        private static readonly AccessTools.FieldRef<MouseLook, float> AmountX =
            AccessTools.FieldRefAccess<MouseLook, float>("rotAmountX");
        private static readonly AccessTools.FieldRef<MouseLook, float> AmountY =
            AccessTools.FieldRefAccess<MouseLook, float>("rotAmountY");

        private static readonly AccessTools.FieldRef<FirstPersonDrifter, Transform> CameraHolder =
            AccessTools.FieldRefAccess<FirstPersonDrifter, Transform>("m_cameraHolder");
        private static readonly AccessTools.FieldRef<MouseLook, Quaternion> OriginalRotation =
            AccessTools.FieldRefAccess<MouseLook, Quaternion>("originalRotation");
        private static readonly AccessTools.FieldRef<FirstPersonDrifter, Quaternion> MotorRotation =
            AccessTools.FieldRefAccess<FirstPersonDrifter, Quaternion>("m_motorRotation");
        private static readonly AccessTools.FieldRef<FirstPersonDrifter, Quaternion> CameraRotationX =
            AccessTools.FieldRefAccess<FirstPersonDrifter, Quaternion>("m_cameraRotationX");
        private static readonly AccessTools.FieldRef<FirstPersonDrifter, Quaternion> CameraRotationY =
            AccessTools.FieldRefAccess<FirstPersonDrifter, Quaternion>("m_cameraRotationY");

        // Private in the game; a delegate avoids reflection-invoke allocations on every rendered frame.
        private static readonly Action<MouseLook, bool> UpdateRotation = (Action<MouseLook, bool>)Delegate.CreateDelegate(
            typeof(Action<MouseLook, bool>), AccessTools.Method(typeof(MouseLook), "UpdateRotation", new[] { typeof(bool) }));

        private static bool _hasBaseline;
        private static Quaternion _baseline;
        private static int _releaseFrame = -10;

        /// <summary>True while the player transform is turned for the paused aim, and for the frame after it is put back.</summary>
        public static bool TransformTurned => _hasBaseline || Time.frameCount <= _releaseFrame + 1;

        /// <summary>
        /// Undo what the paused aim did to the player transform: called on every non-frozen frame (cheap no-op when
        /// nothing was changed), so a simulated frame, F1 resume or F6 stop always starts from the game's normal state.
        /// </summary>
        public static void Release()
        {
            if (!_hasBaseline) return;
            _hasBaseline = false;
            _releaseFrame = Time.frameCount;
            FirstPersonDrifter? d = RM.drifter;
            if (d == null || d.Motor == null) return;
            d.Motor.SetRotation(_baseline, true);
            Transform? holder = CameraHolder(d);
            if (holder != null && holder.parent != null) holder.parent.localRotation = CameraRotationX(d);
        }

        public static void Apply(MouseLook look, float frameSeconds, float speed)
        {
            GameInput? gi = Singleton<GameInput>.Instance;
            FirstPersonDrifter? d = RM.drifter;
            if (gi == null || d == null) return;

            float scale = frameSeconds * speed;
            AmountX(look) += gi.GetAxisRaw(GameInput.GameActions.LookHorizontal, GameInput.InputType.Game) * scale;
            AmountY(look) += gi.GetAxisRaw(GameInput.GameActions.LookVertical, GameInput.InputType.Game) * scale;

            bool alive = RM.mechController != null && RM.mechController.GetIsAlive();
            UpdateRotation(look, alive);

            // SetRotationX/Y refill the smoothing history with the new angle so the next simulated frame starts
            // exactly here. They also write the camera quaternion, and SetRotationY uses the opposite pitch axis to
            // UpdateRotation (Vector3.right vs left), which mirrored the view. So UpdateRotation runs again after
            // them: its result (rotation == average while time is frozen) is the one the game itself would show.
            if (look == d.mouseLookX)
            {
                look.SetRotationX(look.RotationX);
                UpdateRotation(look, alive);
                // Yaw turns the whole player, and the character motor owns that transform, so the picture only turns
                // while paused if the transform itself is rotated: SetRotation is the game's own teleport call.
                // BUT in normal play the transform stays at yaw 0 and the yaw lives in the camera chain (seen in a per-frame log),
                // so the unturned transform is remembered and put back by Release before any simulated frame runs;
                // otherwise the recording's physics and camera would run under a rotation the replay never has.
                if (d.Motor != null)
                {
                    if (!_hasBaseline)
                    {
                        _baseline = d.Motor.TransientRotation;
                        _hasBaseline = true;
                    }
                    d.Motor.SetRotation(MotorRotation(d), true);
                }
            }
            else if (look == d.mouseLookY)
            {
                look.SetRotationY(look.RotationY);
                UpdateRotation(look, alive);
                // The game's pitch formula (UpdateRotation): original * AngleAxis(pitch, left). Written out here as
                // the last word on the camera pitch: SetRotationY's version uses the opposite axis, and the view
                // showed up and down swapped (same HUD pitch, mirrored picture) while it was the one that stuck.
                CameraRotationY(d) = OriginalRotation(look) * Quaternion.AngleAxis(look.RotationY, Vector3.left);
            }

            // UpdateRotation only stores the new aim as quaternions on the drifter; the tail of
            // FirstPersonDrifter.Update (skipped while frozen) is what copies them onto the camera transforms,
            // so without this the numbers change but the picture stays put.
            Transform? holder = CameraHolder(d);
            if (holder != null)
            {
                holder.localRotation = CameraRotationY(d);
                // While the transform carries the yaw (above) the camera parent must not repeat it (that doubled the
                // view); it gets its normal yaw-carrying rotation back in Release.
                if (holder.parent != null) holder.parent.localRotation = _hasBaseline ? OriginalRotation(d.mouseLookX) : CameraRotationX(d);
            }
        }
    }

    /// <summary>
    /// Scripted look: on the first frame of a line that gives yaw/pitch, set the aim *before* MouseLook.Update.
    /// SetRotationX/Y refill the mouse-smoothing history with the new angle, then Update (with zero mouse
    /// input from InputPatches) applies it to both the movement motor and the camera on this same frame.
    /// (Setting it after Update would turn the motor now but the camera one frame later.)
    /// Between snaps the aim is left alone, so turns the game makes itself (discard abilities, teleports) stay.
    /// </summary>
    [HarmonyPatch(typeof(MouseLook), "Update")]
    internal static class LookPatches
    {
        [HarmonyPrefix]
        private static void ApplyScriptedLook(MouseLook __instance)
        {
            if (!TasInput.Inject || TasInput.Frozen || !TasInput.Feed.ApplyLook) return;
            var f = TasInput.Feed.Frame;

            FirstPersonDrifter d = RM.drifter;
            if (d == null) return;
            if (__instance == d.mouseLookX) __instance.SetRotationX(f.Yaw);
            else if (__instance == d.mouseLookY) __instance.SetRotationY(f.Pitch);
        }
    }

    /// <summary>
    /// The card/input HUD (UISway) sways by how far the player transform's yaw moved since its last Update. In normal
    /// play that transform never turns, so the HUD never sways sideways; the paused aim turns it (and Release turns it
    /// back), which pushed the HUD sideways. Re-reading the yaw before UISway runs makes those turns invisible to it.
    /// </summary>
    [HarmonyPatch(typeof(UISway), "Update")]
    internal static class UiSwayPatch
    {
        private static readonly AccessTools.FieldRef<UISway, float> LastRotationX =
            AccessTools.FieldRefAccess<UISway, float>("_lastRotationX");
        private static readonly AccessTools.FieldRef<UISway, Transform> RotationSourceX =
            AccessTools.FieldRefAccess<UISway, Transform>("rotationSourceX");

        [HarmonyPrefix]
        private static void IgnorePausedAimTurn(UISway __instance)
        {
            if (!PausedAim.TransformTurned) return;
            Transform? source = RotationSourceX(__instance);
            if (source != null) LastRotationX(__instance) = source.eulerAngles.y;
        }
    }
}
