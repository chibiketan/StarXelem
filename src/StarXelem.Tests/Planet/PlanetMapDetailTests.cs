using StarXelem.Services.Mining;

namespace StarXelem.Tests.Planet;

public class PlanetMapDetailTests
{
    [Theory]
    [InlineData(1000.0 / 1450, 100)]
    [InlineData(0.5, 50)]
    [InlineData(0.2, 20)]
    [InlineData(0.05, 5)]
    public void Carreaux_du_quadrillage_en_nombres_ronds(double metersPerPixel, double expected) =>
        Assert.Equal(expected, StarXelem.Components.PlanetMap.PlanetMapGrid.Step(metersPerPixel), 6);

    [Fact]
    public void Minerais_de_Nyx_I_tires_des_rochers_v5()
    {
        var globals = new MiningGlobals("test", 1, 1, 1, 1, 1, 1, 1);
        MiningRock Rock(string name, string resource) => new(name, name, name, "Other", "", "", false, "", 0,
            [new MiningCompositionPart(0, new MiningElement(name, name, resource, resource, 1, 1, 1), 0, 1, 1, 1)], globals);
        var catalog = MiningCatalog.Empty with
        {
            Rocks =
            [
                Rock("MineableRock_SurfaceLegendary_Savrilium_v5", "ref-savrilium"), Rock("MineableRock_FPS_Aphorite_v5", "ref-aphorite"),
                Rock("MineableRock_SurfaceRare_Riccite", "ref-riccite"),
            ],
        };
        var map = MiningCatalogFilter.Nyx1Minerals(catalog);
        Assert.Equal(2, map.Count);
        Assert.Equal("savrilium", map["REF-savrilium"]);
        Assert.Equal("aphorite", map["ref-aphorite"]);
    }
}
