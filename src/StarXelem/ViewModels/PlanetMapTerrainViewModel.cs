using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StarXelem.Services.Planet.Map;

namespace StarXelem.ViewModels;

/// <summary>Panneau « Terrain » de la carte, qui sert aussi de légende : un fond de zones au choix et des étiquettes de biome par-dessus.</summary>
/// <remarks>Rien n'est affiché à l'ouverture de l'écran ; les choix sont gardés pendant la session.</remarks>
public sealed partial class PlanetMapTerrainViewModel : ObservableObject
{
    private PlanetTerrainLegend? _legend;
    private PlanetTerrainZoneKind _zone;
    private ulong _hiddenZones;
    private bool _updating;

    public PlanetMapTerrainViewModel()
    {
        Choices =
        [
            new PlanetTerrainChoiceViewModel(PlanetTerrainZoneKind.None, "none", "Aucune", SelectZone) { IsSelected = true },
            new PlanetTerrainChoiceViewModel(PlanetTerrainZoneKind.Ecosystem, "eco", "Écosystème", SelectZone),
            new PlanetTerrainChoiceViewModel(PlanetTerrainZoneKind.Geology, "geo", "Géologie", SelectZone),
            new PlanetTerrainChoiceViewModel(PlanetTerrainZoneKind.Soil, "soil", "Sol", SelectZone),
        ];
        Tags = PlanetTerrainLegend.Tags.Select(t => new PlanetLayerItemViewModel(t.Key, t.Name, Color.FromUInt32(0xFF000000 | t.Color))).ToList();
        foreach (var tag in Tags)
        {
            tag.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(PlanetLayerItemViewModel.IsChecked))
                {
                    UpdateStyle();
                }
            };
        }
    }

    /// <summary>Fonds de zones : un seul à la fois.</summary>
    public IReadOnlyList<PlanetTerrainChoiceViewModel> Choices { get; }

    /// <summary>Légende du fond choisi, par famille.</summary>
    public ObservableCollection<PlanetTerrainGroupViewModel> Groups { get; } = [];

    /// <summary>Étiquettes de biome.</summary>
    public IReadOnlyList<PlanetLayerItemViewModel> Tags { get; }

    /// <summary>Le panneau est ouvert.</summary>
    [ObservableProperty]
    private bool _isOpen;

    /// <summary>Les données de la planète sont lues : le calque peut être affiché.</summary>
    [ObservableProperty]
    private bool _hasData;

    [ObservableProperty]
    private string _buttonLabel = "Terrain · 0";

    /// <summary>Un fond de zones est affiché.</summary>
    [ObservableProperty]
    private bool _hasZones;

    /// <summary>Ce que la carte doit dessiner.</summary>
    [ObservableProperty]
    private PlanetTerrainStyle _style = PlanetTerrainStyle.Empty;

    /// <summary>Prend les noms et les couleurs de la planète lue, ou null quand le p4k change.</summary>
    public void SetLegend(PlanetTerrainLegend? legend)
    {
        _legend = legend;
        HasData = legend is not null;
        if (!HasData)
        {
            IsOpen = false;
        }
        // les index peuvent changer d'une version du jeu à l'autre
        _hiddenZones = 0;
        BuildGroups();
        UpdateStyle();
    }

    /// <summary>Choix de l'option <c>--map-terrain</c> : clés d'un fond et d'étiquettes, et <c>open</c> pour ouvrir le panneau.</summary>
    public void Apply(IReadOnlySet<string> keys)
    {
        if (Choices.FirstOrDefault(c => keys.Contains(c.Key)) is { } choice)
        {
            SelectZone(choice.Kind);
        }
        foreach (var tag in Tags)
        {
            tag.IsChecked = keys.Contains(tag.Key);
        }
        IsOpen = keys.Contains("open");
    }

    [RelayCommand]
    private void ToggleOpen() => IsOpen = !IsOpen;

    /// <summary>« Tout retirer » : ni zones ni étiquettes.</summary>
    [RelayCommand]
    private void Clear()
    {
        _updating = true;
        foreach (var tag in Tags)
        {
            tag.IsChecked = false;
        }
        _updating = false;
        SelectZone(PlanetTerrainZoneKind.None);
    }

    private void SelectZone(PlanetTerrainZoneKind kind)
    {
        _zone = kind;
        _hiddenZones = 0;
        foreach (var choice in Choices)
        {
            choice.IsSelected = choice.Kind == kind;
        }
        HasZones = kind != PlanetTerrainZoneKind.None;
        BuildGroups();
        UpdateStyle();
    }

    private void ToggleZone(PlanetTerrainZoneViewModel zone)
    {
        zone.IsHidden = !zone.IsHidden;
        _hiddenZones ^= 1UL << zone.Index;
        UpdateStyle();
    }

    private void BuildGroups()
    {
        Groups.Clear();
        foreach (var family in _legend?.Zones(_zone).GroupBy(z => z.Family) ?? [])
        {
            Groups.Add(new PlanetTerrainGroupViewModel(family.Key, family.Select(z => new PlanetTerrainZoneViewModel(z, ToggleZone)).ToList()));
        }
    }

    private void UpdateStyle()
    {
        if (_updating)
        {
            return;
        }
        var tags = PlanetTerrainLegend.Tags.Where((_, i) => Tags[i].IsChecked).Aggregate(PlanetTerrainTags.None, (all, t) => all | t.Tag);
        ButtonLabel = $"Terrain · {(_zone == PlanetTerrainZoneKind.None ? 0 : 1) + Tags.Count(t => t.IsChecked)}";
        Style = new PlanetTerrainStyle(_zone, _hiddenZones, tags);
    }
}
