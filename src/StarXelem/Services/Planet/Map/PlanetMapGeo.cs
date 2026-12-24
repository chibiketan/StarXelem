using StarXelem.Services.Mining;

namespace StarXelem.Services.Planet.Map;

/// <summary>Cap et distance dans le repère de la planète, comme la boussole et les marqueurs du HUD.</summary>
public static class PlanetMapGeo
{
    /// <summary>
    /// Cap de a vers b, en degrés de 0 à 360 : <c>est = normalise(−â.y, â.x, 0)</c>, <c>nord = â × est</c>,
    /// <c>cap = atan2(b̂ · est, b̂ · nord)</c>. Vérifié en jeu.
    /// </summary>
    public static double Heading(double ax, double ay, double az, double bx, double by, double bz)
    {
        var na = Math.Sqrt(ax * ax + ay * ay + az * az);
        var nb = Math.Sqrt(bx * bx + by * by + bz * bz);
        if (na < 1e-9 || nb < 1e-9)
        {
            return 0;
        }
        ax /= na;
        ay /= na;
        az /= na;
        bx /= nb;
        by /= nb;
        bz /= nb;
        var el = Math.Sqrt(ay * ay + ax * ax);
        double ex, ey;
        if (el < 1e-12)
        {
            // au pôle, l'est n'est pas défini : on prend l'axe y
            ex = 0;
            ey = 1;
        }
        else
        {
            ex = -ay / el;
            ey = ax / el;
        }
        // nord = â × est (est.z = 0)
        var nx = -az * ey;
        var ny = az * ex;
        var nz = ax * ey - ay * ex;
        var cap = Math.Atan2(bx * ex + by * ey, bx * nx + by * ny + bz * nz) * 180 / Math.PI;
        return (cap % 360 + 360) % 360;
    }

    /// <summary>Distance en ligne droite (3D), en mètres, comme les marqueurs du jeu.</summary>
    public static double Distance(double ax, double ay, double az, double bx, double by, double bz)
    {
        double dx = bx - ax, dy = by - ay, dz = bz - az;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>
    /// Point atteint depuis a en avançant de <paramref name="horizontal"/> mètres au cap donné, à altitude constante (grand cercle), puis en
    /// montant de <paramref name="vertical"/> mètres. Même repère de cap que <see cref="Heading"/>.
    /// </summary>
    public static (double X, double Y, double Z) Move(double ax, double ay, double az, double heading, double horizontal, double vertical)
    {
        var r = Math.Sqrt(ax * ax + ay * ay + az * az);
        if (r < 1e-9)
        {
            return (ax, ay, az);
        }
        ax /= r;
        ay /= r;
        az /= r;
        var el = Math.Sqrt(ay * ay + ax * ax);
        // au pôle, l'est n'est pas défini : on prend l'axe y, comme Heading
        var (ex, ey) = el < 1e-12 ? (0d, 1d) : (-ay / el, ax / el);
        double nx = -az * ey, ny = az * ex, nz = ax * ey - ay * ex;
        var (sinH, cosH) = Math.SinCos(heading * Math.PI / 180);
        var (sinA, cosA) = Math.SinCos(horizontal / r);
        r += vertical;
        return ((ax * cosA + (nx * cosH + ex * sinH) * sinA) * r,
            (ay * cosA + (ny * cosH + ey * sinH) * sinA) * r,
            (az * cosA + nz * cosH * sinA) * r);
    }

    /// <summary>Lieu le plus proche d'un point, parmi ceux retenus par le filtre.</summary>
    public static PlanetMapPlace? Nearest(IEnumerable<PlanetMapPlace> places, double x, double y, double z, Func<PlanetMapPlace, bool>? filter = null)
    {
        PlanetMapPlace? best = null;
        var bestD = double.MaxValue;
        foreach (var p in places)
        {
            if (filter is not null && !filter(p))
            {
                continue;
            }
            var d = Distance(p.X, p.Y, p.Z, x, y, z);
            if (d < bestD)
            {
                bestD = d;
                best = p;
            }
        }
        return best;
    }
}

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

/// <summary>Signature radar d'un rocher de minerai sur Nyx I.</summary>
public sealed record PlanetMapMineralInfo(string Key, int Signature);

/// <summary>Choix de la signature des rochers de Nyx I parmi les rochers minables du p4k.</summary>
public static class PlanetRockSignatures
{
    /// <summary>Signature de tous les rochers à miner à pied, sur Nyx I comme ailleurs.</summary>
    public const int Fps = 3000;

    /// <summary>Signature de tous les rochers à miner en véhicule, sur Nyx I comme ailleurs.</summary>
    public const int GroundVehicle = 4000;

    /// <summary>
    /// Signature par minerai : celle du rocher propre à Nyx I (<see cref="MineralSignatureSelection.IsNyx1Rock"/>) s'il en existe un, sinon celle du
    /// premier rocher trouvé.
    /// </summary>
    public static IReadOnlyList<PlanetMapMineralInfo> Pick(IEnumerable<MineableRockSignature> rocks, IEnumerable<string> keys)
    {
        var all = rocks.ToList();
        var result = new List<PlanetMapMineralInfo>();
        foreach (var key in keys)
        {
            var candidates = all.Where(r => string.Equals(r.Signature.MineralKey, key, StringComparison.OrdinalIgnoreCase)).ToList();
            var chosen = candidates.FirstOrDefault(r => MineralSignatureSelection.IsNyx1Rock(r.RecordName)) ?? candidates.FirstOrDefault();
            if (chosen is not null)
            {
                result.Add(new PlanetMapMineralInfo(key, chosen.Signature.BaseSignature));
            }
        }
        return result;
    }
}

/// <summary>Certitude de la règle de la roche nue pour un amas (choix du 2026-12-21).</summary>
public enum PlanetRuleCertainty
{
    /// <summary>L'amas est dans les deux listes, avec et sans la règle.</summary>
    Sure,

    /// <summary>L'amas n'est que dans une des deux listes : la règle le crée ou le supprime.</summary>
    Uncertain,
}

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
