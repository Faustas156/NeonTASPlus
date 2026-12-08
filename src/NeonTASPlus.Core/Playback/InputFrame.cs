using System;

namespace NeonTASPlus.Core.Playback
{
    /// <summary>Digital buttons the TAS can press. Movement keys only matter when no analog move is given.</summary>
    [Flags]
    public enum TasButtons
    {
        None = 0,
        Forward = 1 << 0,   // W
        Left = 1 << 1,      // A
        Back = 1 << 2,      // S
        Right = 1 << 3,     // D
        Jump = 1 << 4,      // J
        Fire = 1 << 5,      // F  (GameActions.FireCard)
        Discard = 1 << 6,   // Q  (GameActions.FireCardAlt)
        Swap = 1 << 7,      // E  (GameActions.SwapCard axis)
        Restart = 1 << 8,   // R
    }

    /// <summary>
    /// Fully resolved input for one simulated frame. Look is absolute degrees and already
    /// carried forward from earlier lines; <see cref="HasLook"/> is false until the script first sets it.
    /// </summary>
    public readonly struct InputFrame : IEquatable<InputFrame>
    {
        public const TasButtons MoveMask = TasButtons.Forward | TasButtons.Left | TasButtons.Back | TasButtons.Right;

        /// <summary>What a keyboard gives per axis when two movement keys are held (the game normalizes the pair).</summary>
        public const float DiagonalAxis = 0.70710678f;

        public InputFrame(TasButtons buttons, float? analogX, float? analogY, bool hasLook, float yaw, float pitch,
            float? headingDeg = null, float headingMag = 1f)
        {
            Buttons = buttons;
            AnalogX = analogX;
            AnalogY = analogY;
            HasLook = hasLook;
            Yaw = hasLook ? yaw : 0f;
            Pitch = hasLook ? pitch : 0f;
            HeadingDeg = headingDeg;
            HeadingMag = headingDeg.HasValue ? headingMag : 1f;
        }

        public TasButtons Buttons { get; }

        /// <summary>Explicit analog move (from <c>mv=x,y</c> or an import); null means "derive from WASD".</summary>
        public float? AnalogX { get; }
        public float? AnalogY { get; }

        /// <summary>
        /// World-space move heading in degrees (from <c>dir=deg[,mag]</c>), same convention as yaw: <c>dir=yaw</c> is
        /// straight ahead. Null means no heading. It is turned into local axes with the aim of the frame, see <see cref="ResolveMove"/>.
        /// </summary>
        public float? HeadingDeg { get; }
        public float HeadingMag { get; }

        public bool HasLook { get; }
        public float Yaw { get; }
        public float Pitch { get; }

        /// <summary>GameActions.MoveHorizontal value: analog if given, else D minus A.</summary>
        public float MoveX => AnalogX ?? KeyAxis(Has(TasButtons.Right), Has(TasButtons.Left), Has(TasButtons.Forward) != Has(TasButtons.Back));

        /// <summary>GameActions.MoveVertical value: analog if given, else W minus S.</summary>
        public float MoveY => AnalogY ?? KeyAxis(Has(TasButtons.Forward), Has(TasButtons.Back), Has(TasButtons.Right) != Has(TasButtons.Left));

        // Two movement keys at once give 0.7071 on each axis on a real keyboard, so key diagonals replay as that
        // (recordings write them as W,D and must read back identically to what the live game saw).
        private static float KeyAxis(bool plus, bool minus, bool otherAxisActive)
        {
            float v = (plus ? 1f : 0f) - (minus ? 1f : 0f);
            return v != 0f && otherAxisActive ? v * DiagonalAxis : v;
        }

        public bool Has(TasButtons b) => (Buttons & b) == b;

        /// <summary>
        /// Local move axes (x = strafe right, y = forward) for a game whose aim is <paramref name="aimYaw"/> degrees.
        /// A <c>dir=</c> heading is rotated into the aim's frame, so editing the camera never changes the world direction.
        /// </summary>
        public void ResolveMove(float aimYaw, out float x, out float y)
        {
            if (HeadingDeg is float h)
            {
                double rel = (h - aimYaw) * Math.PI / 180.0;
                x = (float)(HeadingMag * Math.Sin(rel));
                y = (float)(HeadingMag * Math.Cos(rel));
                return;
            }
            x = MoveX;
            y = MoveY;
        }

        /// <summary>
        /// Maps two axis values to movement keys if they are exactly what a keyboard produces (each axis 0, ±1, or
        /// ±<see cref="DiagonalAxis"/> on both axes at once). Real analog sticks return false and stay <c>mv=</c>.
        /// </summary>
        public static bool TrySnapKeyboard(float x, float y, out TasButtons keys)
        {
            keys = TasButtons.None;
            bool diagonal = x != 0f && y != 0f;
            float on = diagonal ? DiagonalAxis : 1f;
            if (!AxisIs(x, on) || !AxisIs(y, on)) return false;
            if (x > 0) keys |= TasButtons.Right; else if (x < 0) keys |= TasButtons.Left;
            if (y > 0) keys |= TasButtons.Forward; else if (y < 0) keys |= TasButtons.Back;
            return true;
        }

        private static bool AxisIs(float v, float on) => v == 0f || Math.Abs(Math.Abs(v) - on) < 1e-4f;

        public bool Equals(InputFrame other) =>
            Buttons == other.Buttons && AnalogX == other.AnalogX && AnalogY == other.AnalogY &&
            HasLook == other.HasLook && Yaw == other.Yaw && Pitch == other.Pitch &&
            HeadingDeg == other.HeadingDeg && HeadingMag == other.HeadingMag;

        public override bool Equals(object? obj) => obj is InputFrame f && Equals(f);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = (int)Buttons;
                h = h * 31 + AnalogX.GetHashCode();
                h = h * 31 + AnalogY.GetHashCode();
                h = h * 31 + HasLook.GetHashCode();
                h = h * 31 + Yaw.GetHashCode();
                h = h * 31 + Pitch.GetHashCode();
                h = h * 31 + HeadingDeg.GetHashCode();
                return h * 31 + HeadingMag.GetHashCode();
            }
        }

        public static bool operator ==(InputFrame a, InputFrame b) => a.Equals(b);
        public static bool operator !=(InputFrame a, InputFrame b) => !a.Equals(b);
    }
}
