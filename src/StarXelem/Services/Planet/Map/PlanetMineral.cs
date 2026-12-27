namespace StarXelem.Services.Planet.Map;

/// <summary>Minerai d'une planète : une ressource minable et ses distributions (l'or en a deux, granite_01 et granite_02).</summary>
/// <param name="Key">Nom du fichier <c>.resource</c> (<c>gold</c>, <c>savrilium</c>…), qui est aussi la clé des signatures minérales.</param>
/// <param name="Draws">Distributions de la ressource, dans l'ordre du <c>.ale</c>.</param>
public sealed record PlanetMineral(string Key, string ResourceGuid, IReadOnlyList<PlanetDistributionDraw> Draws)
{
    /// <summary>
    /// Durée relative du calcul : secondes mesurées le 2026-12-24 en Release sur 32 fils (LIVE 5.0.205.51942), pour estimer le temps restant.
    /// Un minerai inconnu compte pour <see cref="UnknownCost"/>.
    /// </summary>
    private static readonly Dictionary<string, double> Costs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gold"] = 2.4, ["bexalite"] = 2.2, ["titanium"] = 1.6, ["torite"] = 1.4, ["aslarite"] = 1.4, ["agricium"] = 1.3, ["laranite"] = 1.7,
        ["hephaestanite"] = 2.3, ["tin"] = 2.4, ["copper"] = 3, ["aluminum"] = 2.7, ["quartz"] = 3, ["savrilium"] = 0.4, ["glacosite"] = 6.8,
        ["feynmaline"] = 6.9, ["aphorite"] = 0.5, ["dolivine"] = 5.3, ["sadaryx"] = 0.1, ["beryl"] = 0.2,
    };

    private const double UnknownCost = 2;

    /// <summary>Durée relative de tous les minerais connus, tant que ceux de la version du jeu ne sont pas lus.</summary>
    public static double KnownCost => Costs.Values.Sum();

    /// <summary>Nombre de minerais connus, tant que ceux de la version du jeu ne sont pas lus.</summary>
    public static int KnownCount => Costs.Count;

    /// <summary>Durée relative de la préparation (lecture du catalogue et cellules gagnantes), dans la même unité que <see cref="Cost"/>.</summary>
    public const double PreparationCost = 11;

    /// <summary>Durée relative du calcul de ce minerai.</summary>
    public double Cost => CostOf(Key);

    /// <summary>Durée relative du calcul d'un minerai, d'après sa clé.</summary>
    public static double CostOf(string key) => Costs.GetValueOrDefault(key, UnknownCost);

    /// <summary>Durée probable sur ce PC, avant toute mesure : le calcul occupe tous les fils du processeur sauf un.</summary>
    public static TimeSpan Estimate(double cost) => TimeSpan.FromSeconds(cost * 31 / Math.Clamp(Environment.ProcessorCount - 1, 1, 31));

    /// <summary>Minerais de la planète : les ressources minables (pas les plantes), dans l'ordre de leur première distribution.</summary>
    public static IReadOnlyList<PlanetMineral> FromDraws(IReadOnlyList<PlanetDistributionDraw> draws, PlanetGeoCatalog catalog)
    {
        var result = new List<PlanetMineral>();
        foreach (var g in draws.GroupBy(d => d.Resource.PlanetResourceGuid))
        {
            if (!catalog.Resources.TryGetValue(g.Key, out var resource) || !resource.Minable)
            {
                continue;
            }
            result.Add(new PlanetMineral(resource.Name, g.Key, g.ToList()));
        }
        return result;
    }
}
