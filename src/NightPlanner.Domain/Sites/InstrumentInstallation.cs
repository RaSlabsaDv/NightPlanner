using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Sites;

/// <summary>
/// Night configuration entry: instrument mounted on a telescope for one night.
/// NightDate is denormalized so the DB can enforce "an instrument is on at most one telescope per date"
/// across sites (I11) with a unique index on (InstrumentId, NightDate).
/// </summary>
public sealed class InstrumentInstallation
{
    public long Id { get; private set; }
    public long NightId { get; private set; }
    public DateOnly NightDate { get; private set; }
    public long TelescopeId { get; private set; }
    public long InstrumentId { get; private set; }

    private InstrumentInstallation() { }

    public InstrumentInstallation(Night night, Telescope telescope, Instrument instrument, long id = 0)
    {
        ArgumentNullException.ThrowIfNull(night);
        ArgumentNullException.ThrowIfNull(telescope);
        ArgumentNullException.ThrowIfNull(instrument);
        if (telescope.SiteId != night.SiteId)
            throw new DomainException(
                $"Telescope {telescope.Id} belongs to site {telescope.SiteId}, night {night.Id} to site {night.SiteId}.");
        if (!instrument.IsCompatibleWith(telescope.Id))
            throw new DomainException($"Instrument {instrument.Id} is not compatible with telescope {telescope.Id}.");

        Id = id;
        NightId = night.Id;
        NightDate = night.NightDate;
        TelescopeId = telescope.Id;
        InstrumentId = instrument.Id;
    }
}
