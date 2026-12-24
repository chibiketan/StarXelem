using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using StarBreaker.Common;
using StarBreaker.DataCoreGenerated;
using StarXelem.Models;
using StarXelem.Services;
using StarXelem.Services.Planet;

namespace StarXelem.Tests.Planet;

/// <summary>
/// Ouvre le p4k une fois et lit tout Nyx I. Le p4k vient de la variable d'environnement <c>STARXELEM_P4K</c>, sinon de
/// l'installation trouvée par l'application. Sans p4k, <see cref="Available"/> est faux et les tests sont ignorés.
/// </summary>
public sealed class Nyx1Fixture : IAsyncLifetime
{
    public bool Available { get; private set; }

    public string SkipReason { get; private set; } = "Aucun Data.p4k trouvé (variable STARXELEM_P4K ou installation de Star Citizen).";

    public PlanetAle Ale { get; private set; } = null!;

    public PlanetTerrainData Data { get; private set; } = null!;

    public PlanetTerrain Terrain { get; private set; } = null!;

    public PlanetGeoCatalog Catalog { get; private set; } = null!;

    public List<PlanetPoi> Pois { get; private set; } = [];

    /// <summary>Repère tournant de Nyx I lu dans le p4k (centre, axe, période), avec l'angle de départ mesuré en jeu.</summary>
    public PlanetFrame Frame { get; private set; } = null!;

    /// <summary>Service du p4k ouvert (lecture des entités du DataCore).</summary>
    public P4kService P4k { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var service = new P4kService(NullLogger<P4kService>.Instance);
        P4k = service;
        var path = Environment.GetEnvironmentVariable("STARXELEM_P4K");
        P4kFileModel? model = null;
        if (string.IsNullOrEmpty(path))
        {
            model = (await service.LoadDefaultP4kLocations()).FirstOrDefault(l => File.Exists(l.Path));
            path = model?.Path;
        }
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            return;
        }

        service.SelectedP4KFile = model ?? new P4kFileModel { ChannelName = "Custom", Path = path };
        await service.OpenP4k(path, new Progress<double>(), new Progress<double>());

        var source = new PlanetFileSource(service.RawP4kFile);
        var planet = PlanetId.Nyx1;
        Ale = PlanetTerrainLoader.ReadAle(source, planet);
        Data = PlanetTerrainLoader.Load(source, planet, Ale);
        Catalog = PlanetGeoCatalog.Load(source);
        Frame = PlanetFrame.ReadNyx1(source);

        var raw = PlanetPoiReader.Read(source, planet, Ale.TerrainRadius);
        var presets = new Dictionary<string, PlanetStarMapPreset?>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in raw.Select(p => p.StarMapRecordGuid).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var r = await service.GetRecordWithSpecificDepth(new CigGuid(g), 1);
            presets[g] = r?.Data is StarMapPreset sp
                ? new PlanetStarMapPreset(r.RecordName[(r.RecordName.IndexOf('.') + 1)..], sp.visibilitySettings?.hideInStarmap ?? true)
                : null;
        }
        Pois = PlanetPoiReader.ResolvePresets(raw, g => presets.GetValueOrDefault(g));

        var (a, b) = PlanetTerrainLoader.FitLandFromPlaces(Data, Pois.Select(p => (p.X, p.Y, p.Z)), Ale.TerrainRadius);
        Data.Land = PlanetTerrainLoader.ComputeLand(Data, a, b);
        Terrain = new PlanetTerrain(Data);
        Available = true;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>
    /// Chemin d'un fichier de référence. Ces fichiers sont tirés des données du jeu : ils ne sont pas publiés (<c>.gitignore</c>) et le test est ignoré
    /// quand ils manquent. <c>ref_terrain.py</c> et <c>ref_rochers.py</c> en produisent une partie.
    /// </summary>
    public static string ReferencePath(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Planet", "Reference", name);
        Assert.SkipUnless(File.Exists(path), $"Fichier de référence absent : {name} (données du jeu, non publiées).");
        return path;
    }

    /// <summary>Lit un CSV de référence (séparateur <c>;</c>, en-tête en première ligne).</summary>
    public static List<Dictionary<string, string>> ReadCsv(string name)
    {
        var lines = File.ReadAllLines(ReferencePath(name));
        var head = lines[0].Split(';');
        return lines.Skip(1).Where(l => l.Length > 0)
            .Select(l => l.Split(';'))
            .Select(f => head.Select((h, i) => (h, v: i < f.Length ? f[i] : "")).ToDictionary(x => x.h, x => x.v))
            .ToList();
    }

    public static double Num(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
}
