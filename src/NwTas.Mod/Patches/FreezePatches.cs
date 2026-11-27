using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace NwTas.Mod.Patches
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

        private static bool Prefix() => !TasInput.Frozen;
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
}
