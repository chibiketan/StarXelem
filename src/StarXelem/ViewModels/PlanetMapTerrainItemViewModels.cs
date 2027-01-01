using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StarXelem.Services.Planet.Map;

namespace StarXelem.ViewModels;

/// <summary>Fond de zones proposé par le panneau « Terrain ».</summary>
public sealed partial class PlanetTerrainChoiceViewModel : ObservableObject
{
    private readonly Action<PlanetTerrainZoneKind> _select;

    /// <param name="key">Clé de l'option <c>--map-terrain</c>.</param>
    public PlanetTerrainChoiceViewModel(PlanetTerrainZoneKind kind, string key, string label, Action<PlanetTerrainZoneKind> select)
    {
        Kind = kind;
        Key = key;
        Label = label;
        _select = select;
    }

    public PlanetTerrainZoneKind Kind { get; }

    public string Key { get; }

    public string Label { get; }

    [ObservableProperty]
    private bool _isSelected;

    [RelayCommand]
    private void Select() => _select(Kind);
}

/// <summary>Famille de zones de la légende ; sans titre pour la géologie et les sols.</summary>
public sealed record PlanetTerrainGroupViewModel(string Label, IReadOnlyList<PlanetTerrainZoneViewModel> Items)
{
    public bool HasLabel => Label.Length > 0;
}

/// <summary>Zone de la légende : un clic la masque ou la montre.</summary>
public sealed partial class PlanetTerrainZoneViewModel : ObservableObject
{
    private readonly Action<PlanetTerrainZoneViewModel> _toggle;

    public PlanetTerrainZoneViewModel(PlanetTerrainZone zone, Action<PlanetTerrainZoneViewModel> toggle)
    {
        Index = zone.Index;
        Name = zone.Name;
        Swatch = new ImmutableSolidColorBrush(Color.FromUInt32(0xFF000000 | zone.Color));
        _toggle = toggle;
    }

    public int Index { get; }

    public string Name { get; }

    public IBrush Swatch { get; }

    [ObservableProperty]
    private bool _isHidden;

    [RelayCommand]
    private void Toggle() => _toggle(this);
}
