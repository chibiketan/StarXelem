using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using StarXelem.Services.Scan.Win32;

namespace StarXelem.Views.Overlay;

/// <summary>
/// Overlay de guidage de la carte de Nyx I : au premier plan, sans prendre le focus du jeu, déplacé en le faisant glisser à la souris.
/// </summary>
public partial class PlanetOverlayWindow : Window
{
    private const int ScreenMargin = 24;

    /// <summary>Écart entre la souris et le coin de la fenêtre pendant un déplacement, en pixels de l'écran.</summary>
    private PixelPoint? _grab;

    public PlanetOverlayWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
    }

    /// <summary>L'overlay vient d'être déplacé (à la fin du geste).</summary>
    public event EventHandler<PixelPoint>? Moved;

    /// <summary>Dernière position si elle est encore sur un écran, sinon en haut à gauche de l'écran principal (la position du jeu est lue en haut à droite) ; à appeler avant
    /// l'affichage.</summary>
    public void ApplyPlacement(PixelPoint? saved)
    {
        WindowStartupLocation = WindowStartupLocation.Manual;
        // un point un peu à l'intérieur : l'overlay doit rester saisissable
        if (saved is { } position && Screens.All.Any(s => s.WorkingArea.Contains(new PixelPoint(position.X + 40, position.Y + 16))))
        {
            Position = position;
            return;
        }
        if ((Screens.Primary ?? Screens.All.FirstOrDefault()) is not { } screen)
        {
            return;
        }
        var margin = (int)(ScreenMargin * screen.Scaling);
        Position = new PixelPoint(screen.WorkingArea.X + margin, screen.WorkingArea.Y + margin);
    }

    /// <summary>Place de la fenêtre, en pixels de l'écran.</summary>
    public PixelRect GetScreenBounds() => new(Position, PixelSize.FromSize(ClientSize, RenderScaling));

    private void OnOpened(object? sender, EventArgs e)
    {
        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
        {
            return;
        }
        // pas de WS_EX_TRANSPARENT, contrairement au bandeau du scan : la souris doit pouvoir le saisir
        var exStyle = NativeMethods.GetWindowExStyle(handle).ToInt64() | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
        NativeMethods.SetWindowExStyle(handle, new IntPtr(exStyle));
    }

    // Déplacement fait à la main : avec WS_EX_NOACTIVATE, celui de Windows (BeginMoveDrag) ne montre la fenêtre qu'une fois la souris relâchée.
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _grab = this.PointToScreen(e.GetPosition(this)) - Position;
            e.Pointer.Capture(this);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_grab is { } grab)
        {
            Position = this.PointToScreen(e.GetPosition(this)) - grab;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
        EndMove();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndMove();
    }

    private void EndMove()
    {
        if (_grab is not null)
        {
            _grab = null;
            Moved?.Invoke(this, Position);
        }
    }
}
