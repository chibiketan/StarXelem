using System.Collections.Concurrent;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using Sc.External.Common.Game.V1;
using Sc.External.Services.Entitygraph.V1;
using StarBreaker.DataCoreGenerated;
using StarXelem.Data;
using StarXelem.Services;
using StarXelem.Services.LocationService;
using StarXelem.ViewModels;

namespace StarXelem.Models;

public partial class ItemViewModel : ViewModelBase
{
    private readonly ILocationService _locationService;
    private readonly IGrpcClientService _grpcClientService;
    private readonly ItemsTabViewModel _parent;
    private readonly EntityItemQueryResult _entityNodeProperties;
    private readonly ScItemEntity? _scItem;
    private readonly ILocaleEntryRepository _localeRepository;
    private readonly System.Lazy<Task<ResolvedLocation?>> _location;
    public readonly Lazy<Task<string>> _owner;
    // Types sur lesquels s'arrête la résolution d'un emplacement : joueur et vaisseaux, armes, armures, caisses.
    // Les pièces intermédiaires (supports, portes, modules…) sont traversées pour remonter à l'un d'eux.
    private static readonly IList<EItemType> LocationStopTypes = Enum.GetValues<EItemType>()
        .Where(type => IsLocationStopType(type.ToString()))
        .ToList();
    [ObservableProperty] private ItemLocationDisplay? _locationDisplay;
    private ushort? _contentQuality;
    private ulong? _contentQuantity;
    private ResourceContentDisplay? _resourceContent;
    private bool _isCrafted;
    private readonly Lazy<Task<CraftedItemInfo?>> _crafted;
    private readonly Lazy<Task<string?>> _equipmentClass;
    private readonly Lazy<Task<WeaponDamageDisplay?>> _weaponDamage;

    // Équipements de vaisseau : composants, armes, missiles et leurs supports (les mêmes que la fiche loadout).
    private static readonly HashSet<EItemType> ShipEquipmentTypes =
    [
        EItemType.PowerPlant, EItemType.Cooler, EItemType.Shield, EItemType.Radar, EItemType.QuantumDrive, EItemType.JumpDrive,
        EItemType.WeaponGun, EItemType.WeaponDefensive, EItemType.WeaponMining, EItemType.MiningModifier,
        EItemType.Missile, EItemType.MissileLauncher, EItemType.Bomb, EItemType.BombLauncher,
        EItemType.Turret, EItemType.TurretBase, EItemType.WeaponMount, EItemType.UtilityTurret
    ];

    public ulong Id => _entityNodeProperties.EntityNodeProperties.Geid;
    public ulong OwnerId => _entityNodeProperties.EntityNodeProperties.OwnerId;
    public Task<string> Owner => _owner.Value;
    public string ParentUrn => _entityNodeProperties.EntityNodeProperties.ParentUrn;
    public EItemType ItemType => (EItemType)_entityNodeProperties.EntityNodeProperties.ItemTypeEnum;
    public string ItemTypeLabel => ItemTypeLabels.Get(ItemType);
    public EItemSubType ItemSubType => (EItemSubType)_entityNodeProperties.EntityNodeProperties.ItemSubTypeEnum;
    public uint LocationId => _entityNodeProperties.EntityNodeProperties.LocationId;

    /// <summary>Statut de propriété (imprimé, loué, bricked…) porté par le nœud de l'entitygraph.</summary>
    public OwnershipStatus OwnershipStatus => _entityNodeProperties.EntityNodeProperties.OwnershipStatus;

    /// <summary>Horodatage du statut de propriété (début du bricking, imprint…), ou null s'il n'est pas renseigné.</summary>
    public System.DateTime? OwnershipTimestamp => ItemOwnership.ToDate(_entityNodeProperties.EntityNodeProperties.OwnershipTimestamp);

    /// <summary>Objet loué ou bricked, à signaler ; null pour un objet ordinaire.</summary>
    public ItemOwnership? Ownership => ItemOwnership.From(_entityNodeProperties.EntityNodeProperties);
    public bool HasOwnershipBadge => Ownership != null;
    public string? StowLocation => null;
    public string? StowShard => null;
    public string? LocalTypeName => _scItem?.TechnicalName;
    public Task<ResolvedLocation?> Location => _location.Value;

    public EntityEdge? Edge => _entityNodeProperties.EntityEdge;
    public EntityEdgeType? EdgeType => _entityNodeProperties.EntityEdge?.Type;

    public string? EdgeLocation => _entityNodeProperties.EntityEdge?.End.HasInventoryId ?? false
        ? _entityNodeProperties.EntityEdge?.End.InventoryId
        : _entityNodeProperties.EntityEdge?.End.EntityId.ToString();

