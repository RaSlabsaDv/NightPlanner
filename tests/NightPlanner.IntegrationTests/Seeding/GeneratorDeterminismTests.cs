using System.Globalization;
using NightPlanner.Infrastructure.Seeding;
using NightPlanner.Infrastructure.Seeding.Generation;

namespace NightPlanner.IntegrationTests.Seeding;

public sealed class GeneratorDeterminismTests
{
    [Theory]
    [InlineData(SeedScale.Small)]
    [InlineData(SeedScale.Medium)]
    public void Generate_SameParameters_GivesIdenticalData(SeedScale scale)
    {
        var parameters = GeneratedData.Parameters(scale);

        var first = CanonicalDump.Hash(DataGenerator.Generate(parameters));
        var second = CanonicalDump.Hash(DataGenerator.Generate(parameters));

        Assert.Equal(first, second);
    }

    [Theory]
    [InlineData(SeedScale.Small)]
    [InlineData(SeedScale.Medium)]
    public void Generate_DifferentSeed_GivesDifferentData(SeedScale scale) =>
        Assert.NotEqual(
            CanonicalDump.Hash(GeneratedData.Get(scale, seed: 42)),
            CanonicalDump.Hash(GeneratedData.Get(scale, seed: 43)));

    [Fact]
    public void Generate_DifferentStart_ShiftsNightDates()
    {
        var later = DataGenerator.Generate(new SeedParameters(SeedScale.Small, 42, new DateOnly(2027, 3, 1)));

        Assert.Equal(new DateOnly(2027, 3, 1), later.Nights[0].NightDate);
        Assert.Equal(SeedParameters.DefaultSemesterStart, GeneratedData.Get(SeedScale.Small).Nights[0].NightDate);
    }

    /// <summary>
    /// Golden hashes of the day-2 columns for seed 42. Later days may add columns, tables and rows, but must not
    /// change what already exists for the same parameters (spec M1: same parameters → same data). If this fails
    /// after an intentional change of today's data, update the hash and say why in the commit message.
    /// </summary>
    [Theory]
    [InlineData(SeedScale.Small, "aa200429a9d00e8d00a12b03dfc505c1cad279e76cc7131d1a84462f40568ca5")]
    [InlineData(SeedScale.Medium, "d86c0839e5f628674c38bec29051fcc1217b3e3076d843c525d9f1e938f226d1")]
    public void Generate_Seed42_Day2ProjectionIsUnchanged(SeedScale scale, string expectedHash) =>
        Assert.Equal(expectedHash, CanonicalDump.Hash(GeneratedData.Get(scale), CanonicalDump.Day2Projection));

    [Fact]
    public void Generate_UnderAnotherCurrentCulture_GivesIdenticalData()
    {
        // The app runs with InvariantGlobalization, but the generator must not depend on that build setting:
        // a culture with a comma decimal separator and a Unicode minus sign must not change anything.
        var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        odd.NumberFormat.NumberDecimalSeparator = ",";
        odd.NumberFormat.NegativeSign = "\u2212";
        odd.DateTimeFormat.DateSeparator = ".";
        var parameters = GeneratedData.Parameters(SeedScale.Small);
        var expected = CanonicalDump.Hash(DataGenerator.Generate(parameters));
        var (culture, uiCulture) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = odd;
            Assert.Equal(expected, CanonicalDump.Hash(DataGenerator.Generate(parameters)));
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, uiCulture);
        }
    }

    [Fact]
    public void Day2Projection_CoversEveryCurrentColumn()
    {
        // Today the projection is the whole schema; the test keeps the list honest until new columns arrive.
        var full = CanonicalDump.Lines(GeneratedData.Get(SeedScale.Small)).Where(l => l.StartsWith('#'));
        var projected = CanonicalDump.Lines(GeneratedData.Get(SeedScale.Small), CanonicalDump.Day2Projection).Where(l => l.StartsWith('#'));

        Assert.Equal(full.Select(Normalize), projected.Select(Normalize));
    }

    private static string Normalize(string header)
    {
        var open = header.IndexOf('(', StringComparison.Ordinal);
        var columns = header[(open + 1)..^1].Split(", ").Order(StringComparer.Ordinal);
        return header[..open] + string.Join(",", columns);
    }
}
