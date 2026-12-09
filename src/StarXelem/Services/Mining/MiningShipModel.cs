namespace StarXelem.Services.Mining;

/// <summary>
/// Modèle de vaisseau de minage. Les variantes sont regroupées (décision du 2026-12-08) quand leur nom technique a le même préfixe
/// constructeur_modèle (ARGO_MOLE, ARGO_MOLE_BTALA, ARGO_MOLE_Teach…) et que leurs ports de tête sont identiques (taille et tags).
/// </summary>
/// <param name="Key">Clé stable : préfixe du nom technique et signature des ports.</param>
/// <param name="Name">Nom court du modèle, sans le constructeur (« MOLE »).</param>
/// <param name="ShipGuids">GUID normalisés des variantes, la variante de base en premier.</param>
/// <param name="VariantNames">Noms des variantes, la variante de base en premier.</param>
/// <param name="Ports">Ports de tête de la variante de base, dans l'ordre des têtes de l'écran.</param>
public sealed record MiningShipModel(string Key, string Name, IReadOnlyList<string> ShipGuids, IReadOnlyList<string> VariantNames,
    IReadOnlyList<MiningShipPort> Ports)
{
    /// <summary>Variante de base : celle que l'écran charge pour un loadout d'un vaisseau non possédé.</summary>
    public string BaseGuid => ShipGuids[0];

    public bool Contains(string? shipGuid)
    {
        var normalized = MiningIds.Normalize(shipGuid);
        return normalized.Length > 0 && ShipGuids.Contains(normalized, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Ordre des têtes de l'écran : chemin du support, puis nom du port.</summary>
    public static IReadOnlyList<MiningShipPort> OrderPorts(IEnumerable<MiningShipPort> ports) =>
        ports.OrderBy(port => port.MountPortPath, StringComparer.Ordinal).ThenBy(port => port.PortName, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Modèles des vaisseaux visibles du catalogue, par nom. Un vaisseau possédé absent du catalogue visible forme son propre modèle, pour rester
    /// cherchable.
    /// </summary>
    public static IReadOnlyList<MiningShipModel> Build(MiningCatalog catalog, IEnumerable<MiningOwnedShip> ownedShips)
    {
        var portsByShip = catalog.ShipPorts
            .GroupBy(port => MiningIds.Normalize(port.ShipGuid), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => OrderPorts(group), StringComparer.OrdinalIgnoreCase);

        var ships = catalog.ShipNames
            .Select(entry => (Guid: MiningIds.Normalize(entry.Key), Name: entry.Value, Technical: ShortTechnicalName(catalog.ShipTechnicalNames.GetValueOrDefault(entry.Key))))
            .Where(ship => portsByShip.ContainsKey(ship.Guid))
            .ToList();

        var models = ships
            .GroupBy(ship => $"{TechnicalPrefix(ship.Technical, ship.Guid)}|{Signature(portsByShip[ship.Guid])}", StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var prefix = TechnicalPrefix(group.First().Technical, group.First().Guid);
                // La variante de base porte le préfixe seul (ARGO_MOLE) ; sinon, le nom le plus court
                var variants = group
                    .OrderBy(ship => string.Equals(ship.Technical, prefix, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(ship => ship.Name.Length)
                    .ThenBy(ship => ship.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
                return new MiningShipModel(group.Key, ShortName(variants[0].Name), variants.Select(ship => ship.Guid).ToList(),
                    variants.Select(ship => ship.Name).ToList(), portsByShip[variants[0].Guid]);
            })
            .ToList();

        foreach (var owned in ownedShips)
        {
            var guid = owned.Ports.FirstOrDefault()?.ShipGuid;
            if (guid == null || models.Any(model => model.Contains(guid)))
            {
                continue;
            }
            var normalized = MiningIds.Normalize(guid);
            models.Add(new MiningShipModel($"owned|{normalized}", ShortName(owned.Ship.Shipname), [normalized], [owned.Ship.Shipname], OrderPorts(owned.Ports)));
        }

        return models.OrderBy(model => model.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>« EntityClassDefinition.ARGO_MOLE_BTALA » → « ARGO_MOLE_BTALA ».</summary>
    private static string ShortTechnicalName(string? technicalName) =>
        technicalName is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : string.Empty;

    /// <summary>Constructeur et modèle : « ARGO_MOLE_BTALA » → « ARGO_MOLE ».</summary>
    private static string TechnicalPrefix(string technicalName, string guid)
    {
        if (technicalName.Length == 0)
        {
            return guid;
        }
        var parts = technicalName.Split('_', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? $"{parts[0]}_{parts[1]}" : technicalName;
    }

    /// <summary>Taille et tags de chaque port, dans l'ordre des têtes.</summary>
    private static string Signature(IEnumerable<MiningShipPort> ports) =>
        string.Join(';', ports.Select(port =>
            $"{port.Size}:{string.Join(' ', port.PortTags.Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.OrdinalIgnoreCase))}"));

    /// <summary>« Argo MOLE » → « MOLE » : le nom sans le constructeur.</summary>
    private static string ShortName(string name)
    {
        var space = name.IndexOf(' ');
        return space > 0 && space < name.Length - 1 ? name[(space + 1)..] : name;
    }
}
