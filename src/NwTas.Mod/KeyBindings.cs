using System;
using MelonLoader;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace NwTas.Mod
{
    /// <summary>
    /// TAS hotkeys stored in MelonPreferences (UserData\MelonPreferences.cfg, category "NwTas").
    /// Read through the new Input System because Neon White disables the legacy UnityEngine.Input.
    /// </summary>
    internal sealed class KeyBindings
    {
        private readonly MelonPreferences_Category _cat;

        public KeyBindings()
        {
            _cat = MelonPreferences.CreateCategory("NwTas", "NwTas");
            Pause = Bind("pauseKey", "Pause / unpause", Key.F1);
            FrameAdvance = Bind("frameAdvanceKey", "Frame advance (pauses first if running)", Key.F2);
            Slower = Bind("slowerKey", "Slower (1x, 0.5x, 0.25x, 0.1x)", Key.F3);
            Faster = Bind("fasterKey", "Faster", Key.F4);
            Play = Bind("playKey", "Restart level and play the script", Key.F5);
            Record = Bind("recordKey", "Start / stop recording", Key.F6);
            ToggleHud = Bind("hudKey", "Show / hide HUD", Key.F7);
            FrameAdvanceHoldDelay = _cat.CreateEntry("frameAdvanceHoldDelay", 0.5f,
                "Frame advance hold delay (s)",
                "Hold the frame-advance key this long to keep advancing continuously (at the current speed preset) until released");
        }

        public MelonPreferences_Entry<float> FrameAdvanceHoldDelay { get; }

        public MelonPreferences_Entry<string> Pause { get; }
        public MelonPreferences_Entry<string> FrameAdvance { get; }
        public MelonPreferences_Entry<string> Slower { get; }
        public MelonPreferences_Entry<string> Faster { get; }
        public MelonPreferences_Entry<string> Play { get; }
        public MelonPreferences_Entry<string> Record { get; }
        public MelonPreferences_Entry<string> ToggleHud { get; }

        public bool Pressed(MelonPreferences_Entry<string> entry) => Control(entry)?.wasPressedThisFrame ?? false;

        public bool Held(MelonPreferences_Entry<string> entry) => Control(entry)?.isPressed ?? false;

        private static KeyControl? Control(MelonPreferences_Entry<string> entry)
        {
            Keyboard? kb = Keyboard.current;
            if (kb == null) return null;
            if (!Enum.TryParse(entry.Value, true, out Key key) || key == Key.None) return null;
            return kb[key];
        }

        private MelonPreferences_Entry<string> Bind(string id, string description, Key fallback) =>
            _cat.CreateEntry(id, fallback.ToString(), description,
                "Key name from UnityEngine.InputSystem.Key, e.g. F1, Backquote, Numpad0");
    }
}
