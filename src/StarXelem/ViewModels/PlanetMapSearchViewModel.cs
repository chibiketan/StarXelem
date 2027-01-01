using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using StarXelem.Services.Planet.Map;

namespace StarXelem.ViewModels;

/// <summary>Recherche d'un lieu ou d'un point de l'utilisateur par son nom.</summary>
public sealed partial class PlanetMapSearchViewModel : ObservableObject
{
    private readonly PlanetMapSession _session;

    public PlanetMapSearchViewModel(PlanetMapSession session)
    {
        _session = session;
    }

    /// <summary>Un lieu (<see cref="PlanetMapPlace"/>) ou un point (<see cref="PlanetPointItem"/>) a été choisi dans la liste.</summary>
    public event EventHandler<object>? ItemChosen;

    /// <summary>Texte de « Rechercher un lieu… ».</summary>
    [ObservableProperty]
    private string _searchText = "";

    /// <summary>Points de l'utilisateur, puis lieux (hubs d'abord), dont le nom contient le texte cherché.</summary>
    public ObservableCollection<object> SearchResults { get; } = [];

    [ObservableProperty]
    private bool _isSearchOpen;

    partial void OnSearchTextChanged(string value)
    {
        SearchResults.Clear();
        var text = value.Trim();
        if (text.Length >= 2)
        {
            foreach (var point in _session.Points.Where(p => p.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))
                         .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                         .Take(5))
            {
                SearchResults.Add(new PlanetPointItem(point));
            }
            foreach (var place in _session.Places.Where(p => p.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))
                         .OrderByDescending(p => p.IsHub)
                         .ThenBy(p => p.Name.StartsWith(text, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1)
                         .ThenBy(p => p.Name, StringComparer.CurrentCulture)
                         .Take(10 - SearchResults.Count))
            {
                SearchResults.Add(place);
            }
        }
        IsSearchOpen = SearchResults.Count > 0;
    }

    /// <summary>Lieu ou point choisi dans la recherche : la carte se centre dessus et sa fiche s'ouvre.</summary>
    [ObservableProperty]
    private object? _searchedItem;

    partial void OnSearchedItemChanged(object? value)
    {
        if (value is null)
        {
            return;
        }
        // Vider les résultats pendant que la liste traite encore la sélection fait planter Avalonia : on attend la fin du clic.
        Dispatcher.UIThread.Post(() =>
        {
            IsSearchOpen = false;
            SearchText = "";
            SearchedItem = null;
            ItemChosen?.Invoke(this, value);
        });
    }
}
