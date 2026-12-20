namespace LongOrbit.Core
{
    /// <summary>
    /// Deterministic SplitMix64 generator. World generation must give the same result on every
    /// runtime and platform, so System.Random (whose algorithm is not guaranteed) is never used.
    /// </summary>
    public struct Rng
    {
        private ulong _state;

        public Rng(ulong seed) { _state = seed; }

        public static ulong Mix(ulong z)
        {
            unchecked
            {
                z += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>Stable hash of a seed and three keys, used to derive independent streams.</summary>
        public static ulong Hash(long seed, long a, long b, long c)
        {
            unchecked
            {
                ulong h = Mix((ulong)seed);
                h = Mix(h ^ (ulong)a);
                h = Mix(h ^ (ulong)b);
                h = Mix(h ^ (ulong)c);
                return h;
            }
        }

        public ulong NextU64()
        {
            unchecked
            {
                _state += 0x9E3779B97F4A7C15UL;
                ulong z = _state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>Integer in [minInclusive, maxExclusive).</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            ulong span = (ulong)(maxExclusive - minInclusive);
            return minInclusive + (int)(NextU64() % span);
        }

        public bool Chance(int permille) { return Range(0, 1000) < permille; }
    }
}
