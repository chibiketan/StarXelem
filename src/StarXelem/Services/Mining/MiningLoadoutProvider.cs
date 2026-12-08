using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using StarBreaker.Common;
using StarXelem.Data;
using StarXelem.Models;
using StarXelem.Services.ShipLoadout;

namespace StarXelem.Services.Mining;

/// <summary>
/// Implémentation de <see cref="IMiningLoadoutProvider"/>. À chaque publication des vaisseaux ou des objets, l'instantané est reconstruit hors du
/// thread d'appel : objets et liste des vaisseaux d'abord, puis le loadout de chaque vaisseau de minage, publié au fur et à mesure. Une nouvelle
/// publication annule le calcul en cours.
/// </summary>
public sealed class MiningLoadoutProvider : IMiningLoadoutProvider
{
    private readonly IMiningRepository _repository;
    private readonly IOwnedShipService _ownedShipService;
    private readonly IOwnedMaterialService _ownedMaterialService;
    private readonly IShipLoadoutService _shipLoadoutService;
    private readonly ILogger<MiningLoadoutProvider> _logger;
    private readonly Lock _lock = new();

    private Task<MiningCatalog>? _catalog;
    private CancellationTokenSource? _refreshCts;
    private MiningPlayerData _current = MiningPlayerData.Empty;

    public MiningLoadoutProvider(IMiningRepository repository, IOwnedShipService ownedShipService, IOwnedMaterialService ownedMaterialService,
        IShipLoadoutService shipLoadoutService, ILogger<MiningLoadoutProvider> logger)
    {
        _repository = repository;
        _ownedShipService = ownedShipService;
        _ownedMaterialService = ownedMaterialService;
        _shipLoadoutService = shipLoadoutService;
        _logger = logger;

        _ownedShipService.FleetChanged += (_, _) => Refresh();
        _ownedMaterialService.InventoryChanged += (_, _) => Refresh();
        if (_ownedShipService.Current != null || _ownedMaterialService.Current != null)
        {
            Refresh();
        }
    }

    /// <inheritdoc />
    public MiningPlayerData Current
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public Task<MiningCatalog> GetCatalogAsync(CancellationToken token = default)
    {
        lock (_lock)
        {
            _catalog ??= LoadCatalogAsync();
            return _catalog.WaitAsync(token);
        }
    }

    /// <inheritdoc />
    public void InvalidateCatalog()
    {
        lock (_lock)
        {
            _catalog = null;
        }
        Refresh();
    }

    private async Task<MiningCatalog> LoadCatalogAsync()
    {
        try
        {
            return await _repository.LoadCatalogAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Base absente ou en cours de reconstruction : le prochain appel retentera la lecture.
            _logger.LogWarning(ex, "Lecture du catalogue de minage impossible");
            lock (_lock)
            {
                _catalog = null;
            }
            return MiningCatalog.Empty;
        }
    }

    private void Refresh()
    {
        CancellationTokenSource cts;
        lock (_lock)
        {
            _refreshCts?.Cancel();
            _refreshCts = cts = new CancellationTokenSource();
        }
        _ = Task.Run(() => RefreshAsync(cts.Token));
    }

