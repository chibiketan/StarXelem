namespace StarXelem.Services.Planet.Map;

/// <summary>Amas repéré par son minerai et sa cellule.</summary>
public readonly record struct PlanetMapCellKey(string Mineral, byte Face, int Cx, int Cy)
{
    public static PlanetMapCellKey Of(PlanetMapCluster c) => new(c.Mineral, c.Face, c.Cx, c.Cy);
}

/// <summary>Rocher dessiné un par un, de près.</summary>
/// <param name="Point">Position sur la sphère unité.</param>
/// <param name="Size">Taille du modèle à l'échelle 1, en mètres.</param>
/// <param name="Model">Numéro du modèle (<see cref="PlanetMapRockModel.Index"/>).</param>
/// <param name="Scale">Échelle du rocher dans le jeu (<see cref="PlanetRockScale"/>).</param>
/// <param name="WithoutRule">Présent sans la règle de la roche nue.</param>
/// <param name="WithRule">Gardé par la règle.</param>
public sealed record PlanetMapRock(UnitVector Point, double Size, int Model, double Scale, bool WithoutRule, bool WithRule)
{
    public bool IsShown(bool applyRule) => applyRule ? WithRule : WithoutRule;
}

/// <summary>
/// Rochers des amas de la vue, recalculés à la demande : la base de la carte ne garde que les amas, et une cellule se
/// recalcule en une fraction de seconde.
/// </summary>
public sealed class PlanetRockDetails
{
    private readonly PlanetTerrain _terrain;
    private readonly PlanetRockPlacement _placement;
    private readonly Dictionary<string, PlanetMineral> _minerals;

    public PlanetRockDetails(PlanetTerrain terrain, PlanetGeoCatalog catalog)
    {
        _terrain = terrain;
        _placement = new PlanetRockPlacement(terrain, catalog) { MaxParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
        _minerals = PlanetMineral.FromDraws(PlanetDistributionThresholds.Compute(terrain.Data, catalog), catalog)
            .ToDictionary(m => m.Key, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Rochers de chaque amas. Un amas que le terrain chargé ne redonne pas à l'identique (calculé pour une autre version du jeu) a une liste vide :
    /// la carte garde alors son rond.
    /// </summary>
    public IReadOnlyDictionary<PlanetMapCellKey, IReadOnlyList<PlanetMapRock>> Compute(IReadOnlyList<PlanetMapCluster> clusters, CancellationToken cancellationToken = default)
    {
        var result = clusters.Select(PlanetMapCellKey.Of).Distinct().ToDictionary(k => k, _ => (IReadOnlyList<PlanetMapRock>)[]);
        foreach (var group in clusters.GroupBy(c => c.Mineral, StringComparer.OrdinalIgnoreCase))
        {
            if (!_minerals.TryGetValue(group.Key, out var mineral))
            {
                continue;
            }
            var byCell = group.ToLookup(c => (c.Face, c.Cx, c.Cy));
            // la base ne dit pas quelle distribution a gagné la cellule (l'or en a deux) : on garde celle qui redonne les modèles enregistrés
            foreach (var draw in mineral.Draws)
            {
                var cells = byCell.Select(g => new PlanetWinningCell(g.Key.Face, g.Key.Cx, g.Key.Cy, (byte)draw.Index)).ToList();
                foreach (var rocks in _placement.Place(draw, cells, cancellationToken: cancellationToken).GroupBy(r => (r.Face, r.Cx, r.Cy)))
                {
                    var cluster = byCell[rocks.Key].First();
                    if (!SameModels(rocks.Where(r => r.WithoutRule), cluster.Models) || !SameModels(rocks.Where(r => r.WithRule), cluster.ModelsWithRule)
                        || Math.Abs(rocks.First().DrawRatio - cluster.DrawRatio) > 1e-6)
                    {
                        continue;
                    }
                    result[PlanetMapCellKey.Of(cluster)] = rocks
                        .Select(r =>
                        {
                            var asset = _placement.Model(r.Model).Asset;
                            return new PlanetMapRock(_terrain.CubeToSphere(r.Face, r.U, r.V), asset.Size, r.Model, PlanetRockScale.Of(asset, r.Seed, r.Aggregate),
                                r.WithoutRule, r.WithRule);
                        })
                        .ToList();
                }
            }
        }
        return result;
    }

    private static bool SameModels(IEnumerable<PlanetRock> rocks, IReadOnlyList<int> models) =>
        rocks.Select(r => r.Model).Order().SequenceEqual(models.Order());
}
