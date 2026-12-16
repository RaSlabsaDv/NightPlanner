namespace NightPlanner.Domain.Observations;

public enum ObservationBlockState
{
    Pending = 1,
    Scheduled = 2,
    InProgress = 3,
    Completed = 4,
    Withdrawn = 5,
    Cancelled = 6,
    Abandoned = 7,
    Missed = 8,
}

/// <summary>Why a Scheduled OB went back to Pending (table 2.1: "the reason is stored").</summary>
public enum UnscheduleReason
{
    PreemptedByToO = 1,
    Weather = 2,
    Maintenance = 3,
    ManualRemoval = 4,
}

/// <summary>Why an OB was cancelled (table 2.1).</summary>
public enum CancellationReason
{
    /// <summary>A direct or transitive predecessor was withdrawn; the root OB is stored.</summary>
    Cascade = 1,

    /// <summary>The OB's cadence series failed (M12).</summary>
    SeriesFailed = 2,
}
