using System.Text.Json;
using System.Text.Json.Serialization;

namespace NightPlanner.Scheduling.Tests;

public sealed class UnscheduledReasonTests
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public void Serialize_UsesSpecWireNamesInSpecOrder()
    {
        var wire = Enum.GetValues<UnscheduledReason>().Order().Select(r => JsonSerializer.Serialize(r, Json).Trim('"'));

        Assert.Equal(["NOT_VISIBLE", "TIME_CONSTRAINT", "WEATHER", "DEPENDENCY_UNMET", "QUOTA_EXCEEDED", "NO_FREE_TIME"], wire);
    }

    [Theory]
    [InlineData("\"NOT_VISIBLE\"", UnscheduledReason.NotVisible)]
    [InlineData("\"NO_FREE_TIME\"", UnscheduledReason.NoFreeTime)]
    public void Deserialize_SpecWireName_RoundTrips(string json, UnscheduledReason expected) =>
        Assert.Equal(expected, JsonSerializer.Deserialize<UnscheduledReason>(json, Json));
}
