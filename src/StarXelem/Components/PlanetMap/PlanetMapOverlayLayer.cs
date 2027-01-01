using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using StarXelem.Extensions;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Points;
using StarXelem.Services.Position;

namespace StarXelem.Components.PlanetMap;

/// <summary>Habillage de la carte, dessiné par Avalonia par-dessus l'image : lieux, joueur et trace, cible, étiquettes et légende.</summary>
internal sealed class PlanetMapOverlayLayer
{
    private const double HubRadius = 4.5;

    /// <summary>Largeur de vue sous laquelle les lieux cachés et sans fiche s'affichent.</summary>
    private const double HiddenPlacesMaxWidth = 200_000;

    /// <summary>Rayon de l'anneau de la cible, en pixels (le rond du joueur est plus petit).</summary>
    private const double TargetRadius = 11;

    /// <summary>Côté du carré d'un point de l'utilisateur, en pixels.</summary>
    private const double PointSize = 24;

    /// <summary>Rayon de l'anneau d'un point choisi, ciblé ou en cours de saisie : il entoure son carré.</summary>
    private const double PointRingRadius = 20;

    private readonly PlanetMapControl _map;

    /// <param name="map">Carte habillée : ses propriétés donnent les lieux, le joueur, la cible et les couleurs.</param>
    public PlanetMapOverlayLayer(PlanetMapControl map)
    {
        _map = map;
    }

    private PlanetMapView View => _map.View;

    /// <summary>Le lieu est dessiné avec la vue et les couches actuelles.</summary>
    private bool IsPlaceShown(PlanetMapPlace place) =>
        place.IsHub ? _map.ShowHubs
        : View.IsAzimuthal && View.ViewWidthMeters <= HiddenPlacesMaxWidth && (place.Kind.Length > 0 ? _map.ShowHiddenPlaces : _map.ShowNoSheetPlaces);

    /// <summary>Lieu dessiné sous un point de l'écran.</summary>
    public PlanetMapPlace? PlaceAt(Point p)
    {
        PlanetMapPlace? best = null;
        var bestD = 10.0;
        foreach (var place in _map.Places ?? [])
        {
            if (!IsPlaceShown(place) || !ProjectPlace(place, out var x, out var y))
            {
                continue;
            }
            var d = Point.Distance(p, new Point(x, y));
            if (d < bestD)
            {
                bestD = d;
                best = place;
            }
        }
        return best;
    }

    private bool ProjectPlace(PlanetMapPlace place, out double x, out double y)
    {
        return ProjectPosition(place.X, place.Y, place.Z, out x, out y)
               && x > -50 && y > -50 && x < View.Width + 50 && y < View.Height + 50;
    }

    /// <summary>Début du nom d'un lieu, à droite de son anneau s'il est choisi ou ciblé.</summary>
    private double PlaceLabelX(PlanetMapPlace place, double x) =>
        x + (place == _map.Selected?.Place || place == _map.Target?.Place ? TargetRadius + 8 : HubRadius + 6);

    /// <summary>Hubs, lieux cachés et lieux sans fiche.</summary>
    public void DrawPlaces(DrawingContext context)
    {
        var places = _map.Places;
        if (places is null)
        {
            return;
        }
        var fill = _map.FindBrush("Sx.SurfaceBrush");
        var info = _map.FindBrush("Sx.InfoBrush");
        var pen = new Pen(info, 1.5);
        var muted = _map.FindBrush("Sx.SecondaryBrush");
        var hiddenPen = new Pen(muted, 1.3);
        var noSheetPen = new Pen(muted, 1.3, new DashStyle([2, 2], 0));
        var labels = View.IsAzimuthal;
        foreach (var place in places)
        {
            if (!IsPlaceShown(place) || !ProjectPlace(place, out var x, out var y))
            {
                continue;
            }
            if (place.IsHub)
            {
                context.DrawEllipse(fill, pen, new Point(x, y), HubRadius, HubRadius);
                if (labels)
                {
                    DrawLabel(context, place.Name, PlaceLabelX(place, x), y);
                }
            }
            else
            {
                context.DrawRectangle(null, place.Kind.Length > 0 ? hiddenPen : noSheetPen, new Rect(x - 4, y - 4, 8, 8));
            }
        }
    }

