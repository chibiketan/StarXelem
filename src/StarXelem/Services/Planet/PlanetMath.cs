namespace StarXelem.Services.Planet;

/// <summary>Petits calculs communs au terrain, aux rochers et à la carte. L'ordre des opérations compte : les résultats sont comparés au bit près.</summary>
public static class PlanetMath
{
    /// <summary>Longueur d'un vecteur.</summary>
    public static double Length(double x, double y, double z) => Math.Sqrt(x * x + y * y + z * z);

    /// <summary>Distance en ligne droite (3D) entre deux points.</summary>
    public static double Distance(double ax, double ay, double az, double bx, double by, double bz) => Length(bx - ax, by - ay, bz - az);

    /// <summary>Partie décimale, de 0 à 1.</summary>
    public static double Frac(double x) => x - Math.Floor(x);

    /// <summary>Lissage cubique de 0 à 1 (<c>smoothstep</c>), borné aux deux bouts.</summary>
    public static double Smooth(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Interpolation entre quatre pixels voisins : ligne du haut (<paramref name="v00"/>, <paramref name="v01"/>), puis ligne du bas.</summary>
    /// <param name="fx">Position entre les deux colonnes, de 0 à 1.</param>
    /// <param name="fy">Position entre les deux lignes, de 0 à 1.</param>
    public static double Bilinear(double v00, double v01, double v10, double v11, double fx, double fy) =>
        (v00 * (1 - fx) + v01 * fx) * (1 - fy) + (v10 * (1 - fx) + v11 * fx) * fy;

    /// <summary>Poids d'interpolation arrondi au 1/256, comme une carte graphique.</summary>
    public static double RoundWeight(double weight) => Math.Round(weight * 256) / 256;

    /// <summary>Pente d'un angle en degrés, dans l'unité du calcul : 1 − cos(angle).</summary>
    public static double SlopeFromDegrees(double degrees) => 1 - Math.Cos(degrees * Math.PI / 180);

    /// <summary>Angle en degrés d'une pente 1 − cos(angle).</summary>
    public static double DegreesFromSlope(double slope) => Math.Acos(1 - slope) * 180 / Math.PI;

    /// <summary>Classe de taille d'un modèle de rocher parmi <paramref name="count"/>, d'après son affleurement minimal (en simple précision, comme le jeu).</summary>
    public static int SizeClass(int count, double aggregateSize) => Math.Clamp((int)((float)count * (float)aggregateSize), 0, count - 1);
}
