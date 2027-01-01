using System.Diagnostics;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.ViewModels;
using SkiaSharp;

namespace StarXelem.Tests.Planet;

/// <summary>Calque « Terrain » : légende, panneau et valeurs des tuiles. Sans p4k.</summary>
public class PlanetTerrainOverlayTests
{
    private static PlanetTerrainLegend Legend() =>
        PlanetTerrainLegend.Create(["flatland_tundra_01/flatland_tundra_01_data", "mountain_scree_05", "nouveau_biome_01", "flatland_marsh_02"], ["limestone_01", "granite_02"], new HashSet<byte> { 4, 1 });

    [Fact]
    public void Legende_rangee_par_famille_et_biome_inconnu_garde_son_nom()
    {
        var legend = Legend();
        Assert.Equal(["Toundra", "Marais", "Montagnes d'éboulis", "nouveau_biome_01"], legend.Ecosystems.Select(z => z.Name));
        Assert.Equal([0, 3, 1, 2], legend.Ecosystems.Select(z => z.Index));
        Assert.Equal(["Aride", "Saturé"], legend.Soils.Select(z => z.Name));
    }

    [Theory]
    [InlineData(0, 0, 0, false)]
    [InlineData(15, 3, 4, false)]
    [InlineData(255, 7, 15, true)]
    public void Zones_rangees_dans_un_pixel(byte eco, byte geo, byte soil, bool water)
    {
        var zone = new PlanetTerrainOverlay.ZoneValue(PlanetTerrainOverlay.ZoneValue.Of(eco, geo, soil, water));
        Assert.Equal((eco, geo, soil, water), ((byte)zone.Ecosystem, (byte)zone.Geology, (byte)zone.Soil, zone.IsWater));
    }

    [Fact]
    public void Un_pixel_du_niveau_6_est_une_tuile_du_jeu()
    {
        var half = PlanetGrid.TilesPerSide / 2;
        Assert.Equal((-half, -half), PlanetTerrainOverlay.TagTile(new PlanetTileKey(0, 6, 0, 0), 0, 0));
        Assert.Equal((half - 1, half - 1), PlanetTerrainOverlay.TagTile(new PlanetTileKey(0, 6, 63, 63), 255, 255));
        Assert.Equal((-half + 2, -half + 512), PlanetTerrainOverlay.TagTile(new PlanetTileKey(0, 5, 0, 1), 1, 0));
    }

    [Fact]
    public void Panneau_un_seul_fond_zones_masquables_et_tout_retirer()
    {
        var vm = new PlanetMapTerrainViewModel();
        Assert.True(vm.Style.IsEmpty);
        vm.SetLegend(Legend());
        vm.Choices.Single(c => c.Key == "eco").SelectCommand.Execute(null);
        vm.Groups[0].Items[1].ToggleCommand.Execute(null);
        vm.Tags[0].IsChecked = true;
        vm.Tags[2].IsChecked = true;
        Assert.Equal(new PlanetTerrainStyle(PlanetTerrainZoneKind.Ecosystem, 1UL << 3, PlanetTerrainTags.LooseRock | PlanetTerrainTags.StagnantWater), vm.Style);
        Assert.Equal("Terrain · 3", vm.ButtonLabel);
        vm.Groups[0].Items[1].ToggleCommand.Execute(null);
        Assert.Equal(0UL, vm.Style.HiddenZones);

        vm.Groups[0].Items[0].ToggleCommand.Execute(null);
        vm.Choices.Single(c => c.Key == "geo").SelectCommand.Execute(null);
        Assert.Equal((PlanetTerrainZoneKind.Geology, 0UL), (vm.Style.Zone, vm.Style.HiddenZones));
        Assert.Single(vm.Choices, c => c.IsSelected);

        vm.ClearCommand.Execute(null);
        Assert.True(vm.Style.IsEmpty);
        Assert.Empty(vm.Groups);
    }

