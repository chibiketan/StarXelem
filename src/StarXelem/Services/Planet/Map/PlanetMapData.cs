namespace StarXelem.Services.Planet.Map;

/// <summary>Données de Nyx I lues dans le p4k sélectionné, partagées par le fond de carte et le calcul des rochers.</summary>
/// <param name="GameVersion">Version du jeu qui a produit les données.</param>
/// <param name="Source">Index des fichiers de planète du p4k.</param>
/// <param name="Terrain">Terrain de la planète, avec les terres émergées.</param>
/// <param name="Catalog">Géologies, modèles de rochers et ressources des planètes.</param>
/// <param name="Places">Lieux de la planète, avec leur réglage de carte.</param>
/// <param name="Frame">Centre et rotation de la planète dans le repère du système.</param>
/// <param name="LandA">Pente de l'ajustement de l'altitude des terres (altitude = a·E + b, E : altitude brute de la carte globale).</param>
/// <param name="LandB">Ordonnée à l'origine de ce même ajustement, en mètres.</param>
/// <param name="RockSignatures">Signatures des rochers du p4k, lues seulement si on les demande (voir <see cref="MineralInfosAsync"/>).</param>
public sealed record PlanetMapData(
    PlanetGameVersion GameVersion,
    PlanetFileSource Source,
    PlanetTerrain Terrain,
    PlanetGeoCatalog Catalog,
    IReadOnlyList<PlanetPoi> Places,
    PlanetFrame Frame,
    double LandA,
    double LandB,
    Lazy<Task<IReadOnlyList<StarXelem.Services.Mining.MineableRockSignature>>> RockSignatures)
{
    /// <summary>Vrai si le point est sous le niveau de l'eau, d'après la carte globale (comme le masque des terres du calcul).</summary>
    public bool IsWater(UnitVector p)
    {
        var el = Terrain.Data.GlobalElevation;
        var (u, v) = PlanetTerrain.GameUv(p);
        var x = u * PlanetTerrainData.GlobalWidth;
        var y = v * PlanetTerrainData.GlobalHeight;
        var ix = (int)Math.Floor(x);
        var iy = (int)Math.Floor(y);
        var fx = x - ix;
        var fy = y - iy;
        double Q(int a, int b) => el[Math.Clamp(a, 0, PlanetTerrainData.GlobalHeight - 1) * PlanetTerrainData.GlobalWidth + (b & (PlanetTerrainData.GlobalWidth - 1))];
        var e = (Q(iy, ix) * (1 - fx) + Q(iy, ix + 1) * fx) * (1 - fy) + (Q(iy + 1, ix) * (1 - fx) + Q(iy + 1, ix + 1) * fx) * fy;
        return LandA * e + LandB <= 0;
    }

    /// <summary>
    /// Signature d'un rocher de chaque minerai sur Nyx I (rochers V5 d'abord). La lecture parcourt toutes les entités du p4k, qui restent ensuite en
    /// mémoire (environ 730 Mo) : ne l'appeler que si la base de la carte n'a pas encore les signatures de cette version du jeu.
    /// </summary>
    public async Task<IReadOnlyList<PlanetMapMineralInfo>> MineralInfosAsync(IReadOnlyList<PlanetMineral> minerals) =>
        PlanetRockSignatures.Pick(await RockSignatures.Value.ConfigureAwait(false), minerals.Select(m => m.Key));

    /// <summary>Lieux à enregistrer dans la base de la carte (nom affiché, réglage, hub).</summary>
    public IReadOnlyList<PlanetMapPlace> MapPlaces() =>
        Places.Select(p => new PlanetMapPlace(p.DisplayName, p.Preset?.Name ?? "", p.IsVisibleOnStarmap, p.X, p.Y, p.Z)).ToList();

    /// <summary>Modèles de rochers qui portent au moins un minerai.</summary>
    public IReadOnlyList<PlanetMapRockModel> MapModels(PlanetRockPlacement placement, IReadOnlyList<PlanetMineral> minerals) =>
        placement.Models.SelectMany(m => m)
            .Where(m => minerals.Any(x => x.Draws.Any(d => PlanetRockPlacement.Carries(m.Asset, d.Distribution))))
            .Select(m => new PlanetMapRockModel(m.Index, m.Asset.Name, m.Asset.Size, m.Asset.RandomScaleMin, m.Asset.RandomScaleMax))
            .ToList();
}

/// <summary>Version du jeu d'un p4k.</summary>
/// <param name="Key">Clé de comparaison : canal et numéro de changement (<c>RequestedP4ChangeNum</c>).</param>
/// <param name="Label">Libellé affiché (« LIVE 5.0.205.33738 »).</param>
public sealed record PlanetGameVersion(string Key, string Label);
