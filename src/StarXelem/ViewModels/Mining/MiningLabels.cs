using System.Globalization;
using StarXelem.Services.Mining;

namespace StarXelem.ViewModels.Mining;

/// <summary>Libellés et formats de l'écran Minage (traductions validées avec la maquette A v3).</summary>
internal static class MiningLabels
{
    public static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    public static string Placement(string placement) => placement switch
    {
        "Asteroid" => "astéroïde",
        "Surface" => "surface",
        _ => placement.ToLowerInvariant(),
    };

    public static string PlacementTitle(string placement) => placement switch
    {
        "Asteroid" => "Astéroïde",
        "Surface" => "Surface",
        _ => placement,
    };

    public static string Rarity(string rarity) => rarity switch
    {
        "Common" => "commun",
        "Uncommon" => "peu commun",
        "Rare" => "rare",
        "Epic" => "épique",
        "Legendary" => "légendaire",
        _ => rarity.ToLowerInvariant(),
    };

    public static string RarityTitle(string rarity) => rarity switch
    {
        "Common" => "Commun",
        "Uncommon" => "Peu commun",
        "Rare" => "Rare",
        "Epic" => "Épique",
        "Legendary" => "Légendaire",
        _ => rarity,
    };

    /// <summary>Ordre des raretés, de la plus rare à la plus commune.</summary>
    public static int RarityRank(string rarity) => rarity switch
    {
        "Legendary" => 0,
        "Epic" => 1,
        "Rare" => 2,
        "Uncommon" => 3,
        "Common" => 4,
        _ => 5,
    };

    /// <summary>« astéroïde légendaire », « surface rare, variante RCD », « surface légendaire, Nyx I ».</summary>
    public static string RockDetail(MiningRock rock) =>
        $"{Placement(rock.Placement)} {Rarity(rock.Rarity)}{(rock.IsRcd ? ", variante RCD" : string.Empty)}{(rock.IsNyx1 ? ", Nyx I" : string.Empty)}";

    public static string Difficulty(MiningDifficulty difficulty) => difficulty switch
    {
        MiningDifficulty.Easy => "Facile",
        MiningDifficulty.Medium => "Moyen",
        MiningDifficulty.Hard => "Difficile",
        MiningDifficulty.VeryHard => "Très difficile",
        _ => "Impossible",
    };

    public static string Number(float value, int decimals = 0) => value.ToString("N" + decimals, French);

    public static string Mass(float kg) => float.IsFinite(kg) ? Number(kg) : "∞";

    /// <summary>Ratio entre 0 et 1 affiché en pourcentage : « 31,9 % ».</summary>
    public static string Percent(float ratio, int decimals = 1) => Number(ratio * 100f, decimals) + " %";

    /// <summary>Pourcentage déjà exprimé sur 100 : « 9,7 ».</summary>
    public static string Share(float percentage) => percentage.ToString("0.#", French);

    public static string Factor(float factor) => "×" + factor.ToString("0.00", French);

    public static string Minutes(float minutes) => Number(minutes, minutes >= 10 ? 0 : 1) + " min";

    public static string StatName(MiningStat stat) => stat switch
    {
        MiningStat.FracturePower => "puissance",
        MiningStat.ExtractionPower => "extraction",
        MiningStat.Resistance => "résistance",
        MiningStat.Instability => "instabilité",
        MiningStat.OptimalWindowSize => "fenêtre",
        MiningStat.OptimalChargeRate => "charge optimale",
        MiningStat.OverchargeRate => "surcharge",
        MiningStat.ShatterDamage => "éclatement",
        MiningStat.ClusterFactor => "agrégat",
        MiningStat.InertFilter => "filtre inerte",
        _ => stat.ToString(),
    };

    /// <summary>Résumé des modificateurs : « puissance ×1,25 · résistance ×0,85 ».</summary>
    public static string ModifierSummary(IEnumerable<MiningStatModifier> modifiers) =>
        string.Join(" · ", modifiers.Select(m => $"{StatName(m.Stat)} {(m.IsMultiplicative ? Factor(m.Value) : (m.Value >= 0 ? "+" : string.Empty) + Number(m.Value, 2))}"));

    /// <summary>Produit des facteurs multiplicatifs d'une statistique.</summary>
    public static float FactorOf(IEnumerable<MiningStatModifier> modifiers, MiningStat stat) =>
        modifiers.Where(m => m.Stat == stat && m.IsMultiplicative).Aggregate(1f, (factor, m) => factor * m.Value);
}
