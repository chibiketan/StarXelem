using System.Globalization;
using System.Numerics;
using System.Text;
using System.Xml.Linq;
using StarBreaker.CryXmlB;
using StarBreaker.P4k;

namespace StarXelem.Services.Mining;

/// <summary>
/// Fournisseur de ressources récoltables (entité portant un <c>HarvestableProviderParams</c>) placé dans un système.
/// </summary>
/// <param name="System">Système (stanton, pyro, nyx…).</param>
/// <param name="StarMapRecordId">GUID du <c>StarMapObject</c> le plus proche dans la hiérarchie des conteneurs (le lieu nommé), ou null.</param>
/// <param name="StarMapChain">GUID des <c>StarMapObject</c> portés par la chaîne des conteneurs, de l'étoile au plus proche, séparés par « / ».
/// La carte stellaire ne remonte pas toujours jusqu'à la planète (une base de minage a l'étoile pour parent) : cette chaîne, si.</param>
/// <param name="ContainerPath">Chaîne des noms d'entité des conteneurs, de la racine du système au conteneur du fournisseur.</param>
/// <param name="EntityName">Nom de l'entité du fournisseur.</param>
/// <param name="PresetId">GUID du <c>HarvestableProviderPreset</c> (hpp_*).</param>
/// <param name="X">Position absolue dans le système, en mètres.</param>
public sealed record HarvestableProviderLocation(
    string System,
    string? StarMapRecordId,
    string StarMapChain,
    string ContainerPath,
    string EntityName,
    string PresetId,
    double X,
    double Y,
    double Z);

/// <summary>
/// Parcourt la hiérarchie des conteneurs d'objets d'un système (<c>Data/ObjectContainers/PU/system/&lt;s&gt;/&lt;s&gt;system.socpak</c>)
/// et relève chaque fournisseur de ressources récoltables avec sa position absolue.
/// </summary>
/// <remarks>
/// Le DataCore ne dit pas quel lieu utilise quel preset : ce lien n'existe que dans les conteneurs d'objets.
/// Un <c>.socpak</c> est un p4k imbriqué. Son <c>&lt;nom&gt;.xml</c> liste les conteneurs enfants (<c>ChildObjectContainers/Child</c>,
/// position et rotation relatives au parent, <c>starMapRecord</c>). Les entités sont dans les <c>.soc</c> et <c>.entxml</c>, en CryXmlB.
/// Environ 15 s pour Stanton, Pyro et Nyx : ce parcours n'est fait qu'à la reconstruction de la base.
/// </remarks>
public static class HarvestableProviderScanner
{
    /// <summary>Systèmes parcourus par défaut.</summary>
    public static readonly string[] DefaultSystems = ["stanton", "pyro", "nyx"];

    private sealed record Transform(Vector3D Pos, Quaternion Rot);

