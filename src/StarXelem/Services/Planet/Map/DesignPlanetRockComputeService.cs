namespace StarXelem.Services.Planet.Map;

/// <summary>Mode conception : aucun calcul.</summary>
public sealed class DesignPlanetRockComputeService : IPlanetRockComputeService
{
    public bool IsRunning => false;

    public bool IsStopping => false;

    public PlanetComputeProgress? Progress => null;

    public PlanetComputeFailure? LastFailure => null;

    public event EventHandler? StateChanged
    {
        add { }
        remove { }
    }

    public event EventHandler<string>? MineralSaved
    {
        add { }
        remove { }
    }

    public bool Start(bool recomputeAll = false) => false;

    public void Stop()
    {
    }

    public Task SkipAndContinueAsync(string mineral) => Task.CompletedTask;
}
