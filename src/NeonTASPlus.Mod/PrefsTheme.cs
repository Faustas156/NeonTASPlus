using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MelonLoader;
using MelonPrefManager.UI;
using UnityEngine;
using UnityEngine.UI;

namespace NeonTASPlus.Mod
{
    /// <summary>
    /// Recolors the NeonTASPlus tabs and entry labels in the MelonPreferencesManager window (same approach as
    /// Radon's Swag.cs). MelonPrefManager is a soft dependency: without it nothing here runs, and any failure
    /// is logged instead of stopping the TAS. Category buttons are named "BUTTON_&lt;category id&gt;" by the manager.
    /// </summary>
    internal static class PrefsTheme
    {
        private const string ManagerMelonName = "MelonPreferencesManager";
        private const string ButtonPrefix = "BUTTON_";

        private static readonly Color Inactive = Hex("#4a1f28");
        private static readonly Color Active = Hex("#6b2d3d");
        private static readonly Color Highlighted = Hex("#63303c");
        private static readonly Color Pressed = Hex("#290d14");
        private static readonly Color Label = Hex("#ec6e8d");

        private static FieldInfo? _categoryListContent;

        public static void Apply(HarmonyLib.Harmony harmony, MelonLogger.Instance log)
        {
            if (!MelonBase.RegisteredMelons.Any(m => m.Info.Name == ManagerMelonName))
            {
                log.Msg("MelonPreferencesManager not installed; skipping the preferences recolor.");
                return;
            }

            try
            {
                PatchManager(harmony);
            }
            catch (Exception e)
            {
                log.Error("Could not recolor the NeonTASPlus preferences tabs (the TAS itself is unaffected).", e);
            }
        }

        // Own non-inlined method: types from MelonPrefManager are only resolved when this runs, so a missing or
        // changed manager fails here (caught above) instead of while JIT-compiling Apply.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void PatchManager(HarmonyLib.Harmony harmony)
        {
            _categoryListContent = AccessTools.Field(typeof(UIManager), "CategoryListContent");
            harmony.Patch(AccessTools.Method(typeof(CachedConfigEntry), "ConstructUI"),
                postfix: new HarmonyMethod(typeof(PrefsTheme), nameof(PostConstructUI)));
            harmony.Patch(AccessTools.Method(typeof(UIManager), "SetActiveCategory"),
                postfix: new HarmonyMethod(typeof(PrefsTheme), nameof(PostSetActiveCategory)));
            harmony.Patch(AccessTools.Method(typeof(UIManager), "UnsetActiveCategory"),
                postfix: new HarmonyMethod(typeof(PrefsTheme), nameof(PostUnsetActiveCategory)));
        }

        public static void PostConstructUI(object __instance)
        {
            var entry = (CachedConfigEntry)__instance;
            if (!IsOurs(entry.RefConfig.Category.Identifier)) return;

            entry.mainLabel.color = Label;
            PaintButtons(null);
        }

        public static void PostSetActiveCategory(string categoryIdentifier) => PaintButtons(categoryIdentifier);

        public static void PostUnsetActiveCategory() => PaintButtons(null);

        private static void PaintButtons(string? activeId)
        {
            var content = _categoryListContent?.GetValue(null) as GameObject;
            if (content == null) return;

            foreach (Transform child in content.transform)
            {
                if (!child.name.StartsWith(ButtonPrefix, StringComparison.Ordinal)) continue;
                string id = child.name.Substring(ButtonPrefix.Length);
                if (!IsOurs(id)) continue;

                Selectable? button = child.GetComponent<Selectable>();
                if (button == null) continue;

                Color normal = id == activeId ? Active : Inactive;
                ColorBlock colors = button.colors;
                colors.normalColor = normal;
                colors.selectedColor = normal;
                colors.highlightedColor = Highlighted;
                colors.pressedColor = Pressed;
                button.colors = colors;
            }
        }

        private static bool IsOurs(string id) => id == Prefs.GeneralId || id.StartsWith(Prefs.GeneralId + "/", StringComparison.Ordinal);

        private static Color Hex(string html)
        {
            if (!ColorUtility.TryParseHtmlString(html, out Color color))
                throw new ArgumentException("Bad color " + html);
            return color;
        }
    }
}