    /// <summary>Point de l'utilisateur dessiné sous un point de l'écran.</summary>
    public PlanetUserPoint? PointAt(Point p)
    {
        PlanetUserPoint? best = null;
        var bestD = PointSize / 2 + 1;
        foreach (var point in _map.Points ?? [])
        {
            if (ProjectPosition(point.X, point.Y, point.Z, out var x, out var y) && Point.Distance(p, new Point(x, y)) is var d && d <= bestD)
            {
                bestD = d;
                best = point;
            }
        }
        return best;
    }

    /// <summary>Points de l'utilisateur, visibles à tous les zooms, puis celui qu'on est en train de saisir.</summary>
    public void DrawPoints(DrawingContext context)
    {
        foreach (var point in _map.Points ?? [])
        {
            DrawPoint(context, point, isDraft: false);
        }
        if (_map.Draft is { } draft)
        {
            using (context.PushOpacity(0.75))
            {
                DrawPoint(context, draft, isDraft: true);
            }
        }
    }

    private void DrawPoint(DrawingContext context, PlanetUserPoint point, bool isDraft)
    {
        if (!ProjectPosition(point.X, point.Y, point.Z, out var x, out var y) || x < -300 || y < -50 || x > View.Width + 50 || y > View.Height + 50)
        {
            return;
        }
        if (isDraft)
        {
            context.DrawEllipse(null, new Pen(_map.FindBrush("Sx.AccentBrush"), 2.5), new Point(x, y), PointRingRadius, PointRingRadius);
        }
        var color = new SolidColorBrush(Color.FromUInt32(PlanetUserPointLook.ColorOf(point.Color).Argb));
        PlanetPointTile.Draw(context, point.Icon, new Rect(x - PointSize / 2, y - PointSize / 2, PointSize, PointSize), 7, 15, _map.FindBrush("Sx.SurfaceBrush"),
            new Pen(color, 1.5, isDraft ? new DashStyle([2.7, 2], 0) : null), color);
        DrawLabel(context, point.Name, x + PointRingRadius + 6, y);
    }

    private bool ProjectPosition(double px, double py, double pz, out double x, out double y)
    {
        x = y = 0;
        return PlanetMath.Length(px, py, pz) > 1 && View.Project(UnitVector.FromPosition(px, py, pz), out x, out y);
    }

    /// <summary>Joueur (rond Info) et positions précédentes (trace).</summary>
    public void DrawTrailAndPlayer(DrawingContext context)
    {
        var info = _map.FindBrush("Sx.InfoBrush");
        if (_map.Trail is { Count: > 0 } trail)
        {
            var linePen = new Pen(info, 1.5);
            Point? prev = null;
            // le joueur peut avoir avancé depuis le dernier point du trajet
            foreach (var t in _map.Player is { } last && !ReferenceEquals(last, trail[^1]) ? trail.Append(last) : trail)
            {
                if (!ProjectPosition(t.X, t.Y, t.Z, out var x, out var y))
                {
                    prev = null;
                    continue;
                }
                var pt = new Point(x, y);
                var isRead = t.Source == PlayerPositionSource.Screen;
                // points lus à l'écran, un tous les 100 m : de loin, inutile de tous les tracer
                if (isRead && prev is { } near && Math.Abs(near.X - x) + Math.Abs(near.Y - y) < 3)
                {
                    continue;
                }
                if (prev is { } q)
                {
                    using (context.PushOpacity(0.5))
                    {
                        context.DrawLine(linePen, q, pt);
                    }
                }
                if (!isRead)
                {
                    using (context.PushOpacity(0.6))
                    {
                        context.DrawEllipse(info, null, pt, 2.5, 2.5);
                    }
                }
                prev = pt;
            }
        }
        if (_map.Player is { } player && ProjectPosition(player.X, player.Y, player.Z, out var px, out var py))
        {
            context.DrawEllipse(info, new Pen(_map.FindBrush("Sx.TextBrush"), 2), new Point(px, py), 6, 6);
        }
    }

