using NightPlanner.Domain.Common;
using NightPlanner.Domain.Sites;

namespace NightPlanner.Infrastructure.Seeding.Generation;

internal sealed partial class DataGenerator
{
    /// <summary>Fictional sites with realistic geography (west longitudes negative).</summary>
    private static readonly (string Name, string Code, int Lon, int Lat, string TimeZone)[] SiteCatalog =
    [
        // Solar midnight 01:12 UTC: every night crosses UTC midnight.
        ("Norte Ridge Observatory", "NOR", -18, 28, "Atlantic/Canary"),
        // Solar midnight 04:40 UTC: summer nights start just after UTC midnight (NightDate = previous UTC date).
        ("Austral Plateau Observatory", "AUS", -70, -24, "America/Santiago"),
        // Solar midnight 10:20 UTC: nights start on the next UTC date.
        ("Pacific Summit Observatory", "PAC", -155, 20, "Pacific/Honolulu"),
    ];

    private void GenerateSites()
    {
        for (var s = 0; s < _profile.Sites; s++)
        {
            var (name, code, lon, lat, timeZone) = SiteCatalog[s];
            var site = new Site(name, timeZone, id: s + 1);
            var spec = new SiteSpec(site, code, lon, lat, []);
            _sites.Add(spec);

            for (var t = 0; t < _profile.TelescopesPerSite[s]; t++)
            {
                var id = _telescopes.Count + 1;
                var rng = Rng("telescopes", id);
                var telescope = new Telescope(site.Id, $"{code}-T{t + 1}", changeOverMinutes: rng.Next(5, 21), id: id);
                _telescopes.Add(telescope);
                // Latent until M13: ports bound how many instruments the configuration installs.
                _telescopePorts.Add(rng.Next(1, 4));
                spec.Telescopes.Add(telescope);
            }
        }
    }

    /// <summary>
    /// Astronomical darkness centred on local solar midnight (UTC − longitude/15). Length varies with season and
    /// latitude as a triangle wave (no trig): longest at the local winter solstice. All integer minutes.
    /// </summary>
    private void GenerateNights()
    {
        foreach (var spec in _sites)
        {
            var siteNights = new List<Night>();
            _nightsBySite.Add(siteNights);
            for (var n = 0; n < _profile.Nights; n++)
            {
                var date = _parameters.SemesterStart.AddDays(n);
                var length = NightLengthMinutes(spec.LatitudeDeg, date);
                var solarMidnight = Utc(date.AddDays(1)).AddMinutes(SolarMidnightMinutes(spec.LongitudeDeg));
                var start = solarMidnight.AddMinutes(-(length / 2));
                var night = new Night(spec.Site.Id, date, TimeInterval.FromStart(start, length), id: _nights.Count + 1);
                siteNights.Add(night);
                _nights.Add(night);
            }
        }
    }

    internal static int SolarMidnightMinutes(int longitudeDeg) => (((-longitudeDeg * 4) % 1440) + 1440) % 1440;

    internal static int NightLengthMinutes(int latitudeDeg, DateOnly date)
    {
        // q = days since the December solstice (day 355); tri ∈ [−365, 365]: +365 in December, −365 in June.
        var q = (((date.DayOfYear - 355) % 365) + 365) % 365;
        var tri = (Math.Abs((2 * q) - 365) * 2) - 365;
        var signed = latitudeDeg >= 0 ? tri : -tri;
        var amplitude = Math.Abs(latitudeDeg) * 4;
        return 600 + (amplitude * signed / 365);
    }

    private void GenerateInstruments()
    {
        for (var s = 0; s < _sites.Count; s++)
        {
            var site = _sites[s];
            var first = site.Telescopes[0];
            var last = site.Telescopes[^1];
            for (var k = 0; k < _profile.InstrumentsPerSite; k++)
            {
                var id = _instruments.Count + 1;
                InstrumentSpec spec = k switch
                {
                    // Broad imager on every telescope, installed every night: some instrument is always available.
                    0 => new(new Instrument($"IMG-{site.Code}1", ["imaging", "filter:U", "filter:B", "filter:V", "filter:R", "filter:I"], id),
                        s, InstrumentKind.Imager, AlwaysInstalled: true, NeverInstalled: false, PortableToSiteIndex: null),
                    1 => new(new Instrument($"IMG-{site.Code}2", ["imaging", "filter:B", "filter:V", "filter:R"], id),
                        s, InstrumentKind.Imager, false, false, null),
                    // Site 1's spectrograph also fits a telescope at site 2 (cross-site configuration, M13).
                    2 => new(new Instrument($"SPEC-{site.Code}1", ["spectroscopy", "slit:1.0", "slit:2.0", "resolution:low"], id),
                        s, InstrumentKind.Spectrograph, false, false, s == 1 && _sites.Count > 2 ? 2 : null),
                    // Site 0's fourth instrument is a polarimeter that exists but is never installed.
                    _ when s == 0 => new(new Instrument($"POL-{site.Code}1", ["polarimetry", "imaging", "filter:V"], id),
                        s, InstrumentKind.Polarimeter, false, NeverInstalled: true, null),
                    _ => new(new Instrument($"SPEC-{site.Code}2", ["spectroscopy", "slit:0.5", "slit:1.0", "resolution:high"], id),
                        s, InstrumentKind.Spectrograph, false, false, null),
                };

                IReadOnlyList<Telescope> compatible = k switch
                {
                    0 => site.Telescopes,
                    1 => [last],
                    2 => [first],
                    _ when spec.Kind == InstrumentKind.Polarimeter => [first],
                    _ => [site.Telescopes.Count > 1 ? site.Telescopes[1] : first],
                };
                foreach (var telescope in compatible)
                    spec.Instrument.AddCompatibleTelescope(telescope.Id);
                if (spec.PortableToSiteIndex is { } other)
                    spec.Instrument.AddCompatibleTelescope(_sites[other].Telescopes[0].Id);

                _instruments.Add(spec);
            }
        }
    }

    /// <summary>
    /// Night configuration: per date, instruments in id order go to a compatible telescope with a free port
    /// (latent port counts). Each instrument is on at most one telescope per date across all sites (I11).
    /// </summary>
    private void GenerateInstallations()
    {
        for (var n = 0; n < _profile.Nights; n++)
        {
            var rng = Rng("installations", n);
            var freePorts = new int[_telescopes.Count];
            for (var t = 0; t < _telescopes.Count; t++)
                freePorts[t] = _telescopePorts[t];

            foreach (var spec in _instruments)
            {
                var install = rng.Chance(90); // drawn for every instrument so the stream stays aligned
                if (spec.NeverInstalled || (!spec.AlwaysInstalled && !install))
                    continue;

                // A portable instrument alternates weekly between its home site and the other site.
                var siteIndex = spec.PortableToSiteIndex is { } other && (n / 7) % 2 == 1 ? other : spec.SiteIndex;
                var candidates = new List<Telescope>();
                foreach (var telescope in _sites[siteIndex].Telescopes)
                {
                    if (spec.Instrument.IsCompatibleWith(telescope.Id) && freePorts[telescope.Id - 1] > 0)
                        candidates.Add(telescope);
                }
                if (candidates.Count == 0)
                    continue;

                var chosen = candidates[rng.Next(0, candidates.Count)];
                freePorts[chosen.Id - 1]--;
                var night = _nightsBySite[siteIndex][n];
                _installations.Add(new InstrumentInstallation(night, chosen, spec.Instrument, id: _installations.Count + 1));
            }
        }
    }
}
