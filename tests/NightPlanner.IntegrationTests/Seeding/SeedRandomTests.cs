using NightPlanner.Infrastructure.Seeding;

namespace NightPlanner.IntegrationTests.Seeding;

public sealed class SeedRandomTests
{
    [Fact]
    public void For_SameSeedStreamAndIndex_GivesSameSequence()
    {
        var a = SeedRandom.For(42, "obs", 7);
        var b = SeedRandom.For(42, "obs", 7);

        Assert.Equal(Enumerable.Range(0, 100).Select(_ => a.NextUInt64()), Enumerable.Range(0, 100).Select(_ => b.NextUInt64()));
    }

    [Theory]
    [InlineData(43, "obs", 7)]
    [InlineData(42, "obz", 7)]
    [InlineData(42, "obs", 8)]
    public void For_AnyInputDiffers_GivesDifferentSequence(long seed, string stream, long index) =>
        Assert.NotEqual(SeedRandom.For(42, "obs", 7).NextUInt64(), SeedRandom.For(seed, stream, index).NextUInt64());

    [Fact]
    public void NextUInt64_IsPinned()
    {
        // Pins the algorithm itself (SplitMix64 + xoshiro256** + FNV-1a): a change here changes every dataset.
        var rng = SeedRandom.For(42, "pinned");

        Assert.Equal(PinnedFirstValue, rng.NextUInt64());
    }

    private const ulong PinnedFirstValue = 13393040410562390052;

    [Fact]
    public void Next_StaysInRangeAndHitsBothEnds()
    {
        var rng = SeedRandom.For(1, "range");
        var values = Enumerable.Range(0, 10_000).Select(_ => rng.Next(-3, 4)).ToList();

        Assert.All(values, v => Assert.InRange(v, -3, 3));
        Assert.Contains(-3, values);
        Assert.Contains(3, values);
    }

    [Fact]
    public void Next_EmptyRange_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SeedRandom.For(1, "x").Next(5, 5));

    [Fact]
    public void Shuffle_IsAPermutation()
    {
        var items = Enumerable.Range(0, 50).ToList();

        SeedRandom.For(1, "shuffle").Shuffle(items);

        Assert.Equal(Enumerable.Range(0, 50), items.Order());
        Assert.NotEqual(Enumerable.Range(0, 50), items);
    }
}
