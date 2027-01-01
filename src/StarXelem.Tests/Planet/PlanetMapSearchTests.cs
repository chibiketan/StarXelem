using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using StarXelem.Services.Planet.Map;
using StarXelem.ViewModels;
using StarXelem.Views;

namespace StarXelem.Tests.Planet;

/// <summary>Recherche d'un lieu sur la carte de Nyx I.</summary>
public class PlanetMapSearchTests
{
    /// <summary>Choisir un lieu vide la liste des résultats : cela ne doit pas se faire pendant qu'Avalonia traite la sélection (plantage de la 0.5.0).</summary>
    [Fact]
    public void Choisir_un_lieu_vide_la_recherche_sans_planter()
    {
        var search = new PlanetMapSearchViewModel(new PlanetMapSession(null!, null!, NullLogger.Instance)
        {
            Places = [Place("Bar A"), Place("Bar B"), Place("Autre lieu")],
        });
        var chosen = new List<string>();
        search.ItemChosen += (_, item) => chosen.Add(((PlanetMapPlace)item).Name);
        var list = new PlanetMapSearchView { DataContext = search }.GetLogicalDescendants().OfType<ListBox>().Single();

        // Le même lieu deux fois de suite : la sélection doit être remise à zéro entre les deux.
        for (var i = 1; i <= 2; i++)
        {
            search.SearchText = "bar";
            Assert.Equal(2, list.ItemCount);

            list.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(Enumerable.Repeat("Bar B", i), chosen);
            Assert.Equal("", search.SearchText);
            Assert.Empty(search.SearchResults);
            Assert.False(search.IsSearchOpen);
            Assert.Null(search.SearchedItem);
            Assert.Null(list.SelectedItem);
        }
    }

    private static PlanetMapPlace Place(string name) => new(name, "", false, 0, 0, 1_000_000);
}
