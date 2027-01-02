namespace StarXelem.Services.Planet.Map;

/// <summary>
/// Filtres de l'écran carte (panneau de droite). Un ensemble vide ne filtre pas : rien de coché = tout afficher. Les bornes nulles non plus :
/// la borne haute du curseur veut dire « et plus ».
/// </summary>
/// <param name="GemMinerals">Minerais à gemmes, à pied ou en véhicule : leurs rochers n'ont pas de SCU, les bornes en SCU ne les écartent pas.</param>
/// <param name="MinScu">SCU minimaux du plus gros rocher prévu de l'amas.</param>
/// <param name="MaxScu">SCU maximaux du plus gros rocher.</param>
public sealed record PlanetClusterFilter(
    bool ApplyRule,
    IReadOnlySet<PlanetRockConfidence> Confidences,
    IReadOnlySet<string> GemMinerals,
    double? MinScu,
    double? MaxScu,
    int? MinRocks,
    int? MaxRocks,
    double? MinSlope,
    double? MaxSlope,
    IReadOnlySet<PlanetRuleCertainty> Certainties)
{
    public static PlanetClusterFilter Default { get; } = new(true, new HashSet<PlanetRockConfidence>(), new HashSet<string>(), null, null,
        null, null, null, null, new HashSet<PlanetRuleCertainty>());

    /// <summary>Rochers prévus de l'amas, avec ou sans la règle selon le filtre.</summary>
    public int RocksOf(PlanetMapCluster c) => ApplyRule ? c.RocksWithRule : c.Rocks;

    /// <summary>Modèles des rochers prévus, avec ou sans la règle selon le filtre.</summary>
    public IReadOnlyList<int> ModelsOf(PlanetMapCluster c) => ApplyRule ? c.ModelsWithRule : c.Models;

    /// <summary>SCU du plus gros rocher prévu, avec ou sans la règle selon le filtre.</summary>
    public double LargestScuOf(PlanetMapCluster c) => ApplyRule ? c.LargestScuWithRule : c.LargestScu;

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
        if ((MinScu is { } u0 && LargestScuOf(c) < u0 || MaxScu is { } u1 && LargestScuOf(c) > u1) && !GemMinerals.Contains(c.Mineral))
        {
            return false;
        }
        return true;
    }
}
