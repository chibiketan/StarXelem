using System.Xml.Linq;

namespace StarXelem.Services.Planet;

/// <summary>
/// Repère tournant d'une planète : passage du repère <c>Root</c> du système (celui de <c>/showlocation</c>, en mètres) au repère de la
/// planète (celui des listes de StarXelem et de la ligne <c>Zone: nyx1 Pos:</c> de la console), et retour.
/// </summary>
/// <remarks>
/// <c>planète = R(axe, −θ(t)) · (root − centre)</c>, avec <c>θ(t) = θ_ref + 360° × (t − t_ref) / période</c> (note d'implémentation, § 4.2).
/// Le centre, l'axe et la période sont lus dans le p4k (<see cref="Read"/>) ; l'angle de départ ne figure pas dans les données : il est
/// mesuré en jeu (<see cref="Nyx1ThetaRefDeg"/>).
/// </remarks>
/// <param name="CenterX">Centre de la planète dans le repère du système, en mètres (<c>pos</c> de l'enfant de <c>&lt;système&gt;.xml</c>).</param>
/// <param name="AxisX">Axe de rotation, unitaire (<c>planetAxis</c>).</param>
/// <param name="RotationPeriodHours">Durée d'un tour, en heures (<c>planetRotationSpeed</c>).</param>
/// <param name="ThetaRefDeg">Angle entre les deux repères à <paramref name="RefUtc"/>, en degrés.</param>
/// <param name="RefUtc">Instant de référence, en UTC.</param>
public sealed record PlanetFrame(
    double CenterX, double CenterY, double CenterZ,
    double AxisX, double AxisY, double AxisZ,
    double RotationPeriodHours, double ThetaRefDeg, DateTime RefUtc)
{
    /// <summary>Angle de départ de Nyx I, recalé en jeu le 2026-12-21 sur 3 copies horodatées par SNTP (±0,0004°, soit ±6 m), LIVE 5.0.205.33738.</summary>
    public const double Nyx1ThetaRefDeg = 94.1652;

    /// <summary>Instant de référence de <see cref="Nyx1ThetaRefDeg"/>.</summary>
    public static readonly DateTime Nyx1RefUtc = new(2026, 12, 21, 8, 0, 0, DateTimeKind.Utc);

    /// <summary>Vitesse de rotation, en degrés par seconde.</summary>
    public double DegreesPerSecond => 360 / (RotationPeriodHours * 3600);

    /// <summary>Angle entre les deux repères à l'instant <paramref name="utc"/>, en degrés (non ramené à 360°).</summary>
    public double Theta(DateTime utc) => ThetaRefDeg + DegreesPerSecond * (ToUtc(utc) - RefUtc).TotalSeconds;

    /// <summary>Position dans le repère de la planète, en mètres, d'un point du repère du système vu à l'instant <paramref name="utc"/>.</summary>
    public (double X, double Y, double Z) ToPlanet(double x, double y, double z, DateTime utc) =>
        Rotate(x - CenterX, y - CenterY, z - CenterZ, -Theta(utc));

    /// <summary>Position dans le repère du système, en mètres, d'un point de la planète à l'instant <paramref name="utc"/>.</summary>
    public (double X, double Y, double Z) ToRoot(double x, double y, double z, DateTime utc)
    {
        var r = Rotate(x, y, z, Theta(utc));
        return (r.X + CenterX, r.Y + CenterY, r.Z + CenterZ);
    }

    /// <summary>Distance au centre de la planète d'un point du repère du système, en mètres.</summary>
    public double DistanceToCenter(double x, double y, double z)
    {
        double dx = x - CenterX, dy = y - CenterY, dz = z - CenterZ;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>Rotation d'angle <paramref name="deg"/> autour de l'axe (formule de Rodrigues).</summary>
    private (double X, double Y, double Z) Rotate(double x, double y, double z, double deg)
    {
        var a = deg * Math.PI / 180;
        double c = Math.Cos(a), s = Math.Sin(a);
        double kx = AxisX, ky = AxisY, kz = AxisZ;
        var dot = kx * x + ky * y + kz * z;
        double cx = ky * z - kz * y, cy = kz * x - kx * z, cz = kx * y - ky * x;
        return (x * c + cx * s + kx * dot * (1 - c),
                y * c + cy * s + ky * dot * (1 - c),
                z * c + cz * s + kz * dot * (1 - c));
    }

    private static DateTime ToUtc(DateTime t) => t.Kind == DateTimeKind.Local ? t.ToUniversalTime() : DateTime.SpecifyKind(t, DateTimeKind.Utc);

    /// <summary>
    /// Lit le centre (dans <c>&lt;système&gt;system.socpak</c>, enfant <c>entityName</c> = planète de <c>&lt;système&gt;system.xml</c>, positions
    /// des parents composées), l'axe et la période (entité qui porte <c>planetRotationSpeed</c> dans <c>&lt;planète&gt;.xml</c>).
    /// </summary>
    /// <exception cref="InvalidDataException">Une des valeurs est absente.</exception>
    public static PlanetFrame Read(PlanetFileSource source, PlanetId planet, double thetaRefDeg, DateTime refUtc)
    {
        var systemSocpak = $"data/objectcontainers/pu/system/{planet.System}/{planet.System}system.socpak";
        var systemXml = $"{planet.System}system.xml";
        var sys = source.ReadSocpak(systemSocpak, n => n == systemXml);
        var sysRoot = (sys.TryGetValue(systemXml, out var sb) ? PlanetPoiReader.ParseXml(sb)?.Root : null)
                      ?? throw new InvalidDataException($"{systemXml} illisible dans {systemSocpak}");
        var center = FindChild(sysRoot, planet.Planet, new PlanetPoiReader.D3(0, 0, 0), PlanetPoiReader.Q.Identity)
                     ?? throw new InvalidDataException($"Enfant « {planet.Planet} » absent de {systemXml}");

        var planetXml = planet.Planet + ".xml";
        var pl = source.ReadSocpak(planet.SocpakPath, n => n == planetXml);
        var entity = (pl.TryGetValue(planetXml, out var pb) ? PlanetPoiReader.ParseXml(pb)?.Root : null)?
                     .Descendants().FirstOrDefault(e => e.Attribute("planetRotationSpeed") is not null)
                     ?? throw new InvalidDataException($"planetRotationSpeed absent de {planetXml}");
        var period = double.Parse(entity.Attribute("planetRotationSpeed")!.Value, System.Globalization.CultureInfo.InvariantCulture);
        var axis = PlanetPoiReader.ParseVec(entity.Attribute("planetAxis")?.Value ?? "0,0,1");
        var len = axis.Length;
        if (len == 0 || period <= 0)
        {
            throw new InvalidDataException($"Axe ou période de rotation invalide dans {planetXml}");
        }
        return new PlanetFrame(center.X, center.Y, center.Z, axis.X / len, axis.Y / len, axis.Z / len, period, thetaRefDeg, refUtc);
    }

    /// <summary>Repère de Nyx I, avec l'angle de départ mesuré en jeu.</summary>
    public static PlanetFrame ReadNyx1(PlanetFileSource source) => Read(source, PlanetId.Nyx1, Nyx1ThetaRefDeg, Nyx1RefUtc);

    private static PlanetPoiReader.D3? FindChild(XElement e, string entityName, PlanetPoiReader.D3 p, PlanetPoiReader.Q q)
    {
        foreach (var c in e.Elements())
        {
            if (c.Name.LocalName == "Child")
            {
                var pp = p + q.Rotate(PlanetPoiReader.ParseVec(c.Attribute("pos")?.Value));
                if (string.Equals(c.Attribute("entityName")?.Value, entityName, StringComparison.OrdinalIgnoreCase))
                {
                    return pp;
                }
                var found = FindChild(c, entityName, pp, q * PlanetPoiReader.ParseQuat(c.Attribute("rot")?.Value));
                if (found is not null)
                {
                    return found;
                }
            }
            else
            {
                var found = FindChild(c, entityName, p, q);
                if (found is not null)
                {
                    return found;
                }
            }
        }
        return null;
    }
}
