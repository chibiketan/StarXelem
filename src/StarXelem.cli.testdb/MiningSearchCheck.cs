using System.Globalization;
using StarXelem.Services.Mining;

namespace StarXelem.Cli.TestDb;

/// <summary>
/// <c>--mining-search-check</c> : lance la recherche du meilleur loadout (onglet « Meilleur loadout » de l'écran Minage) sur les données du joueur
/// relues du cache, pour chaque critère, et affiche les résultats, le nombre de combinaisons et la durée. Options : <c>--rock=texte</c> (rochers dont
/// le nom contient le texte ; sinon le plus résistant, le médian et le moins résistant), <c>--mass=kg</c>, <c>--operators=n</c>.
/// </summary>
internal static class MiningSearchCheck
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    public static void Run(MiningCatalog catalog, MiningPlayerData player, string[] args)
    {
        var models = MiningShipModel.Build(catalog, player.Ships);
        Console.WriteLine();
        Console.WriteLine($"== Modèles de vaisseau : {models.Count}");
        foreach (var model in models)
        {
            Console.WriteLine($"   {model.Name} [{model.Key}] : {model.Ports.Count} port(s) ; variantes : {string.Join(", ", model.VariantNames)}");
        }

        var rockFilter = Option(args, "--rock=");
        var mass = Option(args, "--mass=") is { } massText ? float.Parse(massText, CultureInfo.InvariantCulture) : (float?)null;
        var operators = Option(args, "--operators=") is { } operatorsText ? int.Parse(operatorsText, CultureInfo.InvariantCulture) : 3;

        var shipRocks = catalog.Rocks.Where(rock => rock.MiningKind == "Ship").ToList();
        var rocks = rockFilter != null
            ? shipRocks.Where(rock => rock.Name.Contains(rockFilter, StringComparison.OrdinalIgnoreCase)
                                      || rock.TechnicalName.Contains(rockFilter, StringComparison.OrdinalIgnoreCase)).Take(3).ToList()
            : Representative(shipRocks);

        var keys = models.Select(model => model.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var rock in rocks)
        {
            var percentages = MiningCalculator.ReferencePercentages(rock, MiningReferenceComposition.MostResistant);
            var sample = new MiningRockSample(rock, percentages, mass ?? 1f);
            Console.WriteLine();
            Console.WriteLine($"######## {rock.Name} [{rock.TechnicalName}], composition la plus résistante, R₀ = {MiningCalculator.BaseResistance(sample):P1}, "
                              + $"masse {(mass is { } m ? m.ToString("N0", French) + " kg" : "non saisie")}, {operators} opérateur(s) au plus");

            foreach (var criterion in Enum.GetValues<MiningSearchCriterion>())
            {
                foreach (var gadgetMode in new[] { MiningSearchGadgetMode.None, MiningSearchGadgetMode.Best })
                {
                    var request = new MiningSearchRequest(sample, mass, criterion, gadgetMode, null, true, operators, models, keys);
                    var result = MiningLoadoutSearch.Run(catalog, player, request, CancellationToken.None);
                    Console.WriteLine();
                    Console.WriteLine($"   ---- {criterion}, gadget {gadgetMode} : {result.Combinations.ToString("N0", French)} combinaisons, "
                                      + $"{result.Elapsed.TotalMilliseconds.ToString("N0", French)} ms");
                    Console.WriteLine("   Mes vaisseaux :");
                    foreach (var entry in result.Owned)
                    {
                        Console.WriteLine($"      {entry.Ship.Name} ({entry.Model.Name}) : {(entry.Best is { } best ? Describe(best) : entry.Status)}");
                        foreach (var change in entry.Best?.Changes ?? [])
                        {
                            Console.WriteLine($"         · {change}");
                        }
                    }
                    Console.WriteLine($"   Nouveaux loadouts : {result.New.Count}");
                    foreach (var loadout in result.New.Take(5))
                    {
                        Console.WriteLine($"      {loadout.Model.Name}{(loadout.Ship != null ? $" ({loadout.Ship.Name})" : string.Empty)} : {Describe(loadout)}");
                        var missing = loadout.Missing.Select(item => $"{item.Count} {item.Name}").ToList();
                        if (loadout.ShipMissing)
                        {
                            missing.Insert(0, "le vaisseau");
                        }
                        Console.WriteLine($"         Manque : {(missing.Count > 0 ? string.Join(", ", missing) : "rien")}");
                    }
                }
            }
        }
    }

    /// <summary>Le rocher de vaisseau le plus résistant, le médian et le moins résistant (composition la plus résistante).</summary>
    private static List<MiningRock> Representative(List<MiningRock> rocks)
    {
        var sorted = rocks
            .Select(rock => (Rock: rock, Resistance: MiningCalculator.BaseResistance(
                new MiningRockSample(rock, MiningCalculator.ReferencePercentages(rock, MiningReferenceComposition.MostResistant), 1f))))
            .OrderByDescending(item => item.Resistance)
            .Select(item => item.Rock)
            .ToList();
        return sorted.Count == 0 ? [] : new[] { sorted[0], sorted[sorted.Count / 2], sorted[^1] }.Distinct().ToList();
    }

    private static string Describe(MiningSearchLoadout loadout)
    {
        var heads = string.Join(" / ", loadout.Heads.Select(head => head == null
            ? "inactive"
            : head.Laser.Name + (head.IsCrafted ? $" (craft ×{head.CraftFactor.ToString("0.00", French)})" : string.Empty)
              + " [" + string.Join(", ", head.Modules.Select(module => module?.Name ?? "—")) + "]"));
        var result = loadout.Result;
        var minutes = result.Minutes is { } value ? value.ToString("0.0", French) + " min" : "impossible";
        return $"{heads} ; gadget {loadout.Gadget?.Name ?? "aucun"} ; masse max {result.MaxMass.ToString("N0", French)} kg, instabilité "
               + $"{result.Instability.ToString("0.00", French)}, extraction {loadout.Extraction.ToString("0.##", French)}, {minutes} ; "
               + $"{loadout.Operators} op., {loadout.Pieces} pièce(s)";
    }

    private static string? Option(string[] args, string prefix) =>
        args.FirstOrDefault(arg => arg.StartsWith(prefix, StringComparison.Ordinal)) is { } arg ? arg[prefix.Length..] : null;
}
