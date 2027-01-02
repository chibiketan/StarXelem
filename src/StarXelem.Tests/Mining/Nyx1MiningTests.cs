using StarXelem.Services.Mining;
using Xunit;

namespace StarXelem.Tests.Mining;

/// <summary>Rochers de Nyx I dans l'écran Minage : liste et calculs avec leurs propres réglages.</summary>
public class Nyx1MiningTests
{
    private static readonly MiningGlobals Nyx1Globals = new("MiningGlobalParamsShip_v5", 72.5f, 1.45f, 0.6f, 1f, 707f, 7.61f, 1f);
    private static readonly MiningGlobals UsualGlobals = new("MiningGlobalParamsShip", 10f, 0.2f, 0.6f, 1f, 5122.499f, 0.7f, 1f);
    private static readonly MiningElement Savrilium = new("savrilium", "Savrilium_Ore", "ref-savrilium", "Savrilium", 18.06f, 0.95f, 1000f);
    private static readonly MiningElement Gold = new("or", "Gold_Ore", "ref-or", "Or", 19.32f, 0.5f, 550f);

    private static MiningRock Rock(string name, string kind, MiningGlobals globals) => new(name, name, "Savrilium (Ore)", kind, "Surface", "Legendary", false, "", 0,
        [new MiningCompositionPart(0, Savrilium, 0, 100, 1, 1), new MiningCompositionPart(1, Savrilium, 0, 100, 1, 1), new MiningCompositionPart(2, Gold, 0, 100, 1, 1)],
        globals);

    private static readonly MiningRock Nyx1Rock = Rock("MineableRock_SurfaceLegendary_Savrilium_v5", "Other", Nyx1Globals);

    // Prospector, Helix I et deux Rieger-C3
    private static readonly MiningHeadSetup Head = new(
        new MiningLaser("helix", "helix", "Helix I", 1, "", 3900f * 1.25f * 1.25f, 0, 0, 0, 0, 2, 1, [new MiningStatModifier(MiningStat.Resistance, true, 0.7f)]), []);

    /// <summary>Captures du 2027-01-01 : SCU, résistance (tronquée), instabilité et « Impossible » affichés par le HUD.</summary>
    [Theory]
    [InlineData(4827f, 14.83f, 60.75f, 7.97f, 57, 355.58f)]
    [InlineData(3388f, 12.51f, 34.93f, 9.19f, 47, 233.44f)]
    [InlineData(4118f, 15.24f, 48.91f, 6.30f, 53, 300.68f)]
    public void Captures_du_HUD_sur_Nyx_I(float mass, float first, float second, float gold, int resistance, float instability)
    {
        var result = MiningCalculator.Compute(new MiningRockSample(Nyx1Rock, [first, second, gold], mass), [Head], null);

        Assert.Equal(23.92f, result.Scu, 0.02f);
        Assert.Equal(resistance, (int)(result.Resistance * 100f));
        Assert.Equal(instability, result.Instability, 0.05f);
        Assert.Equal(MiningDifficulty.Impossible, result.Difficulty);
    }

    [Fact]
    public void Masse_max_divisee_par_7_25_sur_Nyx_I()
    {
        var usual = Rock("MineableRock_SurfaceLegendary_Savrilium", "Ship", UsualGlobals);
        float[] percentages = [12.5f, 35f, 9f];

        var ratio = MiningCalculator.MaxMass(new MiningRockSample(usual, percentages, 1f), [Head], null)
            / MiningCalculator.MaxMass(new MiningRockSample(Nyx1Rock, percentages, 1f), [Head], null);

        Assert.Equal(7.25f, ratio, 0.01f);
    }

    [Fact]
    public void Liste_de_l_ecran_Minage()
    {
        var placed = Rock("MineableRock_SurfaceLegendary_Savrilium", "Ship", UsualGlobals);
        var unplaced = Rock("MineableRock_Inutilise", "Ship", UsualGlobals);
        var onFoot = Rock("MineableRock_FPS_Aphorite_v5", "Fps", UsualGlobals with { Name = "MiningGlobalParamsFPS_v5" });
        var catalog = MiningCatalog.Empty with
        {
            Rocks = [placed, unplaced, onFoot, Nyx1Rock],
            PresetRocks = [new MiningPresetRock("preset", placed.Id, 1f, 1f)],
        };

        Assert.Equal([placed, Nyx1Rock], MiningCatalogFilter.ShipRocks(catalog));
    }
}
