using Microsoft.Extensions.Logging.Abstractions;
using StarXelem.Services.Mining;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;

namespace StarXelem.Tests.Planet;

/// <summary>
/// Remplit une base de la carte (planets.db) avec les 19 minerais, comme le bouton « Calculer les rochers de Nyx I », pour les captures d'écran
/// (<c>--map-db</c>). Lancé seulement si la variable <c>STARXELEM_MAP_SAMPLE_DB</c> donne le chemin de la base à écrire : environ 20 minutes.
/// </summary>
public class PlanetMapSampleDatabase(Nyx1Fixture fx) : IClassFixture<Nyx1Fixture>
{
    [Fact]
    public async Task Remplit_une_base_de_demonstration()
    {
        var path = Environment.GetEnvironmentVariable("STARXELEM_MAP_SAMPLE_DB");
        Assert.SkipWhen(string.IsNullOrEmpty(path), "Variable STARXELEM_MAP_SAMPLE_DB absente : base de démonstration non demandée.");
        Assert.SkipUnless(fx.Available, fx.SkipReason);
        var version = PlanetGameVersions.From(fx.P4k.SelectedP4KFile);
        Assert.SkipWhen(version is null, "Version du p4k inconnue (manifeste absent).");

        var token = TestContext.Current.CancellationToken;
        var source = new PlanetFileSource(fx.P4k.RawP4kFile);
        var (a, b) = PlanetTerrainLoader.FitLandFromPlaces(fx.Data, fx.Pois.Select(p => (p.X, p.Y, p.Z)), fx.Ale.TerrainRadius);
        var extractor = new MineralSignatureExtractor(fx.P4k, NullLogger<MineralSignatureExtractor>.Instance);
        var rocks = await extractor.ExtractRocksAsync(token);
        var data = new PlanetMapData(version!, source, fx.Terrain, fx.Catalog, fx.Pois, fx.Frame, a, b, new(() => Task.FromResult(rocks)));

        var draws = PlanetDistributionThresholds.Compute(fx.Data, fx.Catalog);
        var minerals = PlanetMineral.FromDraws(draws, fx.Catalog);
        var placement = new PlanetRockPlacement(fx.Terrain, fx.Catalog) { MaxParallelism = Math.Max(1, Environment.ProcessorCount - 1) };
        var store = new PlanetMapStore(NullLogger<PlanetMapStore>.Instance, path!);
        await store.SaveContextAsync(version!, fx.Terrain.Radius, fx.Frame, data.MapPlaces(), data.MapModels(placement, minerals), await data.MineralInfosAsync(minerals), token);

        var tags = new PlanetBiomeTags(fx.Terrain, fx.Catalog);
        var winners = PlanetCellWinners.ComputeSet(fx.Terrain, draws, fx.Catalog.ResourceZones(fx.Ale), tags, placement.CellFilter(minerals.SelectMany(m => m.Draws)), token);
        foreach (var mineral in minerals)
        {
            var (record, clusters) = PlanetRockComputeService.ComputeMineral(placement, d => winners.Of(d.Index), mineral, version!, token);
            await store.SaveMineralAsync(record, clusters, token);
        }

        var summary = await store.GetSummaryAsync(token);
        Assert.Equal(minerals.Count, summary.Minerals.Count(m => m.Status == PlanetMineralStatus.Done));
    }
}
