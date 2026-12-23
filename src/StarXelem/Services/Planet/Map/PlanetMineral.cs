namespace StarXelem.Services.Planet.Map;

/// <summary>Minerai d'une planète : une ressource minable et ses distributions (l'or en a deux, granite_01 et granite_02).</summary>
/// <param name="Key">Nom du fichier <c>.resource</c> (<c>gold</c>, <c>savrilium</c>…), qui est aussi la clé des signatures minérales.</param>
/// <param name="Draws">Distributions de la ressource, dans l'ordre du <c>.ale</c>.</param>
public sealed record PlanetMineral(string Key, string ResourceGuid, IReadOnlyList<PlanetDistributionDraw> Draws)
{
    /// <summary>
    /// Durée relative du calcul : secondes mesurées le 2026-12-23 en Release sur 32 fils (LIVE 5.0.205.33738), pour estimer le temps restant.
    /// Un minerai inconnu compte pour 6.
    /// </summary>
    private static readonly Dictionary<string, double> Costs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gold"] = 9, ["bexalite"] = 9.5, ["titanium"] = 6.2, ["torite"] = 5.9, ["aslarite"] = 5.5, ["agricium"] = 6.5, ["laranite"] = 6.6,
        ["hephaestanite"] = 10, ["tin"] = 10.8, ["copper"] = 11.8, ["aluminum"] = 11.3, ["quartz"] = 11.7, ["savrilium"] = 2, ["glacosite"] = 62,
        ["feynmaline"] = 62, ["aphorite"] = 1.2, ["dolivine"] = 0.1, ["sadaryx"] = 0.1, ["beryl"] = 0.6,
    };

    /// <summary>Durée relative de tous les minerais connus, tant que ceux de la version du jeu ne sont pas lus.</summary>
    public static double KnownCost => Costs.Values.Sum();

    /// <summary>Durée relative de la préparation (lecture du catalogue et cellules gagnantes), dans la même unité que <see cref="Cost"/>.</summary>
    public const double PreparationCost = 15;

    /// <summary>Durée relative du calcul de ce minerai.</summary>
    public double Cost => Costs.GetValueOrDefault(Key, 6);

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
