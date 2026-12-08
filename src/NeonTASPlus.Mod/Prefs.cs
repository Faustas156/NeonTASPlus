using MelonLoader;

namespace NeonTASPlus.Mod
{
    /// <summary>
    /// The mod's MelonPreferences categories, defined once. Every pref class asks for its category here, so the
    /// ids can't drift apart, and <see cref="PrefsTheme"/> can recognise them by the shared "NeonTASPlus" prefix.
    /// MelonPreferences.CreateCategory returns the existing category when the id is already registered.
    /// </summary>
    internal static class Prefs
    {
        public const string GeneralId = "NeonTASPlus";
        public const string KeybindsId = "NeonTASPlus/Keybinds";

        public static MelonPreferences_Category General() => MelonPreferences.CreateCategory(GeneralId, "NeonTASPlus");

        public static MelonPreferences_Category Keybinds() => MelonPreferences.CreateCategory(KeybindsId, "NeonTASPlus/Keybinds");
    }
}