    public uint? EdgeOccupancy => _entityNodeProperties.EntityEdge?.Properties?.Physical?.Occupancy;
    public uint ClassGuidCrc => _entityNodeProperties.EntityNodeProperties!.ClassGuidCrc;

    public uint? StackSize => _entityNodeProperties.EntityNodeProperties?.StackSize;

    /// <summary>
    /// Qualité du contenu quand toutes ses entrées ont la même (caisse, minéral) ; null pour un contenu vide ou mêlant plusieurs qualités
    /// (sac de minage), dont le détail donne chaque qualité.
    /// </summary>
    public ushort? ContentQuality => _contentQuality;

    /// <summary>
    /// Quantité totale contenue, en µSCU : conteneur de ressources (« rsrccntr.map ») ou soute minière d'un vaisseau (« miningCargoData ») ;
    /// null si l'objet n'est ni l'un ni l'autre.
    /// </summary>
    public ulong? ContentQuantity => _contentQuantity;

    /// <summary>Contenu détaillé (ressource, qualité, quantité) et taux de remplissage, ou null si l'objet ne contient pas de ressources.</summary>
    public ResourceContentDisplay? ResourceContent => _resourceContent;

    /// <summary>Vrai si l'objet porte la variable « Crafting.PersistentItemData ».</summary>
    public bool IsCrafted => _isCrafted;

    /// <summary>Données de craft décodées (valeurs améliorées, matériaux), lues à la première demande ; null si l'objet n'est pas crafté.</summary>
    public Task<CraftedItemInfo?> Crafted => _crafted.Value;

    /// <summary>Classe de l'objet (RecordId de ScItems), ou null si elle est absente de la base locale.</summary>
    public string? ClassRecordId => _scItem?.RecordId;

    /// <summary>Ressource contenue d'après la classe de l'objet, ou null.</summary>
    public string? ContainedResourceRef => _scItem?.ContainedResourceRef;
    public AttachmentType? EdgeAttachmentType => _entityNodeProperties.EntityEdge?.Properties?.AttachmentType;

    /// <summary>Vrai pour un équipement de vaisseau (composant, arme, missile, support) : le détail affiche sa catégorie, sa taille et son grade.</summary>
    public bool IsShipEquipment => ShipEquipmentTypes.Contains(ItemType);

    /// <summary>Taille de l'équipement (« S3 »), ou « — » si elle est inconnue.</summary>
    public string EquipmentSizeLabel => _scItem?.Size is > 0 and var size ? $"S{size}" : "—";

    /// <summary>Taille d'un équipement de vaisseau (arme, composant…), pour la colonne Taille de la liste ; <c>null</c> pour les autres objets.</summary>
    public int? EquipmentSize => IsShipEquipment && _scItem?.Size is > 0 and var size ? size : null;

    /// <summary>« S3 » pour la colonne Taille, ou <c>null</c>.</summary>
    public string? EquipmentSizeText => EquipmentSize is { } size ? $"S{size}" : null;

    /// <summary>Grade de l'équipement (A à E), ou <c>null</c> s'il n'en a pas.</summary>
    public string? EquipmentGrade => _scItem?.Grade is > 0 and var grade ? ((char)('A' + grade - 1)).ToString() : null;

    public bool HasEquipmentGrade => EquipmentGrade != null;
    public bool IsGradeA => EquipmentGrade == "A";
    public bool IsGradeB => EquipmentGrade == "B";
    public bool IsGradeC => EquipmentGrade == "C";
    public bool IsGradeLow => EquipmentGrade is "D" or "E";

    /// <summary>
    /// Catégorie du composant (Militaire, Compétition…), lue dans sa description localisée (« Class: Military ») à la première demande ;
    /// null si la description n'en donne pas (armes, missiles).
    /// </summary>
    public Task<string?> EquipmentClass => _equipmentClass.Value;

    /// <summary>
    /// Dégâts d'une arme de vaisseau (par type, cadence, DPS), avec les valeurs améliorées si elle est craftée, lus à la première demande ;
    /// null pour les autres objets.
    /// </summary>
    public Task<WeaponDamageDisplay?> WeaponDamage => _weaponDamage.Value;

//    public string? TypeGuid => _entityClassProperties?.Guid;
//    public string? TypeName => _entityClassProperties?.ClassName;
    // Mise en cache : le nom est lu à chaque affichage de cellule, tri et filtrage. Sans cela, chaque accès lançait
    // une nouvelle requête sur la base de locales.
    private readonly Lazy<Task<string?>> _name;
    public Task<string?> Name => _name.Value;
    
