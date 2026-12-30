using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using StarXelem.Services.Planet.Map;

namespace StarXelem.ViewModels;

/// <summary>Recherche d'un lieu par son nom.</summary>
public sealed partial class PlanetMapSearchViewModel : ObservableObject
{
    private readonly PlanetMapSession _session;

    public PlanetMapSearchViewModel(PlanetMapSession session)
    {
        _session = session;
    }

    /// <summary>Un lieu a été choisi dans la liste.</summary>
    public event EventHandler<PlanetMapPlace>? PlaceChosen;

    /// <summary>Texte de « Rechercher un lieu… ».</summary>
    [ObservableProperty]
    private string _searchText = "";

    /// <summary>Lieux dont le nom contient le texte cherché (hubs d'abord).</summary>
    public ObservableCollection<PlanetMapPlace> SearchResults { get; } = [];

    [ObservableProperty]
    private bool _isSearchOpen;

    partial void OnSearchTextChanged(string value)
    {
        SearchResults.Clear();
        var text = value.Trim();
        if (text.Length >= 2)
        {
            foreach (var place in _session.Places.Where(p => p.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))
                         .OrderByDescending(p => p.IsHub)
                         .ThenBy(p => p.Name.StartsWith(text, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1)
                         .ThenBy(p => p.Name, StringComparer.CurrentCulture)
                         .Take(10))
            {
                SearchResults.Add(place);
            }
        }
        IsSearchOpen = SearchResults.Count > 0;
    }

    /// <summary>Lieu choisi dans la recherche : la carte se centre dessus et sa fiche s'ouvre.</summary>
    [ObservableProperty]
    private PlanetMapPlace? _searchedPlace;

    partial void OnSearchedPlaceChanged(PlanetMapPlace? value)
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
            SearchedPlace = null;
            PlaceChosen?.Invoke(this, value);
        });
    }
}
