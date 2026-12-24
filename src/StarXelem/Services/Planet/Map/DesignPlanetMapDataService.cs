namespace StarXelem.Services.Planet.Map;

/// <summary>Mode conception : aucune donnée.</summary>
public sealed class DesignPlanetMapDataService : IPlanetMapDataService
{
    public PlanetGameVersion? CurrentVersion => null;

    public event EventHandler? CurrentVersionChanged
    {
        add { }
        remove { }
    }

    public Task<PlanetMapData?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult<PlanetMapData?>(null);
}