    private async Task RefreshAsync(CancellationToken token)
    {
        try
        {
            var catalog = await GetCatalogAsync(token).ConfigureAwait(false);
            var fleet = _ownedShipService.Current;
            var inventory = _ownedMaterialService.Current;

            var items = await BuildItemsAsync(catalog, inventory, fleet, token).ConfigureAwait(false);
            var portsByShip = catalog.ShipPorts
                .GroupBy(port => NormalizeGuid(port.ShipGuid), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => (IReadOnlyList<MiningShipPort>)group.ToList(), StringComparer.OrdinalIgnoreCase);

            // Vaisseau de minage = modèle qui porte au moins un port de tête dans son loadout d'origine.
            var ships = (fleet?.Ships ?? [])
                .Select(ship => portsByShip.TryGetValue(NormalizeGuid(ship.Entitlement.EntityClassGuid), out var ports)
                    ? new MiningOwnedShip(ship, ship.HasCustomName ? ship.Name : ship.Shipname, ports, null, null)
                    : null)
                .OfType<MiningOwnedShip>()
                .OrderBy(ship => ship.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            var data = new MiningPlayerData(ships.ToList(), fleet?.FetchedAt, fleet?.IsFromCache ?? false,
                items, inventory?.LoadedAt, inventory?.IsFromCache ?? false);
            Publish(data, token);

            var lasersByCrc = IndexByCrc(catalog.Lasers, laser => laser.Id);
            var modifiersByCrc = IndexByCrc(catalog.Modules.Concat(catalog.Gadgets), modifier => modifier.Id);
            for (var i = 0; i < ships.Count; i++)
            {
                ships[i] = await LoadShipAsync(ships[i], lasersByCrc, modifiersByCrc, token).ConfigureAwait(false);
                data = data with { Ships = ships.ToList() };
                Publish(data, token);
            }
        }
        catch (OperationCanceledException)
        {
            // Une publication plus récente a pris le relais.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Préparation des données de minage du joueur impossible");
        }
    }

    private async Task<MiningOwnedShip> LoadShipAsync(MiningOwnedShip ship, IReadOnlyDictionary<uint, MiningLaser> lasersByCrc,
        IReadOnlyDictionary<uint, MiningModifier> modifiersByCrc, CancellationToken token)
    {
        try
        {
            var loadout = await _shipLoadoutService.GetLoadoutAsync(ship.Ship, token).ConfigureAwait(false);
            var heads = loadout.MiningHeads
                .Select(head => new MiningMountedHead(
                    ship.Ports.FirstOrDefault(port => string.Equals(PortKey(port), head.PortPath, StringComparison.OrdinalIgnoreCase)),
                    head.PortPath,
                    lasersByCrc.GetValueOrDefault(head.ClassCrc),
                    head.DisplayName,
                    head.ModuleClassCrcs.Select(crc => modifiersByCrc.GetValueOrDefault(crc)).OfType<MiningModifier>().ToList(),
                    PowerFactor(head.Crafted)))
                .ToList();
            return ship with { LoadoutSource = loadout.Source, Heads = heads };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Loadout du vaisseau {Ship} impossible à calculer pour le minage", ship.Name);
            return ship with { LoadoutError = true };
        }
    }

    /// <summary>
    /// Têtes, modules et gadgets parmi les objets publiés par l'écran Objets ; le craft n'est lu que pour les têtes. La liste Objets contient aussi
    /// les objets montés sur les vaisseaux : ceux qui figurent dans le loadout réel d'un vaisseau chargé sont écartés, ils sont déjà sur leur tête.
    /// </summary>
    private static async Task<IReadOnlyList<MiningOwnedItem>> BuildItemsAsync(MiningCatalog catalog, OwnedMaterialInventory? inventory, OwnedFleet? fleet,
        CancellationToken token)
    {
        if (inventory == null)
        {
            return [];
        }

        var mounted = (fleet?.Ships ?? [])
            .SelectMany(ship => ship.AttachedEntities)
            .Select(entity => entity.EntityNodeProperties?.Geid ?? 0)
            .ToHashSet();

        var lasers = IndexById(catalog.Lasers, laser => laser.Id);
        var modifiers = IndexById(catalog.Modules.Concat(catalog.Gadgets), modifier => modifier.Id);
        var items = new List<MiningOwnedItem>();
        foreach (var lot in inventory.Lots)
        {
            token.ThrowIfCancellationRequested();
            if (lot.ClassRecordId is not { } classId || mounted.Contains(lot.ItemId))
            {
                continue;
            }
            var key = NormalizeGuid(classId);
            if (lasers.TryGetValue(key, out var laser))
            {
                var crafted = lot.ReadCrafted != null ? await lot.ReadCrafted().ConfigureAwait(false) : null;
                items.Add(new MiningOwnedItem(laser, null, lot.ItemId, lot.Count, lot.Location, PowerFactor(crafted)));
            }
            else if (modifiers.TryGetValue(key, out var modifier))
            {
                items.Add(new MiningOwnedItem(null, modifier, lot.ItemId, lot.Count, lot.Location, 1f));
            }
        }
        return items;
    }

    private void Publish(MiningPlayerData data, CancellationToken token)
    {
        lock (_lock)
        {
            if (token.IsCancellationRequested)
            {
                return;
            }
            _current = data;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Clé d'un port du catalogue, de la même forme que <see cref="OwnedMiningHead.PortPath"/> : support, puis port de tête.</summary>
    private static string PortKey(MiningShipPort port) =>
        port.MountPortPath.Length == 0 ? port.PortName : $"{port.MountPortPath}/{port.PortName}";

    /// <summary>Facteur de puissance d'une tête craftée, appliqué à la fracture et à l'extraction (décision du 2026-12-08).</summary>
    private static float PowerFactor(CraftedItemInfo? crafted) =>
        crafted?.Factors?.GetValueOrDefault(WeaponDamageStats.DamageProperty) is { } factor and > 0 ? factor : 1f;

    private static Dictionary<string, T> IndexById<T>(IEnumerable<T> values, Func<T, string> id)
    {
        var index = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in values)
        {
            index.TryAdd(NormalizeGuid(id(value)), value);
        }
        return index;
    }

    /// <summary>Index par CRC32C du GUID : c'est ainsi que le jeu désigne la classe d'un objet monté.</summary>
    private static Dictionary<uint, T> IndexByCrc<T>(IEnumerable<T> values, Func<T, string> id)
    {
        var index = new Dictionary<uint, T>();
        foreach (var value in values)
        {
            if (TryParseGuid(id(value)) is { } guid)
            {
                index.TryAdd(Crc32c.FromSpan(MemoryMarshal.Cast<CigGuid, byte>([guid])), value);
            }
        }
        return index;
    }

    private static string NormalizeGuid(string value) => TryParseGuid(value)?.ToString() ?? value.Trim();

    private static CigGuid? TryParseGuid(string value)
    {
        try
        {
            return new CigGuid(value.Trim());
        }
        catch (Exception)
        {
            return null;
        }
    }
}
