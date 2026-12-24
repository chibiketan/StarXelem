using System.Globalization;
using System.Numerics;
using Microsoft.Extensions.Logging.Abstractions;
using StarBreaker.P4k;
using StarXelem.Services;
using StarXelem.Services.Planet;
using StarXelem.Services.Position;

namespace StarXelem.Cli.TestDb;

/// <summary>
/// <c>--probe-nyx1</c> suivi d'une option : liste des données de Nyx I lues dans le p4k, à relire quand une nouvelle version du jeu change la planète.
/// Le calcul lui-même est vérifié par les tests (<c>StarXelem.Tests/Planet</c>).
/// <list type="bullet">
/// <item><c>--list-assets</c> : modèles de rochers de chaque géologie.</item>
/// <item><c>--list-tags</c> : distributions qui dépendent d'une étiquette de biome.</item>
/// <item><c>--cull-levels</c> : niveau de détail auquel naît chaque modèle.</item>
/// <item><c>--sntp</c> : écart de l'horloge du PC et repère tournant de la planète.</item>
/// </list>
/// </summary>
internal static class Nyx1Probe
{
    /// <summary>Position de la boîte englobante (deux points de trois flottants) dans le bloc de maillage d'un <c>.cgf</c>.</summary>
    private const int BoundsAt = 24;

    /// <summary>Type du bloc de maillage dans un <c>.cgf</c>.</summary>
    private const uint MeshChunk = 0x92914444;

    public static async Task<int> RunAsync(IP4kService p4kService, string[] args)
    {
        var source = new PlanetFileSource(p4kService.RawP4kFile);
        if (args.Contains("--sntp"))
        {
            return await ShowClockAsync(source);
        }

        var ale = PlanetTerrainLoader.ReadAle(source, PlanetId.Nyx1);
        Console.WriteLine($".ale : version {ale.Version}, R = {ale.TerrainRadius}, fScaleH = {ale.ScaleH}, fFractalScale = {ale.FractalScale}, " +
                          $"rotation {ale.RotationHours} h, {ale.EcoSystemGuids.Count} écosystèmes, {ale.GeologySetGuids.Count} géologies, " +
                          $"{ale.SoilSetGuids.Count} sols, {ale.ResourceDistributions.Count} ressources, splat {ale.SplatWidth}×{ale.SplatHeight}");
        var catalog = PlanetGeoCatalog.Load(source);
        if (args.Contains("--list-assets"))
        {
            return ListAssets(ale, catalog);
        }
        if (args.Contains("--list-tags"))
        {
            return ListTags(PlanetTerrainLoader.Load(source, PlanetId.Nyx1, ale), catalog);
        }
        if (args.Contains("--cull-levels"))
        {
            return ListCullLevels(p4kService, catalog, ale);
        }
        Console.WriteLine("Option attendue : --list-assets, --list-tags, --cull-levels ou --sntp.");
        return 1;
    }

    private static async Task<int> ShowClockAsync(PlanetFileSource source)
    {
        using var ntp = new SntpNetworkTimeService(NullLogger<SntpNetworkTimeService>.Instance);
        var ok = await ntp.SyncAsync();
        Console.WriteLine(ok
            ? $"SNTP {ntp.Server} : horloge du PC en avance de {-ntp.Offset!.Value.TotalSeconds:F3} s, aller-retour {ntp.RoundTrip!.Value.TotalMilliseconds:F0} ms"
            : "SNTP : aucun serveur ne répond");
        var frame = PlanetFrame.ReadNyx1(source);
        Console.WriteLine($"Repère de Nyx I : centre {frame.CenterX:F4} / {frame.CenterY:F4} / {frame.CenterZ:F4} m, axe {frame.AxisX}/{frame.AxisY}/{frame.AxisZ}, " +
                          $"un tour en {frame.RotationPeriodHours} h, θ = {frame.Theta(DateTime.UtcNow + (ntp.Offset ?? TimeSpan.Zero)) % 360:F4}° maintenant");
        return ok ? 0 : 1;
    }

    private static int ListAssets(PlanetAle ale, PlanetGeoCatalog catalog)
    {
        for (var g = 0; g < ale.GeologySetGuids.Count; g++)
        {
            var set = catalog.Geologies[ale.GeologySetGuids[g]];
            Console.WriteLine($"géologie {g} {set.Name} : {set.ScatteredAssets.Count} modèles, probas [{string.Join(" ", set.SizeProbabilities.Select(p => p.ToString("G3")))}]" +
                              $" nb [{string.Join(" ", set.SizeNumberOfAssets)}]");
            for (var i = 0; i < set.ScatteredAssets.Count; i++)
            {
                var a = catalog.Assets.GetValueOrDefault(set.ScatteredAssets[i]);
                Console.WriteLine(a is null
                    ? $"  {i,2} ? {set.ScatteredAssets[i]}"
                    : $"  {i,2} {a.Name,-36} taille {a.Size,7:F3} affl {a.AggregateSize:F3}-{a.AggregateSizeMax:F3} sol {a.MaxSoilDepth:F2} pente {a.SlopeMinDeg}-{a.SlopeMaxDeg} " +
                      $"{(a.IsMineable ? "minable" : "décor")} couvre-sol {a.GroundCover} modèle minable '{a.MineableCfgPath}'");
            }
        }
        return 0;
    }

