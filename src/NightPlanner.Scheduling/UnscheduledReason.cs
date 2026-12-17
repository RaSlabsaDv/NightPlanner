using System.Text.Json.Serialization;

namespace NightPlanner.Scheduling;

/// <summary>
/// Why an OB was not placed: the first step (in this order, spec M3) at which its set of feasible placements becomes
/// empty. The wire names are fixed by the spec, so they are explicit rather than derived from the member names.
/// </summary>
public enum UnscheduledReason
{
    [JsonStringEnumMemberName("NOT_VISIBLE")]
    NotVisible = 1,

    [JsonStringEnumMemberName("TIME_CONSTRAINT")]
    TimeConstraint = 2,

    [JsonStringEnumMemberName("WEATHER")]
    Weather = 3,

    [JsonStringEnumMemberName("DEPENDENCY_UNMET")]
    DependencyUnmet = 4,

    [JsonStringEnumMemberName("QUOTA_EXCEEDED")]
    QuotaExceeded = 5,

    [JsonStringEnumMemberName("NO_FREE_TIME")]
    NoFreeTime = 6,
}
