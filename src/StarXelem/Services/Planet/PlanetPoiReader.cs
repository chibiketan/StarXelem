using System.Globalization;
using System.Text;
using System.Xml.Linq;
using StarBreaker.CryXmlB;

namespace StarXelem.Services.Planet;

/// <summary>Réglage de la carte du jeu (<c>StarMapObject</c>) vers lequel pointe la fiche de navigation d'un lieu.</summary>
/// <param name="Name">Nom court de l'enregistrement (ex. <c>Hub</c>, <c>General</c>).</param>
/// <param name="HideInStarmap">Le lieu est masqué sur la carte du mobiGlas.</param>
public sealed record PlanetStarMapPreset(string Name, bool HideInStarmap);

/// <summary>Un lieu de la planète, posé à sa surface.</summary>
/// <param name="EntityName">Nom de l'entité, avec le nom affiché entre parenthèses (ex. <c>location_…_hub_core (Shubin Hub EBN-082)</c>).</param>
/// <param name="LocationType">Type de lieu (<c>locationType</c> : 1 secteur, 2 groupe, 3 lieu).</param>
/// <param name="Guid">GUID de l'entité : il relie le lieu à sa fiche de navigation.</param>
/// <param name="StarMapRecordGuid">GUID de l'enregistrement de carte de sa fiche de navigation, ou null si le lieu n'a pas de fiche.</param>
/// <param name="Preset">Réglage de la carte, une fois résolu (<see cref="PlanetPoiReader.ResolvePresets"/>).</param>
/// <param name="X">Position dans le repère de la planète, en mètres.</param>
public sealed record PlanetPoi(string EntityName, string LocationType, string Guid, string? StarMapRecordGuid, PlanetStarMapPreset? Preset, double X, double Y, double Z)
{
    /// <summary>Nom affiché (le texte entre parenthèses), ou le nom de l'entité.</summary>
    public string DisplayName
    {
        get
        {
            var a = EntityName.IndexOf('(');
            var b = EntityName.LastIndexOf(')');
            return a >= 0 && b > a ? EntityName[(a + 1)..b] : EntityName;
        }
    }

    /// <summary>Lieu visible sur la carte du mobiGlas (un hub).</summary>
    public bool IsVisibleOnStarmap => Preset is { HideInStarmap: false };
}

/// <summary>
/// Lit les lieux d'une planète dans son <c>.socpak</c> : enfants de <c>&lt;planète&gt;.xml</c> qui ont un <c>locationType</c>, à moins de
/// 20 km de la surface, et leur fiche <c>metadata/&lt;guid&gt;/entitycomponentnavpointmetadata.xml</c>.
/// </summary>
/// <remarks>Portage de <c>orient.py</c> et <c>navpts.py</c>. Les positions sont composées en double précision.</remarks>
public static class PlanetPoiReader
{
    private const string NavPointFile = "entitycomponentnavpointmetadata.xml";

    /// <summary>
    /// Associe à chaque lieu le réglage de carte de sa fiche. Les fiches d'une planète ne pointent que vers quelques enregistrements
    /// (<c>StarMapPreset</c> <c>Hub</c> et <c>General</c> sur Nyx I) : <paramref name="resolve"/> n'est appelé qu'une fois par GUID.
    /// </summary>
    public static List<PlanetPoi> ResolvePresets(IEnumerable<PlanetPoi> pois, Func<string, PlanetStarMapPreset?> resolve)
    {
        var cache = new Dictionary<string, PlanetStarMapPreset?>(StringComparer.OrdinalIgnoreCase);
        return pois.Select(p =>
        {
            if (p.StarMapRecordGuid is null)
            {
                return p;
            }
            if (!cache.TryGetValue(p.StarMapRecordGuid, out var preset))
            {
                preset = resolve(p.StarMapRecordGuid);
                cache[p.StarMapRecordGuid] = preset;
            }
            return p with { Preset = preset };
        }).ToList();
    }

