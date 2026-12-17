using NightPlanner.Domain.Common;
using NightPlanner.Domain.Sites;
using static NightPlanner.Domain.Tests.TestData;

namespace NightPlanner.Domain.Tests;

public sealed class SitesTests
{
    private static readonly Instrument Spec1 = new("SPEC-1", ["spectroscopy", "slit:1.0", "slit:2.0"], id: 1);
    private static readonly Instrument Img2 = new("IMG-2", ["imaging", "filter:R"], id: 2);

    [Fact]
    public void Satisfies_SpecI5Example()
    {
        string[] required = Capabilities.Normalize(["spectroscopy", "slit:1.0"]);

        Assert.True(Spec1.Satisfies(required));
        Assert.False(Img2.Satisfies(required));
    }

    [Fact]
    public void Satisfies_NoRequirements_IsTrue() => Assert.True(Img2.Satisfies([]));

    [Fact]
    public void Capabilities_AreNormalizedDistinctSorted()
    {
        var instrument = new Instrument("X", [" imaging", "filter:R", "imaging"]);

        Assert.Equal(["filter:R", "imaging"], instrument.Capabilities);
    }

    [Fact]
    public void Ctor_NoCapabilities_Throws() => Assert.Throws<DomainException>(() => new Instrument("X", []));

    [Fact]
    public void Night_AcrossUtcMidnight_KeepsNightDate()
    {
        var night = new Night(1, new DateOnly(2026, 3, 14), Iv("22:00", "06:00"));

        Assert.Equal(new DateOnly(2026, 3, 14), night.NightDate);
        Assert.Equal(new DateOnly(2026, 3, 15), DateOnly.FromDateTime(night.Interval.End));
    }

    [Fact]
    public void Night_LongerThan24Hours_Throws() =>
        Assert.Throws<DomainException>(() =>
            new Night(1, new DateOnly(2026, 3, 14), new TimeInterval(At("22:00"), At("22:00").AddHours(25))));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Night_SentinelNightDate_Throws(bool max) =>
        Assert.Throws<DomainException>(() => new Night(1, max ? DateOnly.MaxValue : DateOnly.MinValue, Iv("22:00", "06:00")));

    [Fact]
    public void Night_ThousandsOfYearsLong_Throws()
    {
        var start = At("22:00");

        Assert.ThrowsAny<DomainException>(() => new Night(1, new DateOnly(2026, 3, 14), new TimeInterval(start, start.AddYears(5000))));
    }

    [Fact]
    public void Telescope_NegativeChangeOver_Throws() =>
        Assert.Throws<DomainException>(() => new Telescope(1, "T1", -1));

    [Fact]
    public void Installation_CompatibleTelescopeOfNightSite_StoresNightDate()
    {
        var (night, telescope, instrument) = Setup(telescopeSiteId: 1, compatible: true);

        var installation = new InstrumentInstallation(night, telescope, instrument);

        Assert.Equal((night.Id, night.NightDate, telescope.Id, instrument.Id),
            (installation.NightId, installation.NightDate, installation.TelescopeId, installation.InstrumentId));
    }

    [Fact]
    public void Installation_TelescopeOfOtherSite_Throws()
    {
        var (night, telescope, instrument) = Setup(telescopeSiteId: 2, compatible: true);

        Assert.Throws<DomainException>(() => new InstrumentInstallation(night, telescope, instrument));
    }

    [Fact]
    public void Installation_IncompatibleInstrument_Throws()
    {
        var (night, telescope, instrument) = Setup(telescopeSiteId: 1, compatible: false);

        Assert.Throws<DomainException>(() => new InstrumentInstallation(night, telescope, instrument));
    }

    private static (Night, Telescope, Instrument) Setup(long telescopeSiteId, bool compatible)
    {
        var night = new Night(1, new DateOnly(2026, 3, 14), Iv("22:00", "06:00"), id: 11);
        var telescope = new Telescope(telescopeSiteId, "T1", 15, id: 21);
        var instrument = new Instrument("IMG-2", ["imaging"], id: 31);
        if (compatible)
            instrument.AddCompatibleTelescope(telescope.Id);
        return (night, telescope, instrument);
    }
}
