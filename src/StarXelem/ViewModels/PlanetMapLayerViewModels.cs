using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;

namespace StarXelem.ViewModels;

/// <summary>Case d'un minerai dans le menu « Couches » de la carte : couleur, nom du jeu, nombre d'amas selon les filtres.</summary>
public partial class PlanetLayerItemViewModel : ObservableObject
{
    public PlanetLayerItemViewModel(string key, string name, Color color)
    {
        Key = key;
        Name = name;
        Color = color;
        Swatch = new ImmutableSolidColorBrush(color);
    }

    public string Key { get; }

    /// <summary>Nom du minerai dans le jeu.</summary>
    public string Name { get; }

    public Color Color { get; }

    public IBrush Swatch { get; }

    [ObservableProperty]
    private bool _isChecked;

    /// <summary>Nombre d'amas sur la planète, selon les filtres (vide tant que le minerai n'est pas calculé).</summary>
    [ObservableProperty]
    private string _count = "";
}

/// <summary>Groupe de minerais du menu « Couches » ; sa case coche ou décoche tout le groupe, à moitié pleine quand une partie est cochée.</summary>
public partial class PlanetLayerGroupViewModel : ObservableObject
{
    private bool _updating;

    public PlanetLayerGroupViewModel(string label, IEnumerable<PlanetLayerItemViewModel> items)
    {
        Label = label;
        Items = new ObservableCollection<PlanetLayerItemViewModel>(items);
        foreach (var item in Items)
        {
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(PlanetLayerItemViewModel.IsChecked) && !_updating)
                {
                    OnPropertyChanged(nameof(IsChecked));
                }
            };
        }
    }

    public string Label { get; }

    public ObservableCollection<PlanetLayerItemViewModel> Items { get; }

    public string Count => Items.Count.ToString(System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>Vrai si tout est coché, faux si rien ne l'est, null sinon.</summary>
    public bool? IsChecked
    {
        get => Items.All(i => i.IsChecked) ? true : Items.Any(i => i.IsChecked) ? null : false;
        set
        {
            var on = value == true;
            _updating = true;
            try
            {
                foreach (var item in Items)
                {
                    item.IsChecked = on;
                }
            }
            finally
            {
                _updating = false;
            }
            OnPropertyChanged();
        }
    }
}