    /// <summary>Lit les lieux, sans leur réglage de carte (voir <see cref="ResolvePresets"/>).</summary>
    /// <param name="radius">Rayon du terrain, en mètres.</param>
    /// <param name="maxAltitude">Écart maximal à la sphère du terrain, en mètres.</param>
    public static List<PlanetPoi> Read(PlanetFileSource source, PlanetId planet, double radius,
        double maxAltitude = 20_000)
    {
        var main = planet.Planet + ".xml";
        var files = source.ReadSocpak(planet.SocpakPath, n => n == main || (n.Contains("metadata/", StringComparison.Ordinal) && n.EndsWith("/" + NavPointFile, StringComparison.Ordinal)));
        if (!files.TryGetValue(main, out var xmlBytes))
        {
            throw new FileNotFoundException($"{main} absent de {planet.SocpakPath}");
        }

        // fiches de navigation : GUID de l'entité → GUID de l'enregistrement de carte
        var navPoints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, bytes) in files)
        {
            if (path == main)
            {
                continue;
            }
            var doc = ParseXml(bytes);
            var entity = doc?.Descendants().FirstOrDefault(e => e.Name.LocalName == "Entity")?.Attribute("CryGUID")?.Value;
            var record = doc?.Descendants().FirstOrDefault(e => e.Name.LocalName == "NavPoint")?.Attribute("StarMapRecordGUID")?.Value;
            if (entity is not null && record is not null)
            {
                navPoints[entity] = record;
            }
        }

        var root = ParseXml(xmlBytes)?.Root ?? throw new InvalidDataException($"{main} illisible");
        var result = new List<PlanetPoi>();
        Walk(root, new D3(0, 0, 0), Q.Identity, 0);
        return result;

        void Walk(XElement e, D3 p, Q q, int depth)
        {
            foreach (var c in e.Elements())
            {
                var tag = c.Name.LocalName;
                if (tag == "ChildObjectContainers")
                {
                    Walk(c, p, q, depth);
                }
                else if (tag == "Child")
                {
                    var pp = p + q.Rotate(ParseVec(c.Attribute("pos")?.Value));
                    var lt = c.Attribute("locationType")?.Value;
                    if (!string.IsNullOrEmpty(lt) && Math.Abs(pp.Length - radius) < maxAltitude)
                    {
                        var guid = c.Attribute("guid")?.Value ?? "";
                        result.Add(new PlanetPoi(c.Attribute("entityName")?.Value ?? "", lt, guid, navPoints.GetValueOrDefault(guid), null, pp.X, pp.Y, pp.Z));
                    }
                    Walk(c, pp, q * ParseQuat(c.Attribute("rot")?.Value), depth + 1);
                }
                else if (depth == 0)
                {
                    Walk(c, p, q, depth);
                }
            }
        }
    }

    internal static XDocument? ParseXml(byte[] bytes)
    {
        var i = bytes.AsSpan().IndexOf("CryXmlB"u8);
        if (i < 0)
        {
            try
            {
                return XDocument.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
            }
            catch (System.Xml.XmlException)
            {
                return null;
            }
        }
        using var ms = new MemoryStream(bytes, i, bytes.Length - i);
        return CryXml.TryOpen(ms, out var xml) ? xml.ToXml() : null;
    }

    internal static D3 ParseVec(string? s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return new D3(0, 0, 0);
        }
        var p = s.Split(',');
        return new D3(Dbl(p[0]), Dbl(p[1]), Dbl(p[2]));
    }

    // Format CryEngine « w,x,y,z »
    internal static Q ParseQuat(string? s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return Q.Identity;
        }
        var p = s.Split(',');
        return new Q(Dbl(p[0]), Dbl(p[1]), Dbl(p[2]), Dbl(p[3]));
    }

    private static double Dbl(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    internal readonly record struct D3(double X, double Y, double Z)
    {
        public static D3 operator +(D3 a, D3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
    }

    /// <summary>Quaternion en double (w, x, y, z), sans normalisation, comme <c>orient.py</c>.</summary>
    internal readonly record struct Q(double W, double X, double Y, double Z)
    {
        public static readonly Q Identity = new(1, 0, 0, 0);

        public static Q operator *(Q a, Q b) => new(
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z,
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W);

        /// <summary>v + 2·u × (u × v + w·v), avec u = (x, y, z).</summary>
        public D3 Rotate(D3 v)
        {
            var cx = Y * v.Z - Z * v.Y + W * v.X;
            var cy = Z * v.X - X * v.Z + W * v.Y;
            var cz = X * v.Y - Y * v.X + W * v.Z;
            return new D3(v.X + 2 * (Y * cz - Z * cy), v.Y + 2 * (Z * cx - X * cz), v.Z + 2 * (X * cy - Y * cx));
        }
    }
}