    /// <param name="knownLocation">
    /// Emplacement déjà résolu (relu du cache) : il est repris tel quel, sans interroger le serveur, injoignable quand le jeu est fermé.
    /// </param>
    /// <param name="resourceNames">Nom des ressources par clé (CRC32C du GUID du <c>ResourceType</c>), pour nommer le contenu des conteneurs.</param>
    public ItemViewModel(ILocaleEntryRepository localeRepository, ILocationService locationService, IGrpcClientService grpcClientService, ItemsTabViewModel parent,
        EntityItemQueryResult entityItemResult, ScItemEntity? scItem = null, ResolvedLocation? knownLocation = null,
        IReadOnlyDictionary<uint, string>? resourceNames = null)
    {
        _localeRepository = localeRepository;
        _locationService = locationService;
        _grpcClientService = grpcClientService;
        _parent = parent;
        _entityNodeProperties = entityItemResult;
        _scItem = scItem;
        _name = new Lazy<Task<string?>>(GetLocaleValue);
        _location = knownLocation != null
            ? new Lazy<Task<ResolvedLocation?>>(Task.FromResult<ResolvedLocation?>(knownLocation))
            : new Lazy<Task<ResolvedLocation?>>(() => GetLocation().ContinueWith(t =>
            {
                OnPropertyChanged(nameof(Location));
                return t.Result;
            }));
        _owner = new Lazy<Task<string>>(() => _playerNames.GetOrAdd(OwnerId, GetOwner));
        ReadSnapshotVariables(resourceNames);
        _crafted = new Lazy<Task<CraftedItemInfo?>>(() => _isCrafted
            ? _parent.ReadCraftedInfoAsync(entityItemResult)
            : Task.FromResult<CraftedItemInfo?>(null));
        _equipmentClass = new Lazy<Task<string?>>(GetEquipmentClassAsync);
        _weaponDamage = new Lazy<Task<WeaponDamageDisplay?>>(() => ItemType == EItemType.WeaponGun
            ? _parent.ReadWeaponDamageAsync(entityItemResult, Crafted)
            : Task.FromResult<WeaponDamageDisplay?>(null));
    }

