using Microsoft.Extensions.Logging.Abstractions;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;

namespace StarXelem.Tests.Planet;

/// <summary>
/// Remplit une base de la carte (planets.db) avec les 19 minerais, comme le bouton « Calculer les rochers de Nyx I », pour les captures d'écran
/// (<c>--map-db</c>). Lancé seulement si la variable <c>STARXELEM_MAP_SAMPLE_DB</c> donne le chemin de la base à écrire : environ une minute.
/// </summary>
[Collection(Nyx1Collection.Name)]
public class PlanetMapSampleDatabase(Nyx1Fixture fx)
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
        var draws = fx.Draws;
        var minerals = PlanetMineral.FromDraws(draws, fx.Catalog);
        var placement = new PlanetRockPlacement(fx.Terrain, fx.Catalog) { MaxParallelism = Math.Max(1, Environment.ProcessorCount - 1) };
        var store = new PlanetMapStore(NullLogger<PlanetMapStore>.Instance, path!);
        await store.SaveContextAsync(await fx.Map.ContextAsync(placement, minerals, PlanetMapSummary.Empty), token);

        var tags = fx.Tags;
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
