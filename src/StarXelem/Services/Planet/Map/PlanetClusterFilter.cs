namespace StarXelem.Services.Planet.Map;

/// <summary>
/// Filtres de l'écran carte (panneau de droite). Un ensemble vide ne filtre pas : rien de coché = tout afficher. Les bornes nulles non plus :
/// la borne haute du curseur veut dire « et plus ».
/// </summary>
public sealed record PlanetClusterFilter(
    bool ApplyRule,
    IReadOnlySet<PlanetRockConfidence> Confidences,
    IReadOnlySet<int> ModelIndices,
    int? MinRocks,
    int? MaxRocks,
    double? MinSlope,
    double? MaxSlope,
    IReadOnlySet<PlanetRuleCertainty> Certainties)
{
    public static PlanetClusterFilter Default { get; } = new(true, new HashSet<PlanetRockConfidence>(), new HashSet<int>(), null, null, null, null,
        new HashSet<PlanetRuleCertainty>());

    /// <summary>Rochers prévus de l'amas, avec ou sans la règle selon le filtre.</summary>
    public int RocksOf(PlanetMapCluster c) => ApplyRule ? c.RocksWithRule : c.Rocks;

    /// <summary>Modèles des rochers prévus, avec ou sans la règle selon le filtre.</summary>
    public IReadOnlyList<int> ModelsOf(PlanetMapCluster c) => ApplyRule ? c.ModelsWithRule : c.Models;

    public static PlanetRuleCertainty CertaintyOf(PlanetMapCluster c) =>
        c.Rocks > 0 && c.RocksWithRule > 0 ? PlanetRuleCertainty.Sure : PlanetRuleCertainty.Uncertain;

    public bool Matches(PlanetMapCluster c)
    {
        var n = RocksOf(c);
        if (n <= 0)
        {
            return false;
        }
        if (Confidences.Count > 0 && !Confidences.Contains(c.Confidence))
        {
            return false;
        }
        if (MinRocks is { } a && n < a || MaxRocks is { } b && n > b)
        {
            return false;
        }
        if (MinSlope is { } s0 && c.SlopeDeg < s0 || MaxSlope is { } s1 && c.SlopeDeg > s1)
        {
            return false;
        }
        if (Certainties.Count > 0 && !Certainties.Contains(CertaintyOf(c)))
        {
            return false;
        }
        if (ModelIndices.Count > 0 && !ModelsOf(c).Any(ModelIndices.Contains))
        {
            return false;
        }
        return true;
    }
}
