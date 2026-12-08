using HarmonyLib;
using NeonTASPlus.Core.Playback;

namespace NeonTASPlus.Mod.Patches
{
    /// <summary>
    /// Every gameplay read of the controls goes through GameInput.GetAxis/GetAxisRaw/GetButton/GetButtonDown/
    /// GetButtonUp(GameActions, InputType). While the TAS drives input these prefixes answer from the
    /// current <see cref="InputFrame"/> and skip the real device read. Only InputType.Game is touched, and
    /// only gameplay actions, so menus and the pause key keep working.
    /// Harmony note: returning false from a prefix skips the original method and uses __result.
    /// </summary>
    [HarmonyPatch(typeof(GameInput))]
    internal static class InputPatches
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(GameInput.GetAxis))]
        private static bool GetAxis(GameInput.GameActions __0, GameInput.InputType __1, ref float __result) =>
            !TryAxis(__0, __1, ref __result);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(GameInput.GetAxisRaw))]
        private static bool GetAxisRaw(GameInput.GameActions __0, GameInput.InputType __1, ref float __result) =>
            !TryAxis(__0, __1, ref __result);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(GameInput.GetButton))]
        private static bool GetButton(GameInput.GameActions __0, GameInput.InputType __1, ref bool __result) =>
            !TryButton(__0, __1, Edge.Held, ref __result);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(GameInput.GetButtonDown))]
        private static bool GetButtonDown(GameInput.GameActions __0, GameInput.InputType __1, ref bool __result) =>
            !TryButton(__0, __1, Edge.Pressed, ref __result);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(GameInput.GetButtonUp))]
        private static bool GetButtonUp(GameInput.GameActions __0, GameInput.InputType __1, ref bool __result) =>
            !TryButton(__0, __1, Edge.Released, ref __result);

        // Chosen inside TryButton, after a recorded frame has been sampled, so the feed fields are current.
        private enum Edge { Held, Pressed, Released }

        /// <summary>Returns true if it answered (caller skips the original).</summary>
        private static bool TryAxis(GameInput.GameActions action, GameInput.InputType type, ref float result)
        {
            if (type != GameInput.InputType.Game) return false;
            TasInput.EnsureCaptured();
            bool capture = TasInput.CaptureActive;
            if (!TasInput.Inject && !capture) return false;
            // While recording only movement is quantized; look (the mouse) and card swapping stay live.
            if (capture && action != GameInput.GameActions.MoveHorizontal && action != GameInput.GameActions.MoveVertical) return false;
            InputFrame f = TasInput.Feed.Frame;
            switch (action)
            {
                case GameInput.GameActions.MoveHorizontal:
                    f.ResolveMove(TasInput.Feed.AimYaw, out float mx, out _);
                    result = mx;
                    return true;
                case GameInput.GameActions.MoveVertical:
                    f.ResolveMove(TasInput.Feed.AimYaw, out _, out float my);
                    result = my;
                    return true;
                case GameInput.GameActions.SwapCard: result = f.Has(TasButtons.Swap) ? 1f : 0f; return true;
                // Look is applied as absolute yaw/pitch in LookPatches; the mouse must not add to it.
                case GameInput.GameActions.LookHorizontal:
                case GameInput.GameActions.LookVertical: result = 0f; return true;
                default: return false;
            }
        }

        private static bool TryButton(GameInput.GameActions action, GameInput.InputType type, Edge edge, ref bool result)
        {
            if (type != GameInput.InputType.Game) return false;
            TasInput.EnsureCaptured();
            bool capture = TasInput.CaptureActive;
            if (!TasInput.Inject && !capture) return false;
            TasButtons b;
            switch (action)
            {
                case GameInput.GameActions.Jump: b = TasButtons.Jump; break;
                case GameInput.GameActions.FireCard: b = TasButtons.Fire; break;
                case GameInput.GameActions.FireCardAlt: b = TasButtons.Discard; break;
                // Swap, restart and aim assist stay live while recording; the script replays the same way for them as before.
                case GameInput.GameActions.SwapCard when !capture: b = TasButtons.Swap; break;
                case GameInput.GameActions.Restart when !capture: b = TasButtons.Restart; break;
                case GameInput.GameActions.AutoAim when !capture: result = false; return true; // aim assist would bend scripted look
                default: return false;
            }
            InputFeed feed = TasInput.Feed;
            TasButtons source = edge == Edge.Held ? feed.Frame.Buttons : edge == Edge.Pressed ? feed.Pressed : feed.Released;
            result = (source & b) != 0;
            return true;
        }
    }
}
