using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace NeonTASPlus.Mod.Patches
{
    /// <summary>
    /// Pins the screen shape and field of view the game's aim math sees to the script's `resolution` and `fov` headers, so
    /// one script replays identically on 1920x1080, 2560x1440, 1920x1200 and so on, and at any FOV setting.
    ///
    /// Why it was needed: lock-on (<c>TargetAssist.IsInLockOnRange</c>) tests enemies with <c>WorldToViewportPoint</c>, and
    /// <c>MechController.FireCard</c> / <c>GetZiplinePoint</c> / <c>GetTelefragTarget</c> turn viewport points into rays and
    /// scale their spread by <c>Screen.height / Screen.width</c>. All of that depends on the window's aspect ratio, so the same
    /// yaw/pitch hit different things on a 16:10 monitor.
    ///
    /// FOV matters the same way: FireCard scales its spread by the camera's FOV and every viewport ray depends on it, so a
    /// 60-FOV script got stuck at FOV 80.
    ///
    /// How: around each of those methods the player camera's <c>aspect</c> and <c>fieldOfView</c> are set to the simulated
    /// values (the camera renders nothing in between, so the picture is untouched) and then handed back; a transpiler swaps the
    /// <c>Screen.width/height</c> reads for <see cref="SimWidth"/>/<see cref="SimHeight"/>. Transpiler = rewrite the method's IL
    /// at patch time, needed because those are static property reads buried in the method body. Finalizer = postfix that also
    /// runs when the original throws, so the camera can never be left with a forced aspect.
    /// </summary>
    [HarmonyPatch]
    internal static class AspectPatches
    {
        private static readonly MethodInfo ScreenWidth = AccessTools.PropertyGetter(typeof(Screen), nameof(Screen.width));
        private static readonly MethodInfo ScreenHeight = AccessTools.PropertyGetter(typeof(Screen), nameof(Screen.height));

        private static Camera? _forced;
        private static float _savedFov;
        private static int _depth;

        /// <summary>The player's own FOV setting (what the camera's field of view is based on).</summary>
        public static float PrefFov() => GameDataManager.prefs != null ? GameDataManager.prefs.fieldOfView : 80f;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var wanted = new (System.Type Type, string Name, System.Type[]? Args)[]
            {
                (typeof(MechController), "FireCard", new[] { typeof(PlayerCard) }),
                (typeof(MechController), "GetZiplinePoint", null),
                (typeof(MechController), "GetTelefragTarget", null),
                (typeof(TargetAssist), "IsInLockOnRange", null),
            };
            foreach (var (type, name, args) in wanted)
            {
                MethodBase? m = args != null ? AccessTools.Method(type, name, args) : AccessTools.Method(type, name);
                if (m == null)
                {
                    MelonLogger.Warning($"AspectPatches: {type.Name}.{name} not found; resolution-independent aim is incomplete.");
                    continue;
                }
                yield return m;
            }
        }

        private static void Prefix(out bool __state)
        {
            __state = false;
            if (!Determinism.Active) return;
            Camera? cam = RM.mechController != null && RM.mechController.playerCamera != null ? RM.mechController.playerCamera.cam : null;
            if (cam == null) return;
            __state = true;
            if (_depth++ == 0)
            {
                _forced = cam;
                cam.aspect = Determinism.Aspect;
                // The camera's FOV is the setting plus a speed boost (CameraFOVManager), so shift it by the difference
                // between the script's FOV and the player's setting; the boost itself stays.
                _savedFov = cam.fieldOfView;
                cam.fieldOfView = _savedFov + (Determinism.Fov - PrefFov());
            }
        }

        private static void Finalizer(bool __state)
        {
            if (!__state) return;
            if (--_depth > 0) return;
            _depth = 0;
            if (_forced != null)
            {
                _forced.ResetAspect();
                _forced.fieldOfView = _savedFov;
            }
            _forced = null;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction ins in instructions)
            {
                if (ins.Calls(ScreenWidth)) { ins.opcode = OpCodes.Call; ins.operand = AccessTools.Method(typeof(AspectPatches), nameof(SimWidth)); }
                else if (ins.Calls(ScreenHeight)) { ins.opcode = OpCodes.Call; ins.operand = AccessTools.Method(typeof(AspectPatches), nameof(SimHeight)); }
                yield return ins;
            }
        }

        /// <summary>Screen.width, or a width in the simulated aspect while the TAS is active (only the ratio to <see cref="SimHeight"/> matters).</summary>
        public static int SimWidth() => Determinism.Active ? Mathf.RoundToInt(Determinism.Aspect * 10000f) : Screen.width;

        public static int SimHeight() => Determinism.Active ? 10000 : Screen.height;
    }
}