    [Fact]
    public async Task Tuiles_recolorees_sans_recalcul_et_abandonnees_hors_de_la_vue()
    {
        var rows = 0;
        using var ready = new SemaphoreSlim(0);
        using var set = new PlanetTerrainTileSet(6, (_, _, row) =>
        {
            Interlocked.Increment(ref rows);
            row.Fill(1);
        }, () => ready.Release(), null);
        var key = new PlanetTileKey(0, 6, 1, 2);
        set.Request([key]);
        Assert.True(await ready.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        var red = unchecked((int)0xFFFF0000);
        var blue = unchecked((int)0xFF0000FF);
        Assert.Equal(SKColors.Red, Pixel(set.Get(key, [0, red])));
        Assert.Equal(SKColors.Blue, Pixel(set.Get(key, [0, blue])));
        Assert.Equal(PlanetMapTiles.TilePixels, rows);
        set.Clear();
        Assert.Null(set.Get(key, [0, red]));
    }

    private static SKColor Pixel(SKImage? image)
    {
        using var bitmap = SKBitmap.FromImage(Assert.IsType<SKImage>(image));
        return bitmap.GetPixel(10, 10);
    }
}

/// <summary>Calque « Terrain » sur la vraie planète.</summary>
[Collection(Nyx1Collection.Name)]
public class Nyx1TerrainOverlayTests(Nyx1Fixture nyx)
{
    [Fact]
    public void Etiquettes_de_la_carte_identiques_a_celles_du_calcul()
    {
        Assert.SkipUnless(nyx.Available, nyx.SkipReason);
        var random = new Random(3);
        int rocks = 0, stagnant = 0;
        for (var i = 0; i < 40_000; i++)
        {
            var (face, tx, ty) = (random.Next(6), random.Next(PlanetGrid.TilesPerSide) - PlanetGrid.TilesPerSide / 2, random.Next(PlanetGrid.TilesPerSide) - PlanetGrid.TilesPerSide / 2);
            var (cx, cy) = (tx << PlanetGrid.TileShift, ty << PlanetGrid.TileShift);
            var tags = nyx.Tags.MapTagsAtTile(face, tx, ty);
            Assert.Equal(nyx.Tags.IsLooseRockAtCell(face, cx, cy), tags.HasFlag(PlanetBiomeTag.LooseRock));
            Assert.Equal(nyx.Tags.AtCellTile(face, cx, cy).Rock >= PlanetBiomeTags.RockFieldThreshold, tags.HasFlag(PlanetBiomeTag.RockField));
            if (nyx.Tags.IsStagnantWaterAtCell(face, cx, cy))
            {
                Assert.True(tags.HasFlag(PlanetBiomeTag.StagnantWater));
            }
            rocks += tags.HasFlag(PlanetBiomeTag.LooseRock) ? 1 : 0;
            stagnant += tags.HasFlag(PlanetBiomeTag.StagnantWater) ? 1 : 0;
        }
        Assert.InRange(rocks, 400, 4000);
        Assert.InRange(stagnant, 40, 1000);
    }

    [Fact]
    public void Tous_les_noms_de_Nyx_I_sont_traduits()
    {
        Assert.SkipUnless(nyx.Available, nyx.SkipReason);
        var legend = PlanetTerrainLegend.From(nyx.Map);
        Assert.Equal(16, legend.Ecosystems.Count);
        Assert.DoesNotContain(legend.Ecosystems.Concat(legend.Geologies).Concat(legend.Soils), z => z.Name.Contains('_') || z.Family == "Autres");
    }

    [Fact]
    public async Task Temps_de_calcul_des_tuiles()
    {
        Assert.SkipUnless(nyx.Available, nyx.SkipReason);
        using var ready = new SemaphoreSlim(0);
        using var overlay = new PlanetTerrainOverlay(nyx.Map, PlanetTerrainLegend.From(nyx.Map), () => ready.Release());
        foreach (var (name, set, keys) in new (string, PlanetTerrainTileSet, PlanetTileKey[])[]
                 {
                     ("planète, zones", overlay.ZoneTiles, [PlanetTerrainTileSet.Global]),
                     ("étiquettes, 9 tuiles", overlay.TagTiles, Enumerable.Range(0, 9).Select(i => new PlanetTileKey(1, 6, 20 + i % 3, 20 + i / 3)).ToArray()),
                 })
        {
            var cpu = Process.GetCurrentProcess().TotalProcessorTime;
            var clock = Stopwatch.StartNew();
            set.Request(keys);
            foreach (var _ in keys)
            {
                Assert.True(await ready.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken));
            }
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"{name} : {clock.ElapsedMilliseconds} ms, processeur {(Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds:F0} ms");
        }
    }
}
