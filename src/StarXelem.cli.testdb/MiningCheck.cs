using System.Globalization;
using StarXelem.Data;
using StarXelem.Services.Mining;

namespace StarXelem.Cli.TestDb;

/// <summary>
/// <c>--mining-check</c> : refait avec <see cref="MiningCalculator"/> les captures du HUD (Prospector, Helix I, deux Rieger-C3)
/// à partir de la base existante, sans ouvrir le p4k ni reconstruire la base.
/// </summary>
internal static class MiningCheck
{
    private sealed record Capture(
        string Title,
        string RockTechnicalName,
        (string Element, float Percentage)[] Tiers,
        float Mass,
        string? Gadget,
        float ShownScu,
        int? ShownBaseResistance,
        int ShownResistance,
        float ShownInstability);

    private static readonly Capture[] Captures =
    [
        // Capture du 2026-12-08, Sabir posé : seul le résultat final est affiché
        new("Savrilium, Sabir posé", "MineableRock_AsteroidLegendary_Savrilium",
            [("Savrilium_Ore", 14.21f), ("Savrilium_Ore", 67.04f), ("Gold_Ore", 9.32f)], 30985f, "Mining_Gadget_SHIN_Sabir",
            13.08f, null, 29, 362.64f),
        // Capture du 2026-12-08 : 56 % hors de portée, 39 % sous le laser, instabilité identique
        new("Bexalite", "MineableRock_AsteroidRare_Bexalite",
            [("Bexalite_Raw", 6.05f), ("Bexalite_Raw", 65.94f), ("Gold_Ore", 2.10f), ("Borase_Ore", 3.76f)], 28886f, null,
            35.07f, 56, 39, 435.29f),
        // Captures du 2027-01-01 sur Nyx I : même volume, compositions différentes
        new("Savrilium de Nyx I, 4 827 kg", "MineableRock_SurfaceLegendary_Savrilium_v5",
            [("Savrilium_Ore", 14.83f), ("Savrilium_Ore", 60.75f), ("Gold_Ore", 7.97f)], 4827f, null, 23.92f, null, 57, 355.58f),
        new("Savrilium de Nyx I, 3 388 kg", "MineableRock_SurfaceLegendary_Savrilium_v5",
            [("Savrilium_Ore", 12.51f), ("Savrilium_Ore", 34.93f), ("Gold_Ore", 9.19f)], 3388f, null, 23.92f, null, 47, 233.44f),
        new("Savrilium de Nyx I, 4 118 kg", "MineableRock_SurfaceLegendary_Savrilium_v5",
            [("Savrilium_Ore", 15.24f), ("Savrilium_Ore", 48.91f), ("Gold_Ore", 6.30f)], 4118f, null, 23.92f, null, 53, 300.68f),
    ];

    private const string Laser = "Mining_Laser_THCN_Helix_S1";
    private const string Module = "Mining_Modules_Passive_Rieger_MK3";

    public static async Task<int> RunAsync(IDbContextFactory factory)
    {
        var catalog = await new MiningRepository(factory).LoadCatalogAsync();
        Console.WriteLine($"Catalogue : {catalog.Rocks.Count} rochers, {catalog.Lasers.Count} têtes, {catalog.Modules.Count} modules, "
            + $"{catalog.Gadgets.Count} gadgets, {catalog.ShipPorts.Count} ports de vaisseau");
        if (catalog.Rocks.Count == 0)
        {
            Console.Error.WriteLine($"Aucune donnée de minage dans {factory.DbPath} : reconstruire la base d'abord.");
            return 1;
        }

        var laser = catalog.Lasers.FirstOrDefault(l => l.TechnicalName == Laser);
        var module = catalog.Modules.FirstOrDefault(m => m.TechnicalName == Module);
        if (laser is null || module is null)
        {
            Console.Error.WriteLine($"Introuvable : {(laser is null ? Laser : Module)}");
            return 1;
        }
        var head = new MiningHeadSetup(laser, [module, module]);
        Console.WriteLine($"Tête : {laser.Name} ({laser.FracturePower} de fracture), modules : 2 × {module.Name} ; "
            + $"puissance de fracture {MiningCalculator.FracturePower(head):0.##}");

        var failures = 0;
        foreach (var capture in Captures)
        {
            failures += Check(catalog, capture, head);
        }

        Console.WriteLine();
        Console.WriteLine(failures == 0 ? "Toutes les captures sont reproduites." : $"{failures} écart(s) avec les captures.");
        return failures == 0 ? 0 : 1;
    }

