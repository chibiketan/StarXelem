using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using StarXelem.ViewModels;

namespace StarXelem.Views;

/// <summary>Saisie d'un point : formulaire, ou texte partagé à coller.</summary>
public partial class PlanetMapPointEditView : UserControl
{
    private PlanetMapPointsViewModel? _points;

    public PlanetMapPointEditView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_points is not null)
        {
            _points.PropertyChanged -= OnPointsPropertyChanged;
        }
        _points = DataContext as PlanetMapPointsViewModel;
        if (_points is not null)
        {
            _points.PropertyChanged += OnPointsPropertyChanged;
        }
    }

    /// <summary>
    /// Une saisie commence : le curseur va dans le premier champ. Sans cela, le focus se perd avec le bouton de la fiche ou du menu qui disparaît, et Échap n'arrive plus à
    /// l'écran.
    /// </summary>
    private void OnPointsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlanetMapPointsViewModel.Form) or nameof(PlanetMapPointsViewModel.Import) && _points is { Form: not null } or { Import: not null })
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.IsEffectivelyVisible) is { } field)
                {
                    field.Focus();
                    field.SelectAll();
                }
            }, DispatcherPriority.Background);
        }
    }

    /// <summary>Colle le presse-papiers dans « Texte reçu » (clic de l'utilisateur).</summary>
    private async void OnPaste(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlanetMapPointsViewModel { Import: { } import } && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard
            && await clipboard.TryGetTextAsync() is { Length: > 0 } text)
        {
            import.Text = text;
        }
    }
}
