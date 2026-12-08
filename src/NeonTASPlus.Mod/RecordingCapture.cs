using System;
using System.Collections.Generic;
using HarmonyLib;
using MelonLoader;
using NeonTASPlus.Core.Playback;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonTASPlus.Mod
{
    /// <summary>
    /// Reads what the player really did as an <see cref="InputFrame"/> the script can replay.
    /// While recording, the game is fed exactly the buttons and movement this class samples (see
    /// <see cref="InputFeed.Capture"/>), so a recording replays the way it was played. Look stays live; the
    /// aim the game used is attached when the frame is completed in LateUpdate.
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
        private TasButtons _previous;
        private InputFrame _sample;
        private bool _hasSample;

        /// <summary>Buttons of the last recorded frame (what the replay compares the next frame's presses against).</summary>
        public TasButtons Previous => _previous;

        /// <summary>A new rendered frame: forget this frame's sample so the next read takes a fresh one.</summary>
        public void BeginRender() => _hasSample = false;

        /// <summary>
        /// Sample this rendered frame's buttons and movement (once per frame; later calls return the same value).
        /// A press that started and ended inside one frame (easy at 0.1x, where a frame lasts ~160 ms of real
        /// time) still counts as held, and presses on frames that didn't simulate (hit-stop, game pause) carry
        /// over to the next recorded frame instead of being lost.
        /// Must read the real devices: the caller keeps the input patches out of the way while this runs.
        /// </summary>
        public InputFrame Sample()
        {
            if (_hasSample) return _sample;

            GameInput? gi = Singleton<GameInput>.Instance;
            if (gi == null) return default;

            TasButtons b = _pending;
            if (Held(gi, GameInput.GameActions.Jump)) b |= TasButtons.Jump;
            if (Held(gi, GameInput.GameActions.FireCard)) b |= TasButtons.Fire;
            if (Held(gi, GameInput.GameActions.FireCardAlt)) b |= TasButtons.Discard;
            if (Mathf.Abs(Axis(gi, GameInput.GameActions.SwapCard)) > 0.01f) b |= TasButtons.Swap;

            float x = Axis(gi, GameInput.GameActions.MoveHorizontal);
            float y = Axis(gi, GameInput.GameActions.MoveVertical);
            float? ax = null, ay = null;
            // Keyboard diagonals read 0.7071 on both axes; write them as W,D etc. so the file stays readable.
            if (InputFrame.TrySnapKeyboard(x, y, out TasButtons moveKeys))
            {
                b |= moveKeys;
            }
            else
            {
                ax = Mathf.Clamp(x, -1f, 1f);
                ay = Mathf.Clamp(y, -1f, 1f);
            }

            _sample = new InputFrame(b, ax, ay, false, 0f, 0f);
            _hasSample = true;
            return _sample;
        }

        /// <summary>
        /// Close out this rendered frame. Returns the frame to record, or default if game time didn't move
        /// (the sampled presses are kept for the next frame that does).
        /// </summary>
        public InputFrame Complete(bool frameSimulated)
        {
            InputFrame s = Sample();
            if (!frameSimulated)
            {
                _pending = s.Buttons;
                return default;
            }

            _pending = TasButtons.None;
            _previous = s.Buttons;
            if (!TryReadAim(out float yaw, out float pitch)) return s;
            return new InputFrame(s.Buttons, s.AnalogX, s.AnalogY, true, yaw, pitch);
        }

        /// <summary>The aim the game is using right now (the smoothed angle), or false outside gameplay.</summary>
        public static bool TryReadAim(out float yaw, out float pitch)
        {
            yaw = pitch = 0f;
            FirstPersonDrifter? d = RM.drifter;
            if (d == null || d.mouseLookX == null || d.mouseLookY == null) return false;
            yaw = RotAverageX(d.mouseLookX);
            pitch = RotAverageY(d.mouseLookY);
            return true;
        }

        /// <summary>Start a recording. <paramref name="previousButtons"/> are the buttons of the script frame just before it.</summary>
        public void Reset(TasButtons previousButtons = TasButtons.None)
        {
            _pending = TasButtons.None;
            _previous = previousButtons;
            _hasSample = false;
        }

        private readonly HashSet<GameInput.GameActions> _warned = new HashSet<GameInput.GameActions>();

        /// <summary>
        /// Held, or pressed this frame. A button bound to the mouse wheel (the game lets you bind Jump to it) makes the
        /// game's own GetButton throw InvalidOperationException while the wheel is the last control used: the wheel is
        /// a 2D control it can't read as a button. That is not "not pressed", and it must not escape into the frame
        /// driver (it froze the frame counter). Fall back to "did the wheel move this frame".
        /// </summary>
        private bool Held(GameInput gi, GameInput.GameActions a)
        {
            bool held = false, failed = false;
            try
            {
                held = gi.GetButton(a, GameInput.InputType.Game);
            }
            catch (InvalidOperationException e)
            {
                failed = true;
                WarnOnce(a, e);
            }

            try
            {
                held |= gi.GetButtonDown(a, GameInput.InputType.Game);
            }
            catch (InvalidOperationException e)
            {
                failed = true;
                WarnOnce(a, e);
            }

            return held || (failed && ScrolledThisFrame());
        }

        /// <summary>An axis read with the same wheel problem as <see cref="Held"/>: a wheel binding that can't be read as a float.</summary>
        private float Axis(GameInput gi, GameInput.GameActions a)
        {
            try
            {
                return gi.GetAxis(a, GameInput.InputType.Game);
            }
            catch (InvalidOperationException e)
            {
                WarnOnce(a, e);
                Mouse? mouse = Mouse.current;
                return a == GameInput.GameActions.SwapCard && mouse != null ? mouse.scroll.ReadValue().y : 0f;
            }
        }

        private static bool ScrolledThisFrame()
        {
            Mouse? mouse = Mouse.current;
            return mouse != null && mouse.scroll.ReadValue() != Vector2.zero;
        }

        private void WarnOnce(GameInput.GameActions a, InvalidOperationException e)
        {
            if (!_warned.Add(a)) return;
            MelonLogger.Warning($"Reading {a} threw ({e.Message}). Treating the mouse wheel as that button while recording.");
        }
    }
}
