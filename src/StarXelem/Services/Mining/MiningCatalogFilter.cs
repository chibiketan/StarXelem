namespace StarXelem.Services.Mining;

/// <summary>
/// Pièces du p4k écartées des listes « Autres » et de la recherche du meilleur loadout (décision du 2026-12-08) : tests, gabarits, tête du bras
/// du MPUV, module du ROC-DS. Une pièce possédée ou montée reste toujours proposée.
/// </summary>
public static class MiningCatalogFilter
{
    public static bool IsListed(MiningLaser laser) =>
        !laser.TechnicalName.Contains("test", StringComparison.OrdinalIgnoreCase)
        && !laser.TechnicalName.Contains("template", StringComparison.OrdinalIgnoreCase)
        && !laser.TechnicalName.Contains("MPUV_Arm", StringComparison.OrdinalIgnoreCase);

    public static bool IsListed(MiningModifier modifier) =>
        !modifier.TechnicalName.Contains("VehicleMod_ROCds", StringComparison.OrdinalIgnoreCase)
        && !modifier.TechnicalName.Contains("test", StringComparison.OrdinalIgnoreCase)
        && !modifier.TechnicalName.Contains("template", StringComparison.OrdinalIgnoreCase);
}
