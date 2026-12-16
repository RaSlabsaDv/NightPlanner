using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Sites;

public sealed class Instrument
{
    private string[] _capabilities = [];
    private readonly List<InstrumentCompatibility> _compatibilities = [];

    public long Id { get; private set; }
    public string Name { get; private set; } = null!;

    /// <summary>Distinct, ordinally sorted capabilities, e.g. <c>spectroscopy</c>, <c>slit:1.0</c>.</summary>
    public IReadOnlyList<string> Capabilities => _capabilities;

    public IReadOnlyCollection<InstrumentCompatibility> Compatibilities => _compatibilities;

    private Instrument() { }

    public Instrument(string name, IEnumerable<string> capabilities, long id = 0)
    {
        Id = id;
        Name = Guard.NotBlank(name, nameof(name));
        _capabilities = Common.Capabilities.Normalize(capabilities);
        if (_capabilities.Length == 0)
            throw new DomainException($"Instrument {Name} must have at least one capability.");
    }

    /// <summary>True if the instrument has every required capability (I5). <paramref name="required"/> must be normalized.</summary>
    public bool Satisfies(IReadOnlyList<string> required) => Common.Capabilities.IsSubsetOf(required, _capabilities);

    public bool IsCompatibleWith(long telescopeId)
    {
        foreach (var compatibility in _compatibilities)
        {
            if (compatibility.TelescopeId == telescopeId)
                return true;
        }
        return false;
    }

    public void AddCompatibleTelescope(long telescopeId)
    {
        if (!IsCompatibleWith(telescopeId))
            _compatibilities.Add(new InstrumentCompatibility(Id, telescopeId));
    }
}

/// <summary>"Instrument can be mounted on telescope" (many-to-many).</summary>
public sealed class InstrumentCompatibility
{
    public long InstrumentId { get; private set; }
    public long TelescopeId { get; private set; }

    private InstrumentCompatibility() { }

    internal InstrumentCompatibility(long instrumentId, long telescopeId)
    {
        InstrumentId = instrumentId;
        TelescopeId = telescopeId;
    }
}
