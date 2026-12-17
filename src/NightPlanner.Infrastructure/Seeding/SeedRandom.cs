using System.Text;

namespace NightPlanner.Infrastructure.Seeding;

/// <summary>
/// Deterministic PRNG for the data generator: xoshiro256** seeded through SplitMix64. Unlike <see cref="Random"/>,
/// whose seeded algorithm is not guaranteed across .NET versions, this is fully specified here, so the same seed
/// gives the same data on every runtime and machine.
/// <para>
/// Streams: every entity type (and, where useful, every entity) draws from its own stream derived from
/// (seed, name, index). Adding draws in one stream never shifts another, so later days can add data without
/// changing what already exists. Names are hashed with FNV-1a (stable), never <see cref="string.GetHashCode()"/>
/// (randomized per process).
/// </para>
/// </summary>
internal sealed class SeedRandom
{
    private ulong _s0, _s1, _s2, _s3;

    private SeedRandom(ulong seed)
    {
        var sm = seed;
        _s0 = SplitMix64(ref sm);
        _s1 = SplitMix64(ref sm);
        _s2 = SplitMix64(ref sm);
        _s3 = SplitMix64(ref sm);
    }

    public static SeedRandom For(long seed, string stream, long index = 0)
    {
        var mixed = unchecked((ulong)seed ^ Fnv1a64(stream) ^ ((ulong)index * 0x9E3779B97F4A7C15UL));
        // One extra SplitMix64 round decorrelates neighbouring (seed, index) pairs.
        return new SeedRandom(SplitMix64(ref mixed));
    }

    public ulong NextUInt64()
    {
        var result = RotateLeft(_s1 * 5, 7) * 9;
        var t = _s1 << 17;
        _s2 ^= _s0;
        _s3 ^= _s1;
        _s1 ^= _s2;
        _s0 ^= _s3;
        _s2 ^= t;
        _s3 = RotateLeft(_s3, 45);
        return result;
    }

    /// <summary>Uniform integer in [minInclusive, maxExclusive), unbiased (rejection sampling).</summary>
    public int Next(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive)
            throw new ArgumentOutOfRangeException(nameof(maxExclusive), $"Empty range [{minInclusive}, {maxExclusive}).");
        var range = (ulong)((long)maxExclusive - minInclusive);
        var limit = ulong.MaxValue - (ulong.MaxValue % range);
        ulong value;
        do
        {
            value = NextUInt64();
        }
        while (value >= limit);
        return (int)((long)minInclusive + (long)(value % range));
    }

    /// <summary>True with probability <paramref name="percent"/>/100.</summary>
    public bool Chance(int percent) => Next(0, 100) < percent;

    public T Pick<T>(IReadOnlyList<T> items) => items[Next(0, items.Count)];

    /// <summary>Fisher–Yates shuffle in place.</summary>
    public void Shuffle<T>(IList<T> items)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = Next(0, i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    private static ulong SplitMix64(ref ulong state)
    {
        unchecked
        {
            var z = state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    private static ulong Fnv1a64(string text)
    {
        unchecked
        {
            var hash = 0xCBF29CE484222325UL;
            foreach (var b in Encoding.UTF8.GetBytes(text))
            {
                hash ^= b;
                hash *= 0x100000001B3UL;
            }
            return hash;
        }
    }

    private static ulong RotateLeft(ulong x, int k) => (x << k) | (x >> (64 - k));
}
