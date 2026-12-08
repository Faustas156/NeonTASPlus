using System;

namespace NeonTASPlus.Core.Determinism
{
    /// <summary>
    /// Stable hashing for per-object random phases. Unlike UnityEngine.Random (one shared stream that loading
    /// frames, particles and UI also draw from), the result depends only on the script seed and the object's
    /// spawn position, so it is identical on every replay.
    /// </summary>
    public static class SeedHash
    {
        /// <summary>Uniform value in [0, 1) for (seed, x, y, z), using the exact bit patterns of the floats.</summary>
        public static float Unit01(int seed, float x, float y, float z)
        {
            ulong h = 0x9E3779B97F4A7C15UL ^ (uint)seed;
            h = Mix(h ^ FloatBits(x));
            h = Mix(h ^ ((ulong)FloatBits(y) << 21));
            h = Mix(h ^ ((ulong)FloatBits(z) << 42));
            // 24 high bits -> exact float in [0, 1).
            return (h >> 40) / 16777216f;
        }

        private static uint FloatBits(float v) => BitConverter.ToUInt32(BitConverter.GetBytes(v), 0);

        // SplitMix64 finalizer: cheap, well-distributed, no allocations.
        private static ulong Mix(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}
