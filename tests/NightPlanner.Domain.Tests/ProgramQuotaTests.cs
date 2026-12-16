using NightPlanner.Domain.Common;
using NightPlanner.Domain.Programs;
using static NightPlanner.Domain.Tests.TestData;

namespace NightPlanner.Domain.Tests;

public sealed class ProgramQuotaTests
{
    /// <summary>Spec I9 example: Allocated 600, Used 420, Reserved 150.</summary>
    private static ScienceProgram SpecI9Program()
    {
        var program = NewProgram(allocated: 600);
        program.Reserve(420);
        program.ConsumeReservation(420);
        program.Reserve(150);
        return program;
    }

    [Fact]
    public void Reserve_ExactlyToLimit_Succeeds()
    {
        var program = SpecI9Program();

        program.Reserve(30);

        Assert.Equal((420, 180, 0), (program.UsedMinutes, program.ReservedMinutes, program.AvailableMinutes));
    }

    [Fact]
    public void Reserve_OverLimit_ThrowsAndKeepsState()
    {
        var program = SpecI9Program();

        var ex = Assert.Throws<QuotaExceededException>(() => program.Reserve(45));

        Assert.Equal((45, 30), (ex.RequestedMinutes, ex.AvailableMinutes));
        Assert.Equal((420, 150), (program.UsedMinutes, program.ReservedMinutes));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Mutators_NonPositiveMinutes_Throw(int minutes)
    {
        var program = SpecI9Program();

        Assert.Throws<DomainException>(() => program.Reserve(minutes));
        Assert.Throws<DomainException>(() => program.ReleaseReservation(minutes));
        Assert.Throws<DomainException>(() => program.ConsumeReservation(minutes));
    }

    [Fact]
    public void ReleaseReservation_MoreThanReserved_Throws()
    {
        var program = SpecI9Program();

        Assert.Throws<DomainException>(() => program.ReleaseReservation(151));
        Assert.Equal(150, program.ReservedMinutes);
    }

    [Fact]
    public void ConsumeReservation_MoreThanReserved_Throws()
    {
        var program = SpecI9Program();

        Assert.Throws<DomainException>(() => program.ConsumeReservation(151));
        Assert.Equal((420, 150), (program.UsedMinutes, program.ReservedMinutes));
    }

    [Fact]
    public void Ctor_NegativeAllocation_Throws() =>
        Assert.Throws<DomainException>(() => new ScienceProgram("P", 1, ProgramCategory.A, -1));

    [Fact]
    public void Ctor_UnknownCategory_Throws() =>
        Assert.Throws<DomainException>(() => new ScienceProgram("P", 1, (ProgramCategory)42, 600));

    [Fact]
    public void Ctor_ZeroAllocation_CannotReserveAnything()
    {
        var program = new ScienceProgram("P", 1, ProgramCategory.C, 0);

        Assert.Throws<QuotaExceededException>(() => program.Reserve(1));
    }
}
