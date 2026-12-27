namespace StarXelem.Services.Planet.Map;

/// <summary>Cap et déplacement dans le repère de la planète, comme la boussole et les marqueurs du HUD.</summary>
public static class PlanetMapGeo
{
    /// <summary>Cap de a vers b, en degrés de 0 à 360 : <c>atan2(b̂ · est, b̂ · nord)</c> dans le repère local de a. Vérifié en jeu.</summary>
    public static double Heading(double ax, double ay, double az, double bx, double by, double bz)
    {
        if (PlanetMath.Length(ax, ay, az) < 1e-9 || PlanetMath.Length(bx, by, bz) < 1e-9)
        {
            return 0;
        }
        var frame = LocalFrame.At(UnitVector.FromPosition(ax, ay, az));
        var to = UnitVector.FromPosition(bx, by, bz);
        var heading = Math.Atan2(to.Dot(frame.East), to.Dot(frame.North)) * 180 / Math.PI;
        return (heading % 360 + 360) % 360;
    }

    /// <summary>Angle à tourner pour passer du cap <paramref name="from"/> au cap <paramref name="to"/>, de −180 à 180° (positif vers la droite).</summary>
    public static double TurnAngle(double from, double to) => ((to - from) % 360 + 540) % 360 - 180;

    /// <summary>
    /// Point atteint depuis a en avançant de <paramref name="horizontal"/> mètres au cap donné, à altitude constante (grand cercle), puis en
    /// montant de <paramref name="vertical"/> mètres. Même repère de cap que <see cref="Heading"/>.
    /// </summary>
    public static (double X, double Y, double Z) Move(double ax, double ay, double az, double heading, double horizontal, double vertical)
    {
        var r = PlanetMath.Length(ax, ay, az);
        if (r < 1e-9)
        {
            return (ax, ay, az);
        }
        var (up, east, north) = LocalFrame.At(UnitVector.FromPosition(ax, ay, az));
        var (sinH, cosH) = Math.SinCos(heading * Math.PI / 180);
        var (sinA, cosA) = Math.SinCos(horizontal / r);
        r += vertical;
        return ((up.X * cosA + (north.X * cosH + east.X * sinH) * sinA) * r,
            (up.Y * cosA + (north.Y * cosH + east.Y * sinH) * sinA) * r,
            (up.Z * cosA + north.Z * cosH * sinA) * r);
    }

    /// <summary>Lieu le plus proche d'un point, parmi ceux retenus par le filtre.</summary>
    public static PlanetMapPlace? Nearest(IEnumerable<PlanetMapPlace> places, double x, double y, double z, Func<PlanetMapPlace, bool>? filter = null) =>
        places.Where(p => filter is null || filter(p)).MinBy(p => PlanetMath.Distance(p.X, p.Y, p.Z, x, y, z));
}
