namespace StarXelem.Services.Mining;

/// <summary>
/// Pièces du p4k écartées des listes « Autres » et de la recherche du meilleur loadout (décision du 2026-12-08) : tests, gabarits, tête du bras
/// du MPUV, module du ROC-DS. Une pièce possédée ou montée reste toujours proposée.
/// </summary>
public static class MiningCatalogFilter
{
    // Groupe des rochers à miner en vaisseau
    private const string ShipMiningKind = "Ship";

    /// <summary>
    /// Rochers à miner en vaisseau que liste l'écran Minage : ceux qu'un preset place quelque part, et les variantes RCD (décision du 2026-12-08).
    /// </summary>
    public static IEnumerable<MiningRock> ShipRocks(MiningCatalog catalog)
    {
        var placedRocks = catalog.PresetRocks.Select(presetRock => presetRock.RockId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return catalog.Rocks.Where(rock => rock.MiningKind == ShipMiningKind && (placedRocks.Contains(rock.Id) || rock.IsRcd));
    }

    /// <summary>
    /// Ressources raffinées (celles que demandent les blueprints) dont le minerai est le minerai principal d'un rocher à miner en vaisseau, sous leur
    /// forme normalisée (<see cref="MiningIds.Normalize"/>).
    /// </summary>
    public static IReadOnlySet<string> ShipMineableResources(MiningCatalog catalog) =>
        ShipRocks(catalog)
            .Select(rock => rock.MainElement?.RefinedResourceRef)
            .OfType<string>()
            .Select(MiningIds.Normalize)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Minerais de Nyx I : ressource du minerai principal → clé de l'écran carte (<c>savrilium</c>). Seule cette planète a des rochers <c>_v5</c>, un par
    /// minerai (<c>MineableRock_SurfaceLegendary_Savrilium_v5</c>) ; la clé est le nom de leur minerai.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Nyx1Minerals(MiningCatalog catalog)
    {
        const string suffix = "_v5";
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rock in catalog.Rocks.Where(rock => rock.TechnicalName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
        {
            var name = rock.TechnicalName[..^suffix.Length];
            if (rock.MainElement is { } main)
            {
                result.TryAdd(main.ResourceRef ?? main.Id, name[(name.LastIndexOf('_') + 1)..].ToLowerInvariant());
            }
        }
        return result;
    }

    public static bool IsListed(MiningLaser laser) =>
        !laser.TechnicalName.Contains("test", StringComparison.OrdinalIgnoreCase)
        && !laser.TechnicalName.Contains("template", StringComparison.OrdinalIgnoreCase)
        && !laser.TechnicalName.Contains("MPUV_Arm", StringComparison.OrdinalIgnoreCase);

    public static bool IsListed(MiningModifier modifier) =>
        !modifier.TechnicalName.Contains("VehicleMod_ROCds", StringComparison.OrdinalIgnoreCase)
        && !modifier.TechnicalName.Contains("test", StringComparison.OrdinalIgnoreCase)
        && !modifier.TechnicalName.Contains("template", StringComparison.OrdinalIgnoreCase);
}
