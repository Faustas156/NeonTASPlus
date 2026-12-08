using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NeonTASPlus.Core.Determinism;
using UnityEngine;

namespace NeonTASPlus.Mod.Patches
{
    /// <summary>Shared determinism state, set by the mod each frame.</summary>
    internal static class Determinism
    {
        /// <summary>True while the TAS owns the run (any mode but Idle). Vanilla behavior otherwise.</summary>
        public static bool Active;

        public static int Seed;

        /// <summary>Width / height of the screen shape the script is simulated at (from its `resolution` header).</summary>
        public static float Aspect = 16f / 9f;

        /// <summary>Vertical field of view the script is simulated at (from its `fov` header).</summary>
        public static float Fov = 80f;

        /// <summary>Game seconds since the level's frame 0 (sum of Time.deltaTime, so hit-stop is included).</summary>
        public static double LevelTime;
    }

    /// <summary>
    /// Utils.GetSineOffsetPosition (balloon bobbing, card pickup bobbing, ShakePosition) reads Time.time, which
    /// counts from game boot, so the phase depended on how long the game had been open. While the TAS is
    /// active this reproduces the method exactly (from its IL) but with time since level start.
    /// </summary>
    [HarmonyPatch(typeof(Utils), nameof(Utils.GetSineOffsetPosition))]
    internal static class SineTimePatch
    {
        private static bool Prefix(Vector3 origin, Vector3 direction, float dist, float omega, float amount, float seed, ref Vector3 __result)
        {
            if (!Determinism.Active) return true;
            float t = (float)Determinism.LevelTime;
            float offset = dist * Mathf.Sin(omega * (seed + t)) * amount;
            __result = origin + direction * offset * AxKEasing.EaseInQuad(0f, 1f, amount);
            return false;
        }
    }

    /// <summary>
    /// Balloons pick their bob phase with Random.Range(0, 1) at spawn. While the TAS is active the phase comes
    /// from the script seed and the balloon's spawn position instead, so every replay matches; change the
    /// `seed` header to try other phases. Set every update because NeonLite's quick restart may not re-run Start.
    /// </summary>
    [HarmonyPatch(typeof(EnemyBalloon), "EnemyUpdate")]
    internal static class BalloonSeedPatch
    {
        private static readonly AccessTools.FieldRef<EnemyBalloon, float> SeedField =
            AccessTools.FieldRefAccess<EnemyBalloon, float>("_seed");
        private static readonly AccessTools.FieldRef<EnemyBalloon, Vector3> OriginField =
            AccessTools.FieldRefAccess<EnemyBalloon, Vector3>("_origin");

        private static void Prefix(EnemyBalloon __instance)
        {
            if (!Determinism.Active) return;
            Vector3 o = OriginField(__instance);
            SeedField(__instance) = SeedHash.Unit01(Determinism.Seed, o.x, o.y, o.z);
        }
    }

    /// <summary>
    /// Hit-stop (TimeManager.DoTimeStunRoutine) sets timeScale = 0 and counts its duration down with
    /// Time.unscaledDeltaTime, i.e. real time, so pausing or slowing down during a hit-stop changed how many
    /// frames it lasted. This transpiler swaps that one read for <see cref="StunDelta"/>: one locked frame
    /// per rendered frame, and nothing while TAS-paused.
    /// Transpiler = rewrite the method's IL at patch time; needed because the read sits inside a coroutine.
    /// </summary>
    [HarmonyPatch]
    internal static class HitStopPatch
    {
        private static readonly MethodInfo UnscaledDelta = AccessTools.PropertyGetter(typeof(Time), nameof(Time.unscaledDeltaTime));

        private static MethodBase TargetMethod() =>
            AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(TimeManager), "DoTimeStunRoutine"));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            int replaced = 0;
            foreach (CodeInstruction ins in instructions)
            {
                if (ins.Calls(UnscaledDelta))
                {
                    ins.opcode = OpCodes.Call;
                    ins.operand = AccessTools.Method(typeof(HitStopPatch), nameof(StunDelta));
                    replaced++;
                }
                yield return ins;
            }
            if (replaced != 1)
                MelonLoader.MelonLogger.Warning($"HitStopPatch: expected 1 unscaledDeltaTime read, found {replaced}; hit-stop may not be frame-exact.");
        }

        public static float StunDelta()
        {
            if (TasInput.Frozen) return 0f;
            float capture = Time.captureDeltaTime;
            return capture > 0f ? capture : Time.unscaledDeltaTime;
        }
    }
}
