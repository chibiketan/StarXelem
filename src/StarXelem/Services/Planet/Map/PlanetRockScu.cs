namespace StarXelem.Services.Planet.Map;

/// <summary>
/// SCU d'un rocher : ceux de son modèle à l'échelle 1, multipliés par le cube de son échelle (<see cref="PlanetRockScale"/>). Ils ne dépendent pas du
/// minerai. Les modèles jamais mesurés en jeu sont estimés d'après leur taille au cube, calée sur le modèle de 9,34 m.
/// </summary>
public static class PlanetRockScu
{
    private const double ReferenceSize = 9.34;
    private const double ReferenceScu = 6.98;

    /// <summary>SCU à l'échelle 1, tirés des rochers mesurés en jeu (5 rochers pour le 0590, 2 pour le 1530, un seul pour les deux autres).</summary>
    private static readonly Dictionary<string, double> Measured = new(StringComparer.OrdinalIgnoreCase)
    {
        ["rock_02_bld_a_0590"] = 1.76,
        ["rock_02_bld_a_1050"] = ReferenceScu,
        ["rock_02_bld_a_1290"] = 19.6,
        ["rock_02_bld_a_1530"] = 22.56,
    };

    /// <summary>Le modèle a été mesuré en jeu : ses SCU sont calculés, pas estimés.</summary>
    public static bool IsMeasured(string model) => Measured.ContainsKey(model);

    /// <summary>SCU d'un rocher du modèle à cette échelle.</summary>
    /// <param name="model">Nom du modèle (<see cref="PlanetGeoAsset.Name"/>).</param>
    /// <param name="size">Taille du modèle à l'échelle 1, en mètres.</param>
    public static double Of(string model, double size, double scale)
    {
        var atScaleOne = Measured.TryGetValue(model, out var scu) ? scu : ReferenceScu * Math.Pow(size / ReferenceSize, 3);
        return atScaleOne * Math.Pow(scale, 3);
    }

    /// <summary>Fourchette de SCU des rochers du modèle, quand leur échelle n'est pas calculée.</summary>
    public static (double Min, double Max) Range(PlanetMapRockModel model) =>
        (Of(model.Name, model.Size, PlanetRockScale.Round(model.RandomScaleMin)), Of(model.Name, model.Size, PlanetRockScale.Round(model.RandomScaleMax)));
}
