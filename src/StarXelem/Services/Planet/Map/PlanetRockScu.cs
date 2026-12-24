namespace StarXelem.Services.Planet.Map;

/// <summary>
/// SCU estimés d'un rocher d'après la taille de son modèle (choix du 2026-12-21) : proportionnels au volume, donc à la taille au cube, calés sur
/// le rocher de savrilium mesuré en jeu (9,34 m = 7,46 SCU), puis multipliés par l'échelle aléatoire inconnue, de 0,57 à 1,73.
/// La même règle sert pour tous les minerais : la valeur est marquée « estimée ».
/// </summary>
public static class PlanetRockScu
{
    public const double ReferenceSize = 9.34;
    public const double ReferenceScu = 7.46;
    public const double ScaleMin = 0.57;
    public const double ScaleMax = 1.73;

    /// <summary>SCU à l'échelle 1.</summary>
    public static double AtScaleOne(double size) => ReferenceScu * Math.Pow(size / ReferenceSize, 3);

    /// <summary>Fourchette de SCU d'un rocher du modèle.</summary>
    public static (double Min, double Max) Range(double size)
    {
        var s = AtScaleOne(size);
        return (s * ScaleMin, s * ScaleMax);
    }
}
