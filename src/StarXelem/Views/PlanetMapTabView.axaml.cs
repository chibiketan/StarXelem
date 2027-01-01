using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using StarXelem.ViewModels;

namespace StarXelem.Views;

public partial class PlanetMapTabView : UserControl
{
    public PlanetMapTabView()
    {
        InitializeComponent();
        Map.ItemClicked += (_, item) => (DataContext as PlanetMapTabViewModel)?.OnMapItemClicked(item);
        Map.PlaceClicked += (_, e) => (DataContext as PlanetMapTabViewModel)?.OnMapPlaceClicked(e.Direction, e.MetersPerPixel);
        Map.ScaleChanged += (_, scale) => (DataContext as PlanetMapTabViewModel)?.Points.SetScale(scale);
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

    /// <summary>Échap abandonne le placement ou la saisie d'un point.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e is { Handled: false, Key: Key.Escape } && DataContext is PlanetMapTabViewModel { Points.IsEditing: true } vm)
        {
            vm.Points.CancelCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnZoomIn(object? sender, RoutedEventArgs e) => Map.ZoomIn();

    private void OnZoomOut(object? sender, RoutedEventArgs e) => Map.ZoomOut();

    private void OnWholePlanet(object? sender, RoutedEventArgs e) => Map.ShowWholePlanet();
}
