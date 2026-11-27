using System;

namespace NwTas.Core.Playback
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

        public InputFrame(TasButtons buttons, float? analogX, float? analogY, bool hasLook, float yaw, float pitch)
        {
            Buttons = buttons;
            AnalogX = analogX;
            AnalogY = analogY;
            HasLook = hasLook;
            Yaw = hasLook ? yaw : 0f;
            Pitch = hasLook ? pitch : 0f;
        }

        public TasButtons Buttons { get; }

        /// <summary>Explicit analog move (from <c>mv=x,y</c> or an import); null means "derive from WASD".</summary>
        public float? AnalogX { get; }
        public float? AnalogY { get; }

        public bool HasLook { get; }
        public float Yaw { get; }
        public float Pitch { get; }

        /// <summary>GameActions.MoveHorizontal value: analog if given, else D minus A.</summary>
        public float MoveX => AnalogX ?? (Has(TasButtons.Right) ? 1f : 0f) - (Has(TasButtons.Left) ? 1f : 0f);

        /// <summary>GameActions.MoveVertical value: analog if given, else W minus S.</summary>
        public float MoveY => AnalogY ?? (Has(TasButtons.Forward) ? 1f : 0f) - (Has(TasButtons.Back) ? 1f : 0f);

        public bool Has(TasButtons b) => (Buttons & b) == b;

        public bool Equals(InputFrame other) =>
            Buttons == other.Buttons && AnalogX == other.AnalogX && AnalogY == other.AnalogY &&
            HasLook == other.HasLook && Yaw == other.Yaw && Pitch == other.Pitch;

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
                return h * 31 + Pitch.GetHashCode();
            }
        }

        public static bool operator ==(InputFrame a, InputFrame b) => a.Equals(b);
        public static bool operator !=(InputFrame a, InputFrame b) => !a.Equals(b);
    }
}
