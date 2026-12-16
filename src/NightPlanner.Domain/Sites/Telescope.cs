using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Sites;

public sealed class Telescope
{
    public long Id { get; private set; }
    public long SiteId { get; private set; }
    public string Name { get; private set; } = null!;

    /// <summary>Minimum gap between adjacent assignments that use different instruments (I7).</summary>
    public int ChangeOverMinutes { get; private set; }

    private Telescope() { }

    public Telescope(long siteId, string name, int changeOverMinutes, long id = 0)
    {
        Id = id;
        SiteId = siteId;
        Name = Guard.NotBlank(name, nameof(name));
        ChangeOverMinutes = Guard.NonNegative(changeOverMinutes, nameof(changeOverMinutes));
    }
}
