using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using StarXelem.Services.Mining;
using StarXelem.ViewModels.Mining;

namespace StarXelem.ViewModels;

// Bloc « Où le trouver » : zones des presets de minage où l'on trouve la ressource choisie, avec ses deux parts.
public partial class MiningTabViewModel
{
    private readonly HashSet<string> _selectedSystems = new(StringComparer.Ordinal);
    private ILookup<string, MiningArea> _areasByPreset = Array.Empty<MiningArea>().ToLookup(area => area.PresetId);
    private IReadOnlyDictionary<string, string> _nyx1Minerals = new Dictionary<string, string>();
    private string? _pendingResourceRef;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMapLink))]
    private MiningResourceOption? _selectedResource;

    [ObservableProperty] private bool _includeSecondary;
    [ObservableProperty] private bool _hasLocations;

    public ObservableCollection<MiningResourceOption> ResourceOptions { get; } = [];
    public ObservableCollection<FilterChipViewModel> SystemChips { get; } = [];
    public ObservableCollection<MiningLocationRowViewModel> LocationRows { get; } = [];

    private static string ResourceKey(MiningElement element) => element.ResourceRef ?? element.Id;

    /// <summary>La ressource choisie se trouve sur Nyx I : « Voir sur la carte ».</summary>
    public bool HasMapLink => SelectedResource is { } resource && _nyx1Minerals.ContainsKey(resource.Key);

    [RelayCommand]
    private void OpenPlanetMap()
    {
        if (SelectedResource is { } resource && _nyx1Minerals.TryGetValue(resource.Key, out var mineral))
        {
            WeakReferenceMessenger.Default.Send(new OpenPlanetMapMessage(mineral));
        }
    }

    /// <summary>Ressources des rochers listés, par nom.</summary>
    private void BuildResourceOptions()
    {
        _nyx1Minerals = MiningCatalogFilter.Nyx1Minerals(_catalog);
        _areasByPreset = _catalog.Areas.ToLookup(area => area.PresetId, StringComparer.OrdinalIgnoreCase);
        var resources = RockOptions
            .SelectMany(option => option.Rock.Parts)
            .Select(part => part.Element)
            .GroupBy(ResourceKey, StringComparer.OrdinalIgnoreCase)
            .Select(group => new MiningResourceOption(group.Key, group.First().ResourceName))
            .OrderBy(option => option.Name, StringComparer.CurrentCultureIgnoreCase);
        var selectedKey = SelectedResource?.Key;
        Replace(ResourceOptions, resources);
        SelectedResource = ResourceOptions.FirstOrDefault(option => string.Equals(option.Key, selectedKey, StringComparison.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(HasMapLink));
    }

    /// <summary>
    /// Arrivée depuis Blueprints (ressource raffinée) : comme un choix dans la liste, sur le premier rocher dont le minerai principal donne cette
    /// ressource, à la qualité max de 1000 (décisions du 2026-12-08 et du 2026-12-09). Attend le chargement du catalogue si besoin.
    /// </summary>
    public void ShowResource(string resourceRef)
    {
        _pendingResourceRef = resourceRef;
        TrySelectPendingResource();
    }

    private void TrySelectPendingResource()
    {
        if (_pendingResourceRef is not { } resourceRef || !_isReady || RockOptions.Count == 0)
        {
            return;
        }
        _pendingResourceRef = null;
        var candidates = RockOptions
            .Where(option => option.Rock.MainElement is { } main && MiningIds.Same(main.RefinedResourceRef ?? main.ResourceRef, resourceRef))
            .ToList();
        var rock = candidates.FirstOrDefault(option => option.Rock.Parts[0].MaxQuality >= 1000) ?? candidates.FirstOrDefault();
        if (rock == null)
        {
            _logger.LogWarning("Aucun rocher de vaisseau ne donne la ressource {ResourceRef}", resourceRef);
            return;
        }
        SelectedRock = rock;
        // Rocher déjà choisi : seule la ressource des lieux suit
        SelectResourceOf(rock.Rock);
    }

    /// <summary>Affiche les lieux du minerai principal du rocher.</summary>
    private void SelectResourceOf(MiningRock rock)
    {
        if (rock.MainElement is not { } element)
        {
            return;
        }
        var key = ResourceKey(element);
        SelectedResource = ResourceOptions.FirstOrDefault(option => string.Equals(option.Key, key, StringComparison.OrdinalIgnoreCase));
    }

    partial void OnSelectedResourceChanged(MiningResourceOption? value) => RefreshLocations();

    partial void OnIncludeSecondaryChanged(bool value) => RefreshLocations();

    private void ToggleSystem(string? key)
    {
        if (key == null)
        {
            _selectedSystems.Clear();
        }
        else if (!_selectedSystems.Remove(key))
        {
            _selectedSystems.Add(key);
        }
        RefreshLocations();
    }

    /// <summary>
    /// Une ligne par zone (planète, lune, point de Lagrange, sinon étoile) et par rocher qui contient la ressource : comme minerai principal, ou dans un
    /// autre palier si l'interrupteur « secondaire » est enclenché. Les presets placés dans la même zone sont fusionnés, leurs parts affichées en plage.
    /// Tri par part maximale parmi les rochers du lieu.
    /// </summary>
    private void RefreshLocations()
    {
        if (SelectedResource is not { } resource)
        {
            SystemChips.Clear();
            LocationRows.Clear();
            HasLocations = false;
            return;
        }

        var rocks = RockOptions
            .Select(option => option.Rock)
            .Where(rock => IncludeSecondary
                ? rock.Parts.Any(part => string.Equals(ResourceKey(part.Element), resource.Key, StringComparison.OrdinalIgnoreCase))
                : rock.MainElement is { } main && string.Equals(ResourceKey(main), resource.Key, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(rock => rock.Id, StringComparer.OrdinalIgnoreCase);

        var entries = _catalog.PresetRocks
            .Where(presetRock => rocks.ContainsKey(presetRock.RockId))
            .SelectMany(presetRock => _areasByPreset[presetRock.PresetId].Select(area => (Rock: rocks[presetRock.RockId], PresetRock: presetRock, Area: area)))
            .GroupBy(entry => (entry.Rock.Id, entry.Area.System, Area: entry.Area.AreaId ?? entry.Area.Name))
            .Select(group => new LocationEntry(
                group.First().Rock,
                group.First().Area,
                group.Select(entry => entry.PresetRock.ShareInGroup).ToList(),
                group.Select(entry => entry.PresetRock.GlobalShare).ToList(),
                group.OrderByDescending(entry => entry.Area.LocationCount).Select(entry => PresetLabel(entry.Area)).ToList()))
            .ToList();

        // Puces des systèmes : « Tous », puis chaque système avec son nombre de lignes
        var systems = entries
            .GroupBy(entry => entry.Area.SystemName, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(group => (Name: group.Key, Count: group.Count()))
            .ToList();
        _selectedSystems.RemoveWhere(name => systems.All(system => system.Name != name));
        if (!SystemChips.Select(chip => chip.Key).SequenceEqual(new string?[] { null }.Concat(systems.Select(system => system.Name))))
        {
            SystemChips.Clear();
            SystemChips.Add(new FilterChipViewModel(null, "Tous", ToggleSystem));
            foreach (var system in systems)
            {
                SystemChips.Add(new FilterChipViewModel(system.Name, system.Name, ToggleSystem));
            }
        }
        foreach (var chip in SystemChips)
        {
            chip.Count = chip.Key == null ? entries.Count : systems.FirstOrDefault(system => system.Name == chip.Key).Count;
            chip.IsSelected = chip.Key == null ? _selectedSystems.Count == 0 : _selectedSystems.Contains(chip.Key);
        }

        var shown = entries
            .Where(entry => _selectedSystems.Count == 0 || _selectedSystems.Contains(entry.Area.SystemName))            .OrderByDescending(entry => entry.Shares.Max())
            .ThenByDescending(entry => entry.GlobalShares.Max())
            .ThenBy(entry => entry.Area.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(entry => entry.Rock.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var maxShare = shown.Count > 0 ? shown.Max(entry => entry.Shares.Max()) : 0f;
        Replace(LocationRows, shown.Select(entry => new MiningLocationRowViewModel(
            entry.Rock,
            entry.Area.Name,
            $"{entry.Area.SystemName} · {MiningLabels.RockDetail(entry.Rock)}",
            entry.Shares,
            entry.GlobalShares,
            maxShare > 0 ? entry.Shares.Max() / maxShare : 0f,
            entry.Presets,
            LoadRockFromLocation)));
        HasLocations = LocationRows.Count > 0;
    }

    /// <summary>« HPP_Nyx_KeegerBelt (89 lieux) » : presets fusionnés dans une même zone, rappelés dans l'infobulle.</summary>
    private static string PresetLabel(MiningArea area) =>
        $"{area.PresetName} ({area.LocationCount} {(area.LocationCount > 1 ? "lieux" : "lieu")})";

    /// <summary>Zone et rocher, avec les parts de chaque preset placé dans la zone.</summary>
    private sealed record LocationEntry(MiningRock Rock, MiningArea Area, IReadOnlyList<float> Shares, IReadOnlyList<float> GlobalShares,
        IReadOnlyList<string> Presets);
}
