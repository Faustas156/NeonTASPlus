using HarmonyLib;
using NwTas.Core.Playback;
using UnityEngine;

namespace NwTas.Mod
{
    /// <summary>
    /// Reads what the player really did this frame, as an <see cref="InputFrame"/> the script can replay.
    /// Called from LateUpdate while recording (the TAS isn't injecting then, so GameInput returns real devices).
    /// </summary>
    internal sealed class RecordingCapture
    {
        // The camera/motor use the smoothed angle (rotAverage*), not the raw target (rotation*); record what
        // the game actually used so the replay matches what you saw.
        private static readonly AccessTools.FieldRef<MouseLook, float> RotAverageX =
            AccessTools.FieldRefAccess<MouseLook, float>("rotAverageX");
        private static readonly AccessTools.FieldRef<MouseLook, float> RotAverageY =
            AccessTools.FieldRefAccess<MouseLook, float>("rotAverageY");

        private TasButtons _pending;

        /// <summary>
        /// Sample this frame. A press that started and ended inside one frame (easy at 0.1x, where a frame lasts
        /// ~160 ms of real time) still counts as held. Presses on frames that didn't simulate (hit-stop, game
        /// pause) carry over to the next recorded frame instead of being lost.
        /// </summary>
        public InputFrame Sample(bool frameSimulated)
        {
            GameInput? gi = Singleton<GameInput>.Instance;
            if (gi == null) return default;

            const GameInput.InputType game = GameInput.InputType.Game;
            TasButtons b = _pending;
            if (Held(gi, GameInput.GameActions.Jump)) b |= TasButtons.Jump;
            if (Held(gi, GameInput.GameActions.FireCard)) b |= TasButtons.Fire;
            if (Held(gi, GameInput.GameActions.FireCardAlt)) b |= TasButtons.Discard;
            if (Mathf.Abs(gi.GetAxis(GameInput.GameActions.SwapCard, game)) > 0.01f) b |= TasButtons.Swap;

            if (!frameSimulated)
            {
                _pending = b;
                return default;
            }
            _pending = TasButtons.None;

            float x = gi.GetAxis(GameInput.GameActions.MoveHorizontal, game);
            float y = gi.GetAxis(GameInput.GameActions.MoveVertical, game);
            float? ax = null, ay = null;
            if (IsDigital(x) && IsDigital(y))
            {
                if (x > 0) b |= TasButtons.Right; else if (x < 0) b |= TasButtons.Left;
                if (y > 0) b |= TasButtons.Forward; else if (y < 0) b |= TasButtons.Back;
            }
            else
            {
                ax = Mathf.Clamp(x, -1f, 1f);
                ay = Mathf.Clamp(y, -1f, 1f);
            }

            FirstPersonDrifter? d = RM.drifter;
            if (d == null || d.mouseLookX == null || d.mouseLookY == null)
                return new InputFrame(b, ax, ay, false, 0f, 0f);
            return new InputFrame(b, ax, ay, true, RotAverageX(d.mouseLookX), RotAverageY(d.mouseLookY));
        }

        public void Reset() => _pending = TasButtons.None;

        private static bool Held(GameInput gi, GameInput.GameActions a) =>
            gi.GetButton(a, GameInput.InputType.Game) || gi.GetButtonDown(a, GameInput.InputType.Game);

        private static bool IsDigital(float v) => v == 0f || v == 1f || v == -1f;
    }
}