    private readonly record struct Vector3D(double X, double Y, double Z)
    {
        public static Vector3D operator +(Vector3D a, Vector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        public Vector3D Rotate(Quaternion q)
        {
            // v' = q v q⁻¹, en double pour garder la précision aux distances d'un système (10¹⁰ m)
            double qx = q.X, qy = q.Y, qz = q.Z, qw = q.W;
            double tx = 2 * (qy * Z - qz * Y), ty = 2 * (qz * X - qx * Z), tz = 2 * (qx * Y - qy * X);
            return new Vector3D(X + qw * tx + (qy * tz - qz * ty), Y + qw * ty + (qz * tx - qx * tz), Z + qw * tz + (qx * ty - qy * tx));
        }
    }

    private sealed record Provider(string EntityName, string Preset, Vector3D LocalPos);

    private sealed record Container(List<XElement> Children, List<Provider> Providers);

    /// <summary>Statistiques du dernier parcours.</summary>
    public sealed record ScanStats(int SocpakIndexed, int SocpakOpened, long OpenedBytes);

    /// <summary>
    /// Relève les fournisseurs des systèmes demandés.
    /// </summary>
    /// <param name="p4k">Archive brute (ses entrées gardent le chemin des socpak).</param>
    /// <param name="systems">Systèmes à parcourir ; <see cref="DefaultSystems"/> si null.</param>
    /// <param name="maxDepth">Profondeur maximale de la hiérarchie (pour les sondes).</param>
    public static (List<HarvestableProviderLocation> Providers, ScanStats Stats) Scan(
        P4kFile p4k,
        IEnumerable<string>? systems = null,
        int maxDepth = int.MaxValue,
        CancellationToken cancellationToken = default)
    {
        var entries = p4k.Entries.Where(e => e.Name.EndsWith(".socpak", StringComparison.OrdinalIgnoreCase))
            .GroupBy(e => Normalize(e.Name)).ToDictionary(g => g.Key, g => g.First());

        var cache = new Dictionary<string, Container?>();
        var opened = 0;
        long openedBytes = 0;
        var result = new List<HarvestableProviderLocation>();

        Container? Load(string socpakPath)
        {
            var key = Normalize(socpakPath);
            if (cache.TryGetValue(key, out var c))
            {
                return c;
            }
            if (!entries.TryGetValue(key, out var entry))
            {
                cache[key] = null;
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            opened++;
            openedBytes += (long)entry.UncompressedSize;
            var inner = P4kFile.FromP4kEntry(p4k, entry, new Progress<double>());
            var baseName = Path.GetFileNameWithoutExtension(key);
            var children = new List<XElement>();
            var providers = new List<Provider>();
            foreach (var e in inner.Entries)
            {
                var n = e.Name.Replace('\\', '/');
                var isMain = n.Equals(baseName + ".xml", StringComparison.OrdinalIgnoreCase);
                var isEntityFile = n.EndsWith(".soc", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".entxml", StringComparison.OrdinalIgnoreCase);
                if (!isMain && !isEntityFile)
                {
                    continue;
                }

                byte[] bytes;
                using (var s = inner.OpenStream(e))
                using (var m = new MemoryStream())
                {
                    s.CopyTo(m);
                    bytes = m.ToArray();
                }

                if (isMain)
                {
                    var doc = ParseXml(bytes).FirstOrDefault();
                    if (doc?.Root?.Element("ChildObjectContainers") is { } coc)
                    {
                        children.AddRange(coc.Elements("Child"));
                    }
                    continue;
                }

                // Filtre rapide avant d'analyser le CryXmlB
                if (bytes.AsSpan().IndexOf("HarvestableProviderParams"u8) < 0)
                {
                    continue;
                }
                foreach (var doc in ParseXml(bytes))
                {
                    foreach (var entity in doc.Descendants("Entity"))
                    {
                        var hp = entity.Descendants().FirstOrDefault(x => x.Attribute("__type")?.Value == "HarvestableProviderParams"
                                                                          || x.Name.LocalName == "HarvestableProviderParams");
                        if (hp is null)
                        {
                            continue;
                        }
                        var preset = hp.Attribute("preset")?.Value
                                     ?? hp.Descendants().Select(d => d.Attribute("preset")?.Value).FirstOrDefault(v => v != null)
                                     ?? "";
                        providers.Add(new Provider(entity.Attribute("Name")?.Value ?? "", preset, ParsePos(entity.Attribute("Pos")?.Value)));
                    }
                }
            }

            c = new Container(children, providers);
            cache[key] = c;
            return c;
        }

        void Visit(string system, string socpak, Transform t, string chain, string starMapChain, int depth)
        {
            var c = Load(socpak);
            if (c is null)
            {
                return;
            }

            foreach (var p in c.Providers)
            {
                var abs = t.Pos + p.LocalPos.Rotate(t.Rot);
                var starMap = starMapChain.Length == 0 ? null : starMapChain[(starMapChain.LastIndexOf('/') + 1)..];
                result.Add(new HarvestableProviderLocation(system, starMap, starMapChain, chain, p.EntityName, p.Preset, abs.X, abs.Y, abs.Z));
            }

            if (depth < maxDepth)
            {
                VisitChildren(system, c.Children, t, chain, starMapChain, depth);
            }
        }

        void VisitChildren(string system, IEnumerable<XElement> children, Transform t, string chain, string starMapChain, int depth)
        {
            foreach (var child in children)
            {
                var local = ParsePos(child.Attribute("pos")?.Value);
                var rot = ParseRot(child.Attribute("rot")?.Value);
                var ct = new Transform(t.Pos + local.Rotate(t.Rot), Quaternion.Normalize(t.Rot * rot));
                var childStarMap = child.Attribute("starMapRecord")?.Value is { Length: > 0 } sm && !starMapChain.EndsWith(sm, StringComparison.OrdinalIgnoreCase)
                    ? starMapChain.Length == 0 ? sm : starMapChain + "/" + sm
                    : starMapChain;
                var childChain = chain + "/" + (child.Attribute("entityName")?.Value ?? "?");
                var name = child.Attribute("name")?.Value;
                if (child.Attribute("external")?.Value == "1" && !string.IsNullOrEmpty(name))
                {
                    Visit(system, name, ct, childChain, childStarMap, depth + 1);
                }
                // Enfants imbriqués directement dans l'élément Child (positions relatives à ce Child)
                if (child.Element("ChildObjectContainers") is { } nested)
                {
                    VisitChildren(system, nested.Elements("Child"), ct, childChain, childStarMap, depth + 1);
                }
            }
        }

        foreach (var system in systems ?? DefaultSystems)
        {
            var root = $"data/objectcontainers/pu/system/{system}/{system}system.socpak";
            Visit(system, root, new Transform(default, Quaternion.Identity), system, string.Empty, 0);
        }

        return (result, new ScanStats(entries.Count, opened, openedBytes));
    }

    private static string Normalize(string path) => path.Replace('\\', '/').ToLowerInvariant();

    private static List<XDocument> ParseXml(byte[] bytes)
    {
        var result = new List<XDocument>();
        var magic = "CryXmlB"u8;
        var i = bytes.AsSpan().IndexOf(magic);
        if (i < 0)
        {
            try
            {
                result.Add(XDocument.Parse(Encoding.UTF8.GetString(bytes)));
            }
            catch (System.Xml.XmlException)
            {
            }
            return result;
        }

        // Un .soc peut contenir plusieurs blocs CryXmlB
        while (i >= 0)
        {
            using var ms = new MemoryStream(bytes, i, bytes.Length - i);
            if (CryXml.TryOpen(ms, out var xml))
            {
                result.Add(xml.ToXml());
            }
            var next = bytes.AsSpan(i + 1).IndexOf(magic);
            i = next < 0 ? -1 : i + 1 + next;
        }
        return result;
    }

    private static Vector3D ParsePos(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return default;
        }
        var p = value.Split(',');
        return new Vector3D(double.Parse(p[0], CultureInfo.InvariantCulture), double.Parse(p[1], CultureInfo.InvariantCulture),
            double.Parse(p[2], CultureInfo.InvariantCulture));
    }

    // Format CryEngine « w,x,y,z »
    private static Quaternion ParseRot(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return Quaternion.Identity;
        }
        var p = value.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        return new Quaternion(p[1], p[2], p[3], p[0]);
    }
}
