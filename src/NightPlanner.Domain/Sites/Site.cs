using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Sites;

public sealed class Site
{
    public long Id { get; private set; }
    public string Name { get; private set; } = null!;

    /// <summary>IANA time zone id, used for display only; all stored times are UTC.</summary>
    public string TimeZoneId { get; private set; } = null!;

    private Site() { }

    public Site(string name, string timeZoneId, long id = 0)
    {
        Id = id;
        Name = Guard.NotBlank(name, nameof(name));
        TimeZoneId = Guard.NotBlank(timeZoneId, nameof(timeZoneId));
    }
}
