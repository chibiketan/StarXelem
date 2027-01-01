using CommunityToolkit.Mvvm.ComponentModel;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Points;

namespace StarXelem.ViewModels;

/// <summary>« Coller un point » : lit un texte partagé et montre le point avant de l'ajouter.</summary>
public sealed partial class PlanetMapPointImportViewModel : ObservableObject
{
    /// <summary>Texte reçu.</summary>
    [ObservableProperty]
    private string _text = "";

    /// <summary>Point lu, ou null si le texte est vide ou refusé.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreview), nameof(PreviewDetail), nameof(HasPreviewNote))]
    private PlanetPointItem? _preview;

    /// <summary>Raison du refus, ou échec de l'enregistrement.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _error = "";

    public bool HasError => Error.Length > 0;

    public bool HasPreview => Preview is not null;

    public bool HasPreviewNote => Preview is { Point.Note.Length: > 0 };

    /// <summary>Serveur et position du point lu.</summary>
    public string PreviewDetail
    {
        get
        {
            if (Preview is not { Point: var p } item)
            {
                return "";
            }
            var (lat, lon) = PlanetMapView.ToLatLon(p.X, p.Y, p.Z);
            return $"{(item.ServerName.Length > 0 ? $"Serveur {item.ServerName}" : "Sans serveur")} · {PlanetMapFormat.LatLon(lat, lon)}";
        }
    }

    partial void OnTextChanged(string value)
    {
        Preview = PlanetUserPointCodec.TryDecode(value, out var point, out var error) ? new PlanetPointItem(point) : null;
        Error = error;
    }
}