    private async Task<string?> GetEquipmentClassAsync()
    {
        var descriptionKey = _scItem?.LocaleDescKey;
        if (!IsShipEquipment || string.IsNullOrEmpty(descriptionKey))
        {
            return null;
        }

        var description = await _localeRepository.GetValueByKeyAsync(descriptionKey).ConfigureAwait(false);
        var match = string.IsNullOrEmpty(description) ? null : ComponentClassRegex().Match(description);
        return match is { Success: true } && Enum.TryParse<ComponentClass>(match.Groups[1].Value, out var componentClass)
            ? P4kShipComponentModel.GetClassLabel(componentClass)
            : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"Class:\s*(\w+)")]
    private static partial System.Text.RegularExpressions.Regex ComponentClassRegex();

    private async Task<string?> GetLocaleValue()
    {
        var localeKey = _scItem?.LocaleNameKey;

        if (!string.IsNullOrEmpty(localeKey))
        {
            var resolved = await _localeRepository.GetValueByKeyAsync(localeKey);
            if (!string.IsNullOrEmpty(resolved))
            {
                return resolved;
            }
        }

        // Fallback sur le nom localisé directement
        return _scItem?.LocalizedName;
    }

    private async Task<string> GetOwner(ulong ownerId)
    {
        if (0 == ownerId)
        {
            return "Aucun [0]";
        }

        try
        {
            CancellationTokenSource cts = new();
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            var name = await _grpcClientService.GetPlayerName(ownerId).WaitAsync(TimeSpan.FromSeconds(5), cts.Token);

            return $"{(String.IsNullOrEmpty(name) ? "Inconnu" : name)} [{ownerId}]";
        }
        catch
        {
            return $"ERREUR [{ownerId}]";
        }
    }

    private static bool IsLocationStopType(string typeName)
    {
        return typeName.StartsWith("NOITEM_", StringComparison.Ordinal)
               || typeName.StartsWith("Char_Armor_", StringComparison.Ordinal)
               || typeName.StartsWith("FPS_Weapon", StringComparison.Ordinal)
               || typeName is nameof(EItemType.WeaponPersonal) or nameof(EItemType.Container) or nameof(EItemType.InventoryContainer);
    }

    private async Task<ResolvedLocation?> GetLocation()
    {
        return await _locationService.ResolveLocation(_entityNodeProperties, LocationStopTypes).ConfigureAwait(false);
        
    }

    /// <summary>
    /// Parcourt les variables du snapshot : contenu d'un conteneur de ressources (toutes ses entrées), soute minière d'un vaisseau,
    /// présence des données de craft. Formats : Documents/2026-12-07-snapshots-donnees-encodees.md, § 3.
    /// </summary>
    private void ReadSnapshotVariables(IReadOnlyDictionary<uint, string>? resourceNames)
    {
        if (_entityNodeProperties.EntitySnapshot is null)
        {
            // Pas de snapshot, pas de contenu
            return;
        }

        IReadOnlyList<ResourceContentEntry>? containerEntries = null;
        MiningCargoContent? miningCargo = null;
        foreach (var snapshotVariable in _entityNodeProperties.EntitySnapshot.Variables)
        {
            switch ((SnapshotVariableNameCrc)snapshotVariable.NameCrc)
            {
                case SnapshotVariableNameCrc.ConteneurRessources:
                    // Sac de minage, caisse, minéral ou réservoir : une entrée par ressource et par qualité.
                    containerEntries = ResourceContainerSnapshot.ReadContainerMap(snapshotVariable.Snapshot.Span);
                    if (containerEntries == null)
                    {
                        Debug.WriteLine($"Contenu de conteneur tronqué, id {_entityNodeProperties.EntityNodeProperties?.Geid}");
                    }
                    break;
                case SnapshotVariableNameCrc.SouteMinage:
                    // Portée par l'entité du vaisseau minier : contenu cumulé et capacité de ses sacs.
                    miningCargo = ResourceContainerSnapshot.ReadMiningCargo(snapshotVariable.Snapshot.Span);
                    if (miningCargo == null)
                    {
                        Debug.WriteLine($"Soute minière tronquée, id {_entityNodeProperties.EntityNodeProperties?.Geid}");
                    }
                    break;
                case SnapshotVariableNameCrc.DonneesCraft:
                    // Le décodage (valeurs améliorées, matériaux) passe par DataCore : il n'est fait qu'à l'affichage du détail.
                    _isCrafted = true;
                    break;
                default:
                    // Pas de valeur reconnue, rien à faire
                    break;
            }
        }

        if (containerEntries != null)
        {
            SetResourceContent("Contenu", containerEntries, containerEntries.Sum(entry => entry.MicroScu), _scItem?.ContainerCapacityMicroScu, resourceNames);
        }
        else if (miningCargo != null)
        {
            SetResourceContent("Soute minière", miningCargo.Entries, miningCargo.TotalMicroScu, miningCargo.CapacityMicroScu, resourceNames);
        }
    }

    private void SetResourceContent(string caption, IReadOnlyList<ResourceContentEntry> entries, long totalMicroScu, long? capacityMicroScu,
        IReadOnlyDictionary<uint, string>? resourceNames)
    {
        var lines = entries
            .Select(entry => new ResourceContentLine(ResourceName(entry.ResourceKey, resourceNames), entry.Quality, entry.MicroScu))
            .OrderBy(line => line.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenByDescending(line => line.Quality)
            .ToList();

        _resourceContent = new ResourceContentDisplay(caption, lines, totalMicroScu, capacityMicroScu);
        _contentQuantity = totalMicroScu >= 0 ? (ulong)totalMicroScu : null;
        // Une seule qualité pour tout le contenu (caisse, minéral) ; un sac mêlant plusieurs qualités n'en a pas qui le résume.
        _contentQuality = entries.Select(entry => entry.Quality).Distinct().Count() == 1 ? entries[0].Quality : null;
    }

    private static string ResourceName(uint resourceKey, IReadOnlyDictionary<uint, string>? resourceNames) =>
        resourceNames != null && resourceNames.TryGetValue(resourceKey, out var name) ? name : $"Ressource inconnue ({resourceKey:x8})";

    enum SnapshotVariableNameCrc: uint
    {
        ConteneurRessources = ResourceContainerSnapshot.ContainerMapNameCrc, // "rsrccntr.map"
        SouteMinage         = ResourceContainerSnapshot.MiningCargoNameCrc,  // "miningcargodata"
        DonneesCraft        = 2_174_272_695, // "crafting.persistentitemdata"
        // « SEntityTemperatureSerialization::temperature » (u16 ÷ 65535 × maximum du composant), et non une qualité de craft : non lue.
        Temperature         = 3_382_973_477
    }
    
    private static ConcurrentDictionary<ulong, Task<string?>> _playerNames = new();
    
}
