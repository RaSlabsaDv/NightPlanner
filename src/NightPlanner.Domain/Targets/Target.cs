using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Targets;

public sealed class Target
{
    public long Id { get; private set; }
    public string Name { get; private set; } = null!;

    private Target() { }

    public Target(string name, long id = 0)
    {
        Id = id;
        Name = Guard.NotBlank(name, nameof(name));
    }
}
