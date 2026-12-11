using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StarBreaker.Common;
using StarXelem.Models;
using StarXelem.Services.Mining;
using StarXelem.ViewModels.Mining;

namespace StarXelem.ViewModels;

// Bloc Loadout : vaisseaux possédés ou modèles du p4k, têtes, modules et opérateurs nécessaires.
public partial class MiningTabViewModel
{
    private bool _userPickedShipMode;
    private bool _updatingShipOptions;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsAllShipsMode))] private bool _isOwnedShipsMode;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasOwnedShips))] private int _ownedShipCount;
    [ObservableProperty] private MiningShipOption? _selectedShip;
    [ObservableProperty] private bool _activeModulesOn;

    [ObservableProperty] private string _loadoutBadgeText = string.Empty;
    [ObservableProperty] private string _loadoutCaption = string.Empty;
    [ObservableProperty] private bool _isLoadoutReal;
    [ObservableProperty] private bool _isLoadoutSaved;
    [ObservableProperty] private bool _isLoadoutWarning;

    public bool IsAllShipsMode => !IsOwnedShipsMode;
    public bool HasOwnedShips => OwnedShipCount > 0;

    public ObservableCollection<MiningShipOption> ShipOptions { get; } = [];
    public ObservableCollection<MiningHeadViewModel> Heads { get; } = [];

    public int OperatorsNeeded => Heads.Count(head => head.IsActive && head.Laser != null);

    /// <summary>« 2 têtes actives sur 3 ».</summary>
    public string ActiveHeadsSummary => Heads.Count switch
    {
        0 => "aucune tête",
        1 => OperatorsNeeded == 1 ? "1 tête active" : "tête inactive",
        _ => $"{OperatorsNeeded} {(OperatorsNeeded > 1 ? "têtes actives" : "tête active")} sur {Heads.Count}",
    };

    [RelayCommand]
    private void ShowOwnedShips()
    {
        if (!HasOwnedShips)
        {
            return;
        }
        _userPickedShipMode = true;
        IsOwnedShipsMode = true;
        RefreshShipOptions();
    }

    [RelayCommand]
    private void ShowAllShips()
    {
        _userPickedShipMode = true;
        IsOwnedShipsMode = false;
        RefreshShipOptions();
    }

    partial void OnActiveModulesOnChanged(bool value) => OnInputsChanged();

    partial void OnSelectedShipChanged(MiningShipOption? value)
    {
        if (_updatingShipOptions)
        {
            return;
        }
        BuildHeads(value);
    }

    /// <summary>
    /// Reconstruit la liste des vaisseaux. Sans vaisseau de minage possédé, l'écran passe sur « Tous les vaisseaux de minage » ; tant que l'utilisateur
    /// n'a pas choisi, il revient sur « Mes vaisseaux » dès qu'il en a. Les têtes ne sont recréées que si le vaisseau ou son loadout change.
    /// </summary>
    private void RefreshShipOptions()
    {
        OwnedShipCount = _player.Ships.Count;
        if (!_userPickedShipMode || !HasOwnedShips)
        {
            IsOwnedShipsMode = HasOwnedShips;
        }

        var options = IsOwnedShipsMode
            ? _player.Ships.Select(ship => new MiningShipOption(ship.Ship.Entitlement.Urn, ship.Name,
                ship.Ship.HasCustomName ? ship.Ship.Shipname : null, ship, null)).ToList()
            : _catalog.ShipNames
                .OrderBy(entry => entry.Value, StringComparer.CurrentCultureIgnoreCase)
                .Select(entry => new MiningShipOption(entry.Key, entry.Value, null, null, entry.Key))
                .ToList();

        var previous = SelectedShip;
        var next = options.FirstOrDefault(option => option.Key == previous?.Key) ?? options.FirstOrDefault();

        _updatingShipOptions = true;
        try
        {
            Replace(ShipOptions, options);
            SelectedShip = next;
        }
        finally
        {
            _updatingShipOptions = false;
        }

        // Même vaisseau, même état de loadout : on garde les réglages de l'utilisateur.
        var sameLoadout = next != null && previous != null && next.Key == previous.Key
                          && ReferenceEquals(next.Owned?.Heads, previous.Owned?.Heads) && next.Owned?.LoadoutError == previous.Owned?.LoadoutError;
        if (!sameLoadout || Heads.Count == 0)
        {
            BuildHeads(next);
        }
    }

    /// <summary>Crée les têtes du vaisseau : têtes montées (loadout du compte) ou d'origine (modèle, loadout en attente ou en erreur).</summary>
    private void BuildHeads(MiningShipOption? option)
    {
        Heads.Clear();
        UpdateLoadoutBadge(option);
        if (option != null)
        {
            var ports = option.Owned?.Ports
                        ?? _catalog.ShipPorts.Where(port => SameGuid(port.ShipGuid, option.ModelGuid)).ToList();
            var mounted = option.Owned?.Heads;
            var index = 1;
            foreach (var port in ports.OrderBy(p => p.MountPortPath, StringComparer.Ordinal).ThenBy(p => p.PortName, StringComparer.Ordinal))
            {
                if (mounted != null)
                {
                    var head = mounted.FirstOrDefault(h => h.Port != null && h.Port.MountPortPath == port.MountPortPath && h.Port.PortName == port.PortName);
                    AddHead(index++, port, head?.Laser, head?.CraftedPowerFactor ?? 1f, head is { Laser: null } ? head.DisplayName : null, head?.Modules ?? []);
                }
                else
                {
                    var laser = _catalog.Lasers.FirstOrDefault(l => SameGuid(l.Id, port.DefaultLaserId));
                    var modules = port.DefaultModuleIds
                        .Select(id => _catalog.Modules.FirstOrDefault(m => SameGuid(m.Id, id)))
                        .OfType<MiningModifier>()
                        .ToList();
                    AddHead(index++, port, laser, 1f, null, modules);
                }
            }
            // Tête montée sur un port absent du catalogue
            foreach (var head in mounted?.Where(h => h.Port == null) ?? [])
            {
                AddHead(index++, null, head.Laser, head.CraftedPowerFactor, head.Laser == null ? head.DisplayName : null, head.Modules);
            }
        }
        OnInputsChanged();
    }

    private void AddHead(int index, MiningShipPort? port, MiningLaser? laser, float craft, string? unknownName, IReadOnlyList<MiningModifier> modules)
    {
        var head = new MiningHeadViewModel(index, port, PositionOf(port), laser, craft, unknownName, modules, ChoiceContext, () => OnInputsChanged());
        Heads.Add(head);
    }

    private void UpdateLoadoutBadge(MiningShipOption? option)
    {
        IsLoadoutReal = IsLoadoutSaved = IsLoadoutWarning = false;
        if (option == null)
        {
            LoadoutBadgeText = LoadoutCaption = string.Empty;
            return;
        }
        if (option.Owned is not { } owned)
        {
            LoadoutBadgeText = "Loadout d'origine";
            LoadoutCaption = "équipement de série du p4k";
            return;
        }
        if (owned.IsLoadoutPending)
        {
            LoadoutBadgeText = "Loadout d'origine";
            LoadoutCaption = "loadout du compte en cours de lecture…";
            return;
        }
        if (owned.LoadoutError)
        {
            IsLoadoutWarning = true;
            LoadoutBadgeText = "Loadout d'origine";
            LoadoutCaption = "loadout du compte illisible";
            return;
        }
        switch (owned.LoadoutSource)
        {
            case OwnedShipLoadoutSource.Real:
                IsLoadoutReal = true;
                LoadoutBadgeText = "Loadout réel";
                LoadoutCaption = "objets montés, lus sur le compte";
                break;
            case OwnedShipLoadoutSource.Saved:
                IsLoadoutSaved = true;
                LoadoutBadgeText = "Loadout sauvegardé (ASOP)";
                LoadoutCaption = "vaisseau absent de l'univers";
                break;
            default:
                LoadoutBadgeText = "Loadout d'origine";
                LoadoutCaption = "vaisseau introuvable dans l'univers";
                break;
        }
    }

    /// <summary>Position lue dans le nom du port de montage (tourelles du MOLE) : avant, bâbord, tribord.</summary>
    private static string? PositionOf(MiningShipPort? port)
    {
        var path = port?.MountPortPath ?? string.Empty;
        if (path.EndsWith("_front", StringComparison.OrdinalIgnoreCase))
        {
            return "avant";
        }
        if (path.EndsWith("_left", StringComparison.OrdinalIgnoreCase))
        {
            return "bâbord";
        }
        return path.EndsWith("_right", StringComparison.OrdinalIgnoreCase) ? "tribord" : null;
    }

    private static bool SameGuid(string? a, string? b)
    {
        if (a == null || b == null)
        {
            return false;
        }
        if (string.Equals(a.Trim('{', '}', ' '), b.Trim('{', '}', ' '), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        try
        {
            return new CigGuid(a.Trim()).Equals(new CigGuid(b.Trim()));
        }
        catch (Exception)
        {
            return false;
        }
    }
}