    private static int Check(MiningCatalog catalog, Capture capture, MiningHeadSetup head)
    {
        Console.WriteLine();
        Console.WriteLine($"== {capture.Title}");
        var rock = catalog.Rocks.FirstOrDefault(r => r.TechnicalName == capture.RockTechnicalName);
        if (rock is null)
        {
            Console.Error.WriteLine($"   rocher introuvable : {capture.RockTechnicalName}");
            return 1;
        }

        // Chaque palier capturé va au premier palier libre du même élément : le HUD n'affiche pas les paliers dans l'ordre de la composition
        var percentages = new float[rock.Parts.Count];
        var used = new bool[rock.Parts.Count];
        foreach (var (element, percentage) in capture.Tiers)
        {
            var index = Enumerable.Range(0, rock.Parts.Count).FirstOrDefault(i => !used[i] && rock.Parts[i].Element.Name == element, -1);
            if (index < 0)
            {
                Console.Error.WriteLine($"   palier {element} {percentage} % sans place dans la composition {rock.CompositionName}");
                return 1;
            }
            used[index] = true;
            percentages[index] = percentage;
        }
        Console.WriteLine($"   {rock.Name} [{rock.TechnicalName}], masse {capture.Mass:0}, paliers "
            + string.Join(" ; ", rock.Parts.Select((p, i) => $"{p.Element.ResourceName} {percentages[i]:0.##} %")));

        var gadget = capture.Gadget is null ? null : catalog.Gadgets.FirstOrDefault(g => g.TechnicalName == capture.Gadget);
        if (capture.Gadget is not null && gadget is null)
        {
            Console.Error.WriteLine($"   gadget introuvable : {capture.Gadget}");
            return 1;
        }

        var sample = new MiningRockSample(rock, percentages, capture.Mass);
        var raw = MiningCalculator.Compute(sample, [], null);
        var withLaser = MiningCalculator.Compute(sample, [head], null);
        var result = MiningCalculator.Compute(sample, [head], gadget);

        var failures = 0;
        failures += Compare("SCU", result.Scu, capture.ShownScu, 0.01f, 2);
        if (capture.ShownBaseResistance is { } shownBase)
        {
            failures += CompareHud("résistance brute", raw.BaseResistance, shownBase);
        }
        else
        {
            Console.WriteLine($"   résistance brute : {raw.BaseResistance:0.####} (non capturée)");
        }
        if (gadget is not null)
        {
            Console.WriteLine($"   résistance sous le laser, sans gadget : {withLaser.Resistance:0.####} (non capturée)");
        }
        failures += CompareHud(gadget is null ? "résistance sous le laser" : $"résistance sous le laser + {gadget.Name}", result.Resistance, capture.ShownResistance);
        Console.WriteLine($"   instabilité brute : {raw.Instability:0.##}");
        failures += Compare("instabilité", result.Instability, capture.ShownInstability, 0.001f, 2);
        Console.WriteLine($"   volume {result.Volume:0.#} ; fracture {result.FracturePower:0.##} ; charge nette {result.NetCharge:0.##} ; "
            + $"masse max {result.MaxMass:0} ; durée {(result.Minutes is { } m ? m.ToString("0.##", CultureInfo.CurrentCulture) + " min" : "—")} ; {result.Difficulty}");
        return failures;
    }

    /// <summary>Le HUD tronque la résistance au pour cent.</summary>
    private static int CompareHud(string label, float value, int shown)
    {
        var hud = (int)MathF.Floor(value * 100f + 1e-4f);
        var ok = hud == shown;
        Console.WriteLine($"   {label} : {value:0.####} → {hud} % (HUD {shown} %) {(ok ? "OK" : "ÉCART")}");
        return ok ? 0 : 1;
    }

    /// <summary>Écart relatif toléré : les pourcentages affichés par le HUD sont arrondis.</summary>
    private static int Compare(string label, float value, float shown, float relativeTolerance, int decimals)
    {
        var ok = MathF.Abs(value - shown) <= MathF.Abs(shown) * relativeTolerance;
        var format = "0." + new string('0', decimals);
        Console.WriteLine($"   {label} : {value.ToString(format, CultureInfo.CurrentCulture)} (HUD {shown.ToString(format, CultureInfo.CurrentCulture)}) "
            + (ok ? "OK" : "ÉCART"));
        return ok ? 0 : 1;
    }
}
