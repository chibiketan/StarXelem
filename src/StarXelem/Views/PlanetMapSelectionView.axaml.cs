using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using StarXelem.Services.Planet.Points;
using StarXelem.ViewModels;

namespace StarXelem.Views;

/// <summary>Onglet « Fiche » : fiche de l'amas, du lieu ou du point choisi.</summary>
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

    /// <summary>Copie le texte à partager du point choisi (clic de l'utilisateur).</summary>
    private async void OnCopyPoint(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlanetMapSelectionViewModel { SelectedPoint: { } point } vm && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(PlanetUserPointCodec.Encode(point));
            vm.IsPointCopied = vm.SelectedPoint == point;
        }
    }
}