    /// <summary>Anneau d'un élément choisi ou ciblé : autour du carré d'un point de l'utilisateur, ou des rochers d'un amas dessinés un par un.</summary>
    private (Point Center, double Radius) Ring(PlanetMapTarget item, Point at, PlanetMapMarkLayer marks)
    {
        if (item.UserPoint is { } own && (_map.Draft?.Id == own.Id || _map.Points?.Any(p => p.Id == own.Id) == true))
        {
            return (at, PointRingRadius);
        }
        return item.Cluster is { } cluster && marks.RocksCircle(cluster) is { } rocks ? (rocks.Center, Math.Max(TargetRadius, rocks.Radius + 6)) : (at, TargetRadius);
    }

    /// <summary>
    /// Élément dont la fiche est ouverte : anneau blanc bordé de sombre, même si son calque est masqué. Rien s'il est ciblé (il a déjà l'anneau or) ou pendant une saisie.
    /// </summary>
    public void DrawSelected(DrawingContext context, PlanetMapMarkLayer marks)
    {
        if (_map.Selected is not { } selected || _map.Draft is not null || selected.IsSame(_map.Target) || !ProjectPosition(selected.X, selected.Y, selected.Z, out var x, out var y))
        {
            return;
        }
        var (center, radius) = Ring(selected, new Point(x, y), marks);
        context.DrawEllipse(null, new Pen(_map.FindBrush("Sx.BackgroundBrush"), 5), center, radius, radius);
        context.DrawEllipse(null, new Pen(_map.FindBrush("Sx.TextBrush"), 2.5), center, radius, radius);
    }

    /// <summary>Cible : anneau or ; trait pointillé depuis le joueur, avec la distance en ligne droite et le cap (comme le HUD).</summary>
    public void DrawTarget(DrawingContext context, PlanetMapMarkLayer marks)
    {
        if (_map.Target is not { } target || !ProjectPosition(target.X, target.Y, target.Z, out var tx, out var ty))
        {
            return;
        }
        var accent = _map.FindBrush("Sx.AccentBrush");
        var (center, radius) = Ring(target, new Point(tx, ty), marks);
        if (_map.Player is { } player && ProjectPosition(player.X, player.Y, player.Z, out var px, out var py))
        {
            // la ligne s'arrête au bord d'un grand anneau, pour laisser voir l'icône du point ou les rochers
            var length = Point.Distance(new Point(px, py), new Point(tx, ty));
            var end = radius > TargetRadius ? Math.Max(0, 1 - radius / Math.Max(length, 1)) : 1;
            context.DrawLine(new Pen(accent, 2, new DashStyle([3, 3], 0)), new Point(px, py), new Point(px + (tx - px) * end, py + (ty - py) * end));
            var d = PlanetMath.Distance(player.X, player.Y, player.Z, target.X, target.Y, target.Z);
            var cap = PlanetMapGeo.Heading(player.X, player.Y, player.Z, target.X, target.Y, target.Z);
            var text = $"{PlanetMapFormat.Distance(d)} · {PlanetMapFormat.Heading(cap)}";
            var ft = LabelText(text);
            var at = TargetLabelPosition(new Point(px, py), new Point(tx, ty), ft.Width, ft.Height, radius);
            DrawLabel(context, text, at.X, at.Y);
        }
        context.DrawEllipse(null, new Pen(accent, 2.5), center, radius, radius);
    }

    /// <summary>
    /// Début de l'étiquette de distance (milieu de la hauteur) : au milieu du trait, ou à droite des deux cercles si elle en recouvrait un
    /// (joueur tout près de la cible : le rond du joueur masquait le premier chiffre).
    /// </summary>
    internal static Point TargetLabelPosition(Point player, Point target, double width, double height, double radius = TargetRadius)
    {
        var middle = new Point((player.X + target.X) / 2 + 8, (player.Y + target.Y) / 2);
        var label = new Rect(middle.X - 4, middle.Y - height / 2 - 2, width + 8, height + 4).Inflate(radius + 2);
        return label.Contains(player) || label.Contains(target)
            ? new Point(Math.Max(player.X, target.X) + radius + 8, middle.Y)
            : middle;
    }

    /// <summary>Nom du lieu survolé (hubs de loin, lieux cachés).</summary>
    public void DrawHoveredPlace(DrawingContext context, PlanetMapPlace place)
    {
        if (ProjectPlace(place, out var px, out var py) && !(place.IsHub && View.IsAzimuthal))
        {
            DrawLabel(context, place.Name, PlaceLabelX(place, px), py);
        }
    }

