using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using StarXelem.Models;
using StarXelem.Services;
using StarXelem.Services.Mining;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;

namespace StarXelem.Tests.Planet;

/// <summary>
/// Ouvre le p4k une fois et lit tout Nyx I. Le p4k vient de la variable d'environnement <c>STARXELEM_P4K</c>, sinon de
/// l'installation trouvée par l'application. Sans p4k, <see cref="Available"/> est faux et les tests sont ignorés.
/// </summary>
public sealed class Nyx1Fixture : IAsyncLifetime
{
    public bool Available { get; private set; }

    public string SkipReason { get; private set; } = "Aucun Data.p4k trouvé (variable STARXELEM_P4K ou installation de Star Citizen).";

    /// <summary>Planète lue par le même code que l'application.</summary>
    public PlanetMapData Map { get; private set; } = null!;

    public PlanetTerrain Terrain => Map.Terrain;

    public PlanetTerrainData Data => Map.Terrain.Data;

    public PlanetAle Ale => Map.Terrain.Data.Ale;

    public PlanetGeoCatalog Catalog => Map.Catalog;

    public IReadOnlyList<PlanetPoi> Pois => Map.Places;

    /// <summary>Repère tournant de Nyx I lu dans le p4k (centre, axe, période), avec l'angle de départ mesuré en jeu.</summary>
    public PlanetFrame Frame => Map.Frame;

    /// <summary>Service du p4k ouvert (lecture des entités du DataCore).</summary>
    public P4kService P4k { get; private set; } = null!;

    /// <summary>Distributions de la planète et leurs seuils.</summary>
    public IReadOnlyList<PlanetDistributionDraw> Draws { get; private set; } = [];

    /// <summary>Étiquettes de biome.</summary>
    public PlanetBiomeTags Tags { get; private set; } = null!;

    /// <summary>Cellules gagnantes sans les distributions à étiquette, comme les scripts Python. Calculées une fois pour tous les tests.</summary>
    public PlanetCellWinnersResult WinnersWithoutTags => _winnersWithoutTags.Value;

    /// <summary>Cellules gagnantes avec les étiquettes de biome, comme le service de calcul (sans elles, la glacosite n'a aucune cellule).</summary>
    public PlanetCellWinnersResult Winners => _winners.Value;

    private readonly Lazy<PlanetCellWinnersResult> _winnersWithoutTags;
    private readonly Lazy<PlanetCellWinnersResult> _winners;

    public Nyx1Fixture()
    {
        _winnersWithoutTags = new(() => ComputeWinners(null));
        _winners = new(() => ComputeWinners(Tags));
    }

    private PlanetCellWinnersResult ComputeWinners(PlanetBiomeTags? tags) => PlanetCellWinners.Compute(Terrain, Draws, Catalog.ResourceZones(Ale), tags);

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

        var extractor = new MineralSignatureExtractor(service, NullLogger<MineralSignatureExtractor>.Instance);
        var version = PlanetGameVersions.From(service.SelectedP4KFile) ?? new PlanetGameVersion("test", "test");
        Map = await new PlanetMapDataLoader(service, extractor, NullLogger.Instance).LoadAsync(version, CancellationToken.None);
        Draws = PlanetDistributionThresholds.Compute(Data, Catalog);
        Tags = new PlanetBiomeTags(Terrain, Catalog);
        Available = true;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>
    /// Chemin d'un fichier de référence. Ces fichiers sont tirés des données du jeu : ils ne sont pas publiés (<c>.gitignore</c>) et le test est ignoré
    /// quand ils manquent. <c>ref_terrain.py</c>, <c>ref_terrain_jeu.py</c> et <c>ref_rochers.py</c> en produisent une partie.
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