    private static int ListTags(PlanetTerrainData data, PlanetGeoCatalog catalog)
    {
        foreach (var d in PlanetDistributionThresholds.Compute(data, catalog).Where(d => d.IsTagSet))
        {
            Console.WriteLine($"{d.Index,2} {d.Distribution.Name,-20} {(PlanetBiomeTag)d.Distribution.BiomeMask,-30} classe {d.Distribution.EntityClass} " +
                              $"(nulle : {d.HasNullEntityClass}) seuil {d.Threshold:G6}");
        }
        return 0;
    }

    /// <summary>
    /// Niveau de naissance des modèles de rochers de Nyx I, calculé comme le jeu :
    /// cull = r × 540 / (2·tan 30° × √5) × multiplicateur du chemin (<c>FUN_1474b0af0</c>, <c>FUN_147258f20</c>, <c>FUN_1474b95d0</c>),
    /// r = demi-diagonale de la boîte englobante du <c>.cgf</c> ; niveau = ⌊log2(2R / max(1, cull × échelle max × 0,8 × f))⌋ + 1
    /// avec f = tan(0,47996554) × 4 × 0,8 (<c>FUN_1429ede50</c>).
    /// </summary>
    private static int ListCullLevels(IP4kService p4kService, PlanetGeoCatalog catalog, PlanetAle ale)
    {
        var p4k = p4kService.RawP4kFile;
        var entries = new Dictionary<string, P4kEntry>(StringComparer.Ordinal);
        foreach (var e in p4k.Entries)
        {
            var n = PlanetFileSource.Normalize(e.Name);
            if (n.EndsWith(".cgf", StringComparison.Ordinal))
            {
                entries.TryAdd(n, e);
            }
        }

        var planetSize = 2 * ale.TerrainRadius;
        var f = Math.Tan(0.47996554) * 4 * 0.8;
        var screen = 540.0 / (2 * Math.Tan(Math.PI / 6) * Math.Sqrt(5));
        Console.WriteLine($"P = {planetSize} m, f = {f:F4}, DistanceÉcran = {screen:F2} × r");

        var used = ale.GeologySetGuids.Select(g => catalog.Geologies.GetValueOrDefault(g)).OfType<PlanetGeologySet>()
            .SelectMany(g => g.ScatteredAssets.Select(a => (Geo: g.Name, Asset: a))).ToList();
        Console.WriteLine("géologie;modèle;minable;geomPath;size;échelle;r;mult;cull;E(max);niveau(max);niveau(min);taille patch");
        foreach (var (geo, guid) in used)
        {
            if (!catalog.Assets.TryGetValue(guid, out var a) || a.GroundCover)
            {
                continue;
            }
            var geom = PlanetFileSource.Normalize(a.GeomPath);
            if (!geom.StartsWith("data/", StringComparison.Ordinal))
            {
                geom = "data/" + geom;
            }
            double r = double.NaN;
            if (entries.TryGetValue(geom, out var entry))
            {
                using var s = p4k.OpenStream(entry);
                using var m = new MemoryStream(checked((int)entry.UncompressedSize));
                s.CopyTo(m);
                var bytes = m.ToArray();
                // En-tête #ivo : magie, version, nombre de blocs, position de la table (type, version, position sur 8 octets).
                // La lecture StarBreaker du maillage déborde (les données sont dans le .cgfm) : on ne lit que la boîte.
                var count = BitConverter.ToInt32(bytes, 8);
                var table = BitConverter.ToInt32(bytes, 12);
                for (var i = 0; i < count; i++)
                {
                    var type = BitConverter.ToUInt32(bytes, table + i * 16);
                    var offset = (int)BitConverter.ToInt64(bytes, table + i * 16 + 8);
                    if (type != MeshChunk)
                    {
                        continue;
                    }
                    var min = new Vector3(BitConverter.ToSingle(bytes, offset + BoundsAt), BitConverter.ToSingle(bytes, offset + BoundsAt + 4),
                        BitConverter.ToSingle(bytes, offset + BoundsAt + 8));
                    var max = new Vector3(BitConverter.ToSingle(bytes, offset + BoundsAt + 12), BitConverter.ToSingle(bytes, offset + BoundsAt + 16),
                        BitConverter.ToSingle(bytes, offset + BoundsAt + 20));
                    r = (max - min).Length() / 2;
                    break;
                }
            }
            var mult = geom.Contains("planets", StringComparison.Ordinal) && geom.Contains("geology", StringComparison.Ordinal)
                ? geom.Contains("_grp", StringComparison.Ordinal) ? 0.2 : 1.5
                : double.NaN;
            var cull = screen * r * mult;
            int Level(double scale) => (int)Math.Floor(Math.Log2(planetSize / Math.Max(1, cull * scale * 0.8 * f))) + 1;
            var lMax = Level(a.RandomScaleMax);
            Console.WriteLine(string.Join(';', geo, a.Name, a.MineableCfgPath.Length > 0 ? "oui" : "non", a.GeomPath,
                a.Size.ToString("F3", CultureInfo.InvariantCulture), $"{a.RandomScaleMin}–{a.RandomScaleMax}",
                r.ToString("F3", CultureInfo.InvariantCulture), mult.ToString(CultureInfo.InvariantCulture),
                cull.ToString("F1", CultureInfo.InvariantCulture), (cull * a.RandomScaleMax * 0.8).ToString("F1", CultureInfo.InvariantCulture),
                lMax, Level(a.RandomScaleMin), (planetSize / Math.Pow(2, lMax)).ToString("F1", CultureInfo.InvariantCulture)));
        }
        return 0;
    }
}
