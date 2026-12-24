using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using StarXelem.ViewModels;

namespace StarXelem.Views;

public partial class PlanetMapTabView : UserControl
{
    public PlanetMapTabView()
    {
        InitializeComponent();
        Map.ItemClicked += (_, item) => (DataContext as PlanetMapTabViewModel)?.OnMapItemClicked(item);
        Map.VisibleCountChanged += (_, count) => (DataContext as PlanetMapTabViewModel)?.SetVisibleCount(count);
        Map.RocksRequested += async (_, clusters) =>
        {
            if (DataContext is PlanetMapTabViewModel vm && !await vm.ShowRocksAsync(clusters))
            {
                Map.ForgetRequestedRocks(clusters);
            }
        };
        Map.MineralLabel = key => (DataContext as PlanetMapTabViewModel)?.MineralLabel(key) ?? key;
    }

    private void OnZoomIn(object? sender, RoutedEventArgs e) => Map.ZoomIn();

    private void OnZoomOut(object? sender, RoutedEventArgs e) => Map.ZoomOut();

    private void OnWholePlanet(object? sender, RoutedEventArgs e) => Map.ShowWholePlanet();

    /// <summary>Copie la position de l'amas ou du lieu choisi (clic de l'utilisateur).</summary>
    private async void OnCopyCoordinates(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlanetMapTabViewModel { CoordinatesText.Length: > 0 } vm && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(vm.CoordinatesText);
        }
    }
}
