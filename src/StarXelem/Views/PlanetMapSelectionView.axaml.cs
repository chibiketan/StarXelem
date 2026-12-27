using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using StarXelem.ViewModels;

namespace StarXelem.Views;

/// <summary>Onglet « Amas » : fiche de l'amas ou du lieu choisi.</summary>
public partial class PlanetMapSelectionView : UserControl
{
    public PlanetMapSelectionView()
    {
        InitializeComponent();
    }

    /// <summary>Copie la position de l'amas ou du lieu choisi (clic de l'utilisateur).</summary>
    private async void OnCopyCoordinates(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlanetMapSelectionViewModel { CoordinatesText.Length: > 0 } vm && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(vm.CoordinatesText);
        }
    }
}
