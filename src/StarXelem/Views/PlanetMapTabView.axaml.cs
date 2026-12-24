using Avalonia.Controls;
using Avalonia.Interactivity;
using StarXelem.ViewModels;

namespace StarXelem.Views;

public partial class PlanetMapTabView : UserControl
{
    public PlanetMapTabView()
    {
        InitializeComponent();
        Map.ItemClicked += (_, item) => (DataContext as PlanetMapTabViewModel)?.OnMapItemClicked(item);
        Map.VisibleCountChanged += (_, count) => (DataContext as PlanetMapTabViewModel)?.Layers.SetVisibleCount(count);
        Map.RocksRequested += async (_, clusters) =>
        {
            if (DataContext is PlanetMapTabViewModel vm && !await vm.Rocks.ShowAsync(clusters))
            {
                Map.ForgetRequestedRocks(clusters);
            }
        };
        Map.MineralLabel = key => (DataContext as PlanetMapTabViewModel)?.Session.MineralName(key) ?? key;
    }

    private void OnZoomIn(object? sender, RoutedEventArgs e) => Map.ZoomIn();

    private void OnZoomOut(object? sender, RoutedEventArgs e) => Map.ZoomOut();

    private void OnWholePlanet(object? sender, RoutedEventArgs e) => Map.ShowWholePlanet();
}