    /// <summary>Minerai et nombre de rochers de l'amas survolé.</summary>
    public void DrawHoveredMark(DrawingContext context, PlanetMapMark mark, Point at)
    {
        var mineral = _map.MineralLabel?.Invoke(mark.Cluster.Mineral) ?? mark.Cluster.Mineral;
        DrawLabel(context, $"{mineral} · {PlanetMapFormat.PlannedRocks(mark.Rocks)}", at.X + PlanetMapMarkLayer.CircleRadius + 6, at.Y);
    }

    private FormattedText LabelText(string text) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface(FontWeight.SemiBold), 12, _map.FindBrush("Sx.TextBrush"));

    private void DrawLabel(DrawingContext context, string text, double x, double y)
    {
        var ft = LabelText(text);
        var rect = new Rect(x - 4, y - ft.Height / 2 - 2, ft.Width + 8, ft.Height + 4);
        context.DrawRectangle(_map.FindBrush("Sx.OverlaySurfaceBrush"), null, rect);
        context.DrawText(ft, new Point(x, y - ft.Height / 2));
    }

    /// <summary>Légende en bas à droite : étendue de la vue, position et altitude sous la souris.</summary>
    public void DrawInfo(DrawingContext context, Point? cursor)
    {
        string text;
        if (View.MetersPerPixel >= View.MaxMetersPerPixel * .999 && !View.IsAzimuthal)
        {
            text = $"Planète entière · {PlanetMapFormat.ViewWidth(2 * Math.PI * View.Radius)} de tour à l'équateur";
        }
        else
        {
            text = $"Vue {PlanetMapFormat.ViewWidth(View.ViewWidthMeters)}";
            if (PlanetMapGrid.IsVisible(View))
            {
                text += $" · carreaux de {PlanetMapGrid.Step(View.MetersPerPixel).ToString("0.##", CultureInfo.CurrentCulture)} m";
            }
            if (cursor is { } c && View.Unproject(c.X, c.Y) is { } p)
            {
                var (lat, lon) = PlanetMapView.ToLatLon(p.X, p.Y, p.Z);
                text += $" · curseur {PlanetMapFormat.LatLon(lat, lon)}";
                if (_map.Tiles?.Data.Terrain is { } terrain)
                {
                    text += $" · {PlanetMapFormat.Integer(Math.Round(terrain.Altitude(p)))} m";
                }
            }
        }
        var mono = Application.Current?.FindResource("Sx.FontMono") as FontFamily ?? FontFamily.Default;
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(mono), 11, _map.FindBrush("Sx.SecondaryBrush"));
        var x = _map.Bounds.Width - 14 - ft.Width - 16;
        var y = _map.Bounds.Height - 14 - ft.Height - 8;
        context.DrawRectangle(_map.FindBrush("Sx.OverlaySurfaceBrush"), null, new Rect(x, y, ft.Width + 16, ft.Height + 8));
        context.DrawText(ft, new Point(x + 8, y + 4));
    }

    /// <summary>Zones et étiquettes du point sous la souris, en bas à gauche, quand le calque « Terrain » est affiché.</summary>
    public void DrawTerrainInfo(DrawingContext context, Point? cursor)
    {
        if (_map.Terrain.IsEmpty || _map.Tiles is not { } tiles || cursor is not { } c || View.Unproject(c.X, c.Y) is not { } p)
        {
            return;
        }
        var text = tiles.TerrainOverlay.Describe(p, PlanetMapBackground.AreTagsVisible(View));
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface(FontWeight.Normal), 12, _map.FindBrush("Sx.TextBrush"));
        var y = _map.Bounds.Height - 14 - ft.Height - 8;
        context.DrawRectangle(_map.FindBrush("Sx.OverlaySurfaceBrush"), null, new Rect(14, y, ft.Width + 16, ft.Height + 8));
        context.DrawText(ft, new Point(22, y + 4));
    }

    /// <summary>Police de la charte.</summary>
    public static Typeface Typeface(FontWeight weight)
    {
        var family = Application.Current?.FindResource("Sx.FontSans") as FontFamily ?? FontFamily.Default;
        return new Typeface(family, FontStyle.Normal, weight);
    }
}
