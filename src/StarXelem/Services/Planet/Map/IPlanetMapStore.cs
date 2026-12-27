namespace StarXelem.Services.Planet.Map;

/// <summary>
/// Base SQLite de la carte (<c>planets.db</c>) : amas calculés, lieux, repère et modèles de Nyx I. Elle est distincte de <c>database.db</c>,
/// que la reconstruction supprime : le calcul des rochers (plusieurs minutes) n'est refait que sur demande.
/// </summary>
public interface IPlanetMapStore
{
    /// <summary>Contenu de la base, sans les amas.</summary>
    Task<PlanetMapSummary> GetSummaryAsync(CancellationToken cancellationToken = default);

    /// <summary>Remplace le rayon, les lieux, le repère, les modèles et les signatures.</summary>
    Task SaveContextAsync(PlanetMapContext context, CancellationToken cancellationToken = default);

    /// <summary>Remplace les amas du minerai et enregistre son calcul.</summary>
    Task SaveMineralAsync(PlanetMineralRecord record, IReadOnlyList<PlanetMapCluster> clusters, CancellationToken cancellationToken = default);

    /// <summary>Enregistre un échec ou un minerai passé, sans toucher à ses amas.</summary>
    Task MarkMineralAsync(PlanetMineralRecord record, CancellationToken cancellationToken = default);

    /// <summary>Amas d'un minerai.</summary>
    Task<IReadOnlyList<PlanetMapCluster>> GetClustersAsync(string mineral, CancellationToken cancellationToken = default);

    /// <summary>Nombre d'amas de chaque minerai retenus par le filtre (même règle que <see cref="PlanetClusterFilter.Matches"/>).</summary>
    Task<IReadOnlyDictionary<string, int>> CountClustersAsync(PlanetClusterFilter filter, CancellationToken cancellationToken = default);
}
