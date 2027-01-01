using Avalonia;
using Avalonia.Input;
using StarXelem.Services.Planet.Map;

namespace StarXelem.Components;

/// <summary>Souris : déplacement, zoom, survol et clic.</summary>
public sealed partial class PlanetMapControl
{
    private readonly Cursor _dragCursor = new(StandardCursorType.SizeAll);
    private readonly Cursor _handCursor = new(StandardCursorType.Hand);
    private readonly Cursor _pickCursor = new(StandardCursorType.Cross);
    private Point? _dragFrom;
    private Point? _pressedAt;
    private bool _dragged;
    private Point? _cursor;
    private PlanetMapPlace? _hoveredPlace;
    private PlanetMapMark? _hoveredMark;

    /// <summary>Curseur quand rien n'est survolé : une croix pendant le placement d'un point.</summary>
    private Cursor DefaultCursor => IsPicking ? _pickCursor : Cursor.Default;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _dragFrom = e.GetPosition(this);
            _pressedAt = _dragFrom;
            _dragged = false;
            e.Pointer.Capture(this);
            Cursor = _dragCursor;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        _cursor = p;
        if (_dragFrom is { } from)
        {
            if (!_dragged && _pressedAt is { } start && Math.Abs(p.X - start.X) + Math.Abs(p.Y - start.Y) < 4)
            {
                return;
            }
            _dragged = true;
            _followWholePlanet = false;
            _view.Pan(p.X - from.X, p.Y - from.Y);
            _dragFrom = p;
        }
        else
        {
            // les points de l'utilisateur sont dessinés par-dessus le reste, avec leur nom
            var point = _overlayLayer.PointAt(p);
            _hoveredMark = point is null ? _markLayer.At(p) : null;
            _hoveredPlace = point is null && _hoveredMark is null ? _overlayLayer.PlaceAt(p) : null;
            Cursor = !IsPicking && (point is not null || _hoveredMark is not null || _hoveredPlace is not null) ? _handCursor : DefaultCursor;
        }
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var clicked = _dragFrom is not null && !_dragged;
        EndDrag();
        e.Pointer.Capture(null);
        if (clicked)
        {
            var p = e.GetPosition(this);
            if (IsPicking)
            {
                if (_view.Unproject(p.X, p.Y) is { } direction)
                {
                    PlaceClicked?.Invoke(this, (direction, _view.MetersPerPixel));
                }
                return;
            }
            object? item = (object?)_overlayLayer.PointAt(p) ?? (object?)_markLayer.At(p) ?? _overlayLayer.PlaceAt(p);
            ItemClicked?.Invoke(this, item);
        }
    }

    /// <summary>Capture perdue sans relâchement (Alt+Tab pendant un glissement) : la carte ne doit plus suivre la souris.</summary>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    private void EndDrag()
    {
        _dragFrom = null;
        _pressedAt = null;
        Cursor = DefaultCursor;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _cursor = null;
        _hoveredPlace = null;
        _hoveredMark = null;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var p = e.GetPosition(this);
        _followWholePlanet = false;
        _view.Zoom(Math.Pow(1.25, -e.Delta.Y), p.X, p.Y);
        e.Handled = true;
        InvalidateVisual();
    }
}
