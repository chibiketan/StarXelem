namespace StarXelem.Services.Planet.Map;

/// <summary>Mode conception : base vide en mémoire.</summary>
public sealed class DesignPlanetMapStore : IPlanetMapStore
{
    public Task<PlanetMapSummary> GetSummaryAsync(CancellationToken cancellationToken = default) => Task.FromResult(PlanetMapSummary.Empty);

    public Task SaveContextAsync(PlanetMapContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task SaveMineralAsync(PlanetMineralRecord record, IReadOnlyList<PlanetMapCluster> clusters, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task MarkMineralAsync(PlanetMineralRecord record, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<IReadOnlyList<PlanetMapCluster>> GetClustersAsync(string mineral, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PlanetMapCluster>>([]);

    public Task<IReadOnlyDictionary<string, int>> CountClustersAsync(PlanetClusterFilter filter, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, int>>(new Dictionary<string, int>());
}
