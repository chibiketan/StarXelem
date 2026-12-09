using Microsoft.Extensions.Logging;
using Sc.External.Services.Entitygraph.V1;
using EItemType = StarBreaker.DataCoreGenerated.EItemType;
using EntityClassDefinition = StarBreaker.DataCoreGenerated.EntityClassDefinition;
using StarXelem.Data;
using StarXelem.Models;
using StarXelem.Services;
using StarXelem.Services.Mining;
using StarXelem.Services.ShipLoadout;

namespace StarXelem.Cli.TestDb;

/// <summary>
/// <c>--mining-player-check</c> : relit les vaisseaux et les objets du cache (cache.db), les publie comme le font Mon hangar et Objets, puis affiche
/// ce que <see cref="MiningLoadoutProvider"/> en tire : vaisseaux de minage, têtes montées et équipements possédés. Jeu fermé, les loadouts
/// sauvegardés viennent du cache ; ne reconstruit pas la base. <c>--mining-search-check</c> y ajoute la recherche du meilleur loadout.
/// </summary>
internal static class MiningPlayerCheck
{
    public static async Task<int> RunAsync(P4kService p4kService, LocalDatabaseService dbService, DbContextFactory factory, ILoggerFactory loggerFactory,
        string[] args)
    {
        // Le cache est rangé par environnement : Program.cs le déduit du dossier du p4k pour cette vérification.
        Console.WriteLine($"Environnement du cache : {p4kService.SelectedP4KFile?.ChannelName}");

        var grpc = new GrpcClientService(loggerFactory.CreateLogger<GrpcClientService>(), p4kService);
        var cache = new GrpcDataCache(p4kService, grpc, loggerFactory.CreateLogger<GrpcDataCache>());
        var scItems = new ScItemRepository(factory);
        var loadouts = new ShipLoadoutService(p4kService, scItems, grpc, cache, loggerFactory.CreateLogger<ShipLoadoutService>());
        var craftedReader = new CraftedItemReader(p4kService);

        var ownedShips = new OwnedShipService();
        var ownedMaterials = new OwnedMaterialService();
        var provider = new MiningLoadoutProvider(new MiningRepository(factory), ownedShips, ownedMaterials, loadouts,
            loggerFactory.CreateLogger<MiningLoadoutProvider>());

        var catalog = await provider.GetCatalogAsync();
        Console.WriteLine($"Catalogue : {catalog.Rocks.Count} rochers, {catalog.Lasers.Count} têtes, {catalog.ShipPorts.Count} ports de vaisseau");

        // Vaisseaux : comme ShipTabViewModel.RestoreCachedShipsAsync
        var cachedShips = await cache.LoadAsync("ships");
        if (cachedShips == null)
        {
            Console.WriteLine("Aucun vaisseau dans le cache.");
        }
        else
        {
            var ships = GrpcCachePayload.ReadShips(cachedShips.Data);
            foreach (var ship in ships)
            {
                var entity = await dbService.GetShipByGuidAsync(ship.Entitlement.EntityClassGuid);
                ship.ClassRecordName = entity?.TechnicalName ?? ship.Entitlement.EntityClassGuid;
                ship.Shipname = entity?.LocalizedName ?? ship.Entitlement.EntityClassGuid;
            }
            Console.WriteLine($"Cache : {ships.Count} vaisseaux du {cachedShips.FetchedAt:g}");
            ownedShips.Publish(new OwnedFleet(ships, cachedShips.FetchedAt, IsFromCache: true));
        }

        // Objets : comme ItemsTabViewModel.PublishOwnedMaterials (classe par CRC, craft lu à la demande)
        var cachedItems = await cache.LoadAsync("items");
        if (cachedItems == null)
        {
            Console.WriteLine("Aucun objet dans le cache.");
        }
        else
        {
            var items = GrpcCachePayload.ReadItems(cachedItems.Data);
            var lots = new List<OwnedMaterialLot>();
            foreach (var item in items)
            {
                var properties = item.EntityNodeProperties!;
                var scItem = await scItems.GetByCrc32Async(properties.ClassGuidCrc);
                lots.Add(new OwnedMaterialLot(properties.Geid, scItem?.RecordId, null, null, 0, 1, null, () => ReadCraftedAsync(p4kService, craftedReader, item)));
            }
            Console.WriteLine($"Cache : {items.Count} objets du {cachedItems.FetchedAt:g}");
            ownedMaterials.Publish(new OwnedMaterialInventory(lots, cachedItems.FetchedAt.LocalDateTime, items.Count, false, isFromCache: true));
        }

        // Attend la fin des loadouts (publiés vaisseau par vaisseau)
        var deadline = DateTime.UtcNow.AddMinutes(5);
        while ((provider.Current.AreLoadoutsPending
                || (provider.Current.ShipsFetchedAt == null && cachedShips != null)
                || (provider.Current.ItemsLoadedAt == null && cachedItems != null))
               && DateTime.UtcNow < deadline)
        {
            await Task.Delay(250);
        }

        var data = provider.Current;
        if (ownedShips.Current is { } fleet && ownedMaterials.Current is { } inventory)
        {
            // Objets de la liste Objets qui sont montés sur un vaisseau (loadout réel) : ils ne doivent pas compter comme équipements libres
            var attached = fleet.Ships.SelectMany(ship => ship.AttachedEntities).Select(entity => entity.EntityNodeProperties?.Geid ?? 0).ToHashSet();
            var miningIds = catalog.Lasers.Select(laser => laser.Id).Concat(catalog.Modules.Concat(catalog.Gadgets).Select(modifier => modifier.Id)).ToList();
            var mountedMining = inventory.Lots.Count(lot => attached.Contains(lot.ItemId) && miningIds.Any(id => SameId(id, lot.ClassRecordId)));
            Console.WriteLine($"Objets aussi montés sur un vaisseau : {inventory.Lots.Count(lot => attached.Contains(lot.ItemId))}, dont {mountedMining} de minage (écartés)");
        }
        Console.WriteLine();
        Console.WriteLine($"== Vaisseaux de minage : {data.Ships.Count} (vaisseaux {(data.ShipsFromCache ? "du cache" : "du jeu")}, {data.ShipsFetchedAt:g})");
        foreach (var ship in data.Ships)
        {
            Console.WriteLine($"   {ship.Name} [{ship.Ship.TechnicalName}] : loadout {ship.LoadoutSource?.ToString() ?? (ship.LoadoutError ? "en erreur" : "en attente")}, "
                + $"{ship.Ports.Count} port(s) de tête");
            foreach (var head in ship.Heads ?? [])
            {
                var port = head.Port is { } p ? $"{p.MountName} › {p.PortName} S{p.Size}" : $"port hors catalogue ({head.PortPath})";
                var laser = head.Laser?.Name ?? $"{head.DisplayName} (hors catalogue)";
                var modules = head.Modules.Count > 0 ? string.Join(", ", head.Modules.Select(m => m.Name)) : "aucun module";
                var craft = head.CraftedPowerFactor != 1f ? $" ; craft ×{head.CraftedPowerFactor:0.####}" : string.Empty;
                Console.WriteLine($"      {port} : {laser} ; {modules}{craft}");
            }
        }

        Console.WriteLine();
        Console.WriteLine($"== Équipements de minage hors vaisseau : {data.Items.Count} (objets {(data.ItemsFromCache ? "du cache" : "du jeu")}, {data.ItemsLoadedAt:g})");
        foreach (var group in data.Items.GroupBy(item => item.Laser?.Name ?? $"{item.Modifier!.Name} ({(item.Modifier.IsGadget ? "gadget" : "module")})")
                     .OrderBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            var crafted = group.Where(item => item.CraftedPowerFactor != 1f).Select(item => $"×{item.CraftedPowerFactor:0.####}").ToList();
            Console.WriteLine($"   {group.Sum(item => item.Count)} × {group.Key}{(crafted.Count > 0 ? " ; craft " + string.Join(", ", crafted) : string.Empty)}");
        }

        if (args.Contains("--mining-search-check"))
        {
            MiningSearchCheck.Run(catalog, data, args);
        }
        return 0;
    }

    private static bool SameId(string id, string? other) =>
        other != null && string.Equals(id.Trim('{', '}'), other.Trim('{', '}'), StringComparison.OrdinalIgnoreCase);

    private static async Task<CraftedItemInfo?> ReadCraftedAsync(P4kService p4kService, CraftedItemReader reader, EntityItemQueryResult item)
    {
        var properties = item.EntityNodeProperties!;
        var record = await p4kService.GetEntityType(properties.ClassGuidCrc, 3);
        return await reader.ReadAsync(item.EntitySnapshot?.Variables, (EItemType)properties.ItemTypeEnum, record?.Data as EntityClassDefinition);
    }
}
