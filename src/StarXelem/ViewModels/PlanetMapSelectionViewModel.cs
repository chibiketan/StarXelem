using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StarXelem.Services.Mining;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Overlay;
using StarXelem.Services.Position;

namespace StarXelem.ViewModels;

/// <summary>Fiche de l'amas ou du lieu choisi, et cible de l'overlay.</summary>
public sealed partial class PlanetMapSelectionViewModel : ObservableObject
{
    private readonly PlanetMapSession _session;
    private readonly PlanetMapFiltersViewModel _filters;
    private readonly IPlayerPositionService _position;
    private readonly IPlanetTargetService _targetService;

    public PlanetMapSelectionViewModel(PlanetMapSession session, PlanetMapFiltersViewModel filters, IPlayerPositionService position, IPlanetTargetService targetService)
    {
        _session = session;
        _filters = filters;
        _position = position;
        _targetService = targetService;
        _filters.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PlanetMapFiltersViewModel.ApplyRule))
            {
                Update();
            }
        };
    }

    /// <summary>Amas choisi sur la carte.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCluster), nameof(HasNothingSelected))]
    private PlanetMapCluster? _selectedCluster;

    /// <summary>Lieu choisi sur la carte ou dans la recherche.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlace), nameof(HasNothingSelected))]
    private PlanetMapPlace? _selectedPlace;

    public bool HasCluster => SelectedCluster is not null;

    public bool HasPlace => SelectedPlace is not null && SelectedCluster is null;

    public bool HasNothingSelected => SelectedCluster is null && SelectedPlace is null;

    [ObservableProperty]
    private string _cardCaption = "";

    [ObservableProperty]
    private string _cardTitle = "";

    [ObservableProperty]
    private string _confidenceBadge = "";

    [ObservableProperty]
    private bool _isConfidenceStrong;

    [ObservableProperty]
    private bool _isConfidenceMedium;

    [ObservableProperty]
    private bool _isConfidenceWeak;

    [ObservableProperty]
    private string _ruleBadge = "";

    [ObservableProperty]
    private bool _isRuleSure;

    [ObservableProperty]
    private string _fromYouValue = "—";

    [ObservableProperty]
    private string _fromYouUnit = "";

    [ObservableProperty]
    private string _fromYouLabel = "Depuis vous";

    [ObservableProperty]
    private string _fromYouDetail = "Pas encore de position";

    [ObservableProperty]
    private string _signatureValue = "—";

    [ObservableProperty]
    private string _signatureDetail = "";

    [ObservableProperty]
    private string _scuValue = "—";

    [ObservableProperty]
    private string _slopeValue = "—";

    [ObservableProperty]
    private string _slopeDetail = "";

    public ObservableCollection<PlanetModelRow> ModelRows { get; } = [];

    [ObservableProperty]
    private string _otherRuleText = "";

    [ObservableProperty]
    private string _nearestHubName = "";

    [ObservableProperty]
    private string _nearestHubDistance = "";

    [ObservableProperty]
    private string _positionText = "";

    [ObservableProperty]
    private string _latLonText = "";

    /// <summary>Texte copié par le bouton « Copier les coordonnées ».</summary>
    [ObservableProperty]
    private string _coordinatesText = "";

    /// <summary>Cible de la carte : trait pointillé depuis le joueur.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetLabel), nameof(IsSelectionTarget))]
    private PlanetMapTarget? _target;

    partial void OnTargetChanged(PlanetMapTarget? value) => _targetService.Target = value;

    /// <summary>L'amas ou le lieu affiché est la cible.</summary>
    public bool IsSelectionTarget =>
        Target is not null && (Target.Cluster is not null && Equals(Target.Cluster, SelectedCluster)
                               || Target.Place is not null && SelectedCluster is null && Equals(Target.Place, SelectedPlace));

    public string TargetLabel => IsSelectionTarget ? "Ne plus cibler" : "Cibler";

    [RelayCommand]
    private void ToggleTarget()
    {
        if (IsSelectionTarget)
        {
            Target = null;
        }
        else if (SelectedCluster is { } c)
        {
            Target = new PlanetMapTarget($"{_session.MineralName(c.Mineral)} · {CardTitle}", c.X, c.Y, c.Z, c, null);
        }
        else if (SelectedPlace is { } p)
        {
            Target = new PlanetMapTarget(p.Name, p.X, p.Y, p.Z, null, p);
        }
        OnPropertyChanged(nameof(IsSelectionTarget));
        OnPropertyChanged(nameof(TargetLabel));
    }

    /// <summary>Choisit l'amas ou le lieu dont la fiche s'affiche.</summary>
    public void Select(PlanetMapCluster? cluster, PlanetMapPlace? place)
    {
        SelectedPlace = place;
        SelectedCluster = cluster;
        Update();
    }

    /// <summary>Remplit la fiche de l'amas ou du lieu choisi.</summary>
    public void Update()
    {
        OnPropertyChanged(nameof(IsSelectionTarget));
        OnPropertyChanged(nameof(TargetLabel));
        OnPropertyChanged(nameof(HasPlace));
        ModelRows.Clear();
        if (SelectedCluster is { } cluster)
        {
            FillCluster(cluster);
        }
        else if (SelectedPlace is { } place)
        {
            FillPlace(place);
        }
    }

    private void FillCluster(PlanetMapCluster c)
    {
        var filter = _filters.Build();
        var n = filter.RocksOf(c);
        var other = _filters.ApplyRule ? c.Rocks : c.RocksWithRule;
        var name = _session.MineralName(c.Mineral);
        CardCaption = $"{name} · {KindLabel(_session.MiningKindOf(c.Mineral))}";
        CardTitle = PlanetMapFormat.PlannedRocks(n);
        ConfidenceBadge = c.Confidence switch
        {
            PlanetRockConfidence.Strong => "Confiance forte",
            PlanetRockConfidence.Medium => "Confiance moyenne",
            _ => "Confiance faible",
        };
        IsConfidenceStrong = c.Confidence == PlanetRockConfidence.Strong;
        IsConfidenceMedium = c.Confidence == PlanetRockConfidence.Medium;
        IsConfidenceWeak = c.Confidence == PlanetRockConfidence.Weak;
        IsRuleSure = PlanetClusterFilter.CertaintyOf(c) == PlanetRuleCertainty.Sure;
        RuleBadge = IsRuleSure ? "Règle : sûre" : "Règle : incertaine";

        var sig = _session.SignatureOf(c.Mineral);
        SignatureValue = sig is { } s ? (n * s).ToString("N0", CultureInfo.CurrentCulture) : "—";
        SignatureDetail = sig is { } s2 ? $"{n} × {s2.ToString("N0", CultureInfo.CurrentCulture)}" : "Signature inconnue";

        FillModels(filter.ModelsOf(c));
        SlopeValue = $"{Math.Round(c.SlopeDeg):0}°";
        SlopeDetail = $"Altitude {PlanetMapFormat.Integer(Math.Round(c.Altitude))} m";
        OtherRuleText = _filters.ApplyRule
            ? $"Sans la règle de la roche nue : {Rocks(other)}."
            : $"Avec la règle de la roche nue : {Rocks(other)}.";
        FillPoint(c.X, c.Y, c.Z, c.Altitude);
        CoordinatesText = $"{name} · {CardTitle} · nyx1 {PositionText} km · lat {LatLonText}";
    }

    private void FillPlace(PlanetMapPlace p)
    {
        var alt = PlanetMath.Length(p.X, p.Y, p.Z) - _session.Radius;
        CardCaption = p.IsHub ? "Hub de la mobiGlas" : p.Kind.Length > 0 ? "Lieu caché" : "Lieu sans fiche";
        CardTitle = p.Name;
        FillPoint(p.X, p.Y, p.Z, alt);
        CoordinatesText = $"{p.Name} · nyx1 {PositionText} km · lat {LatLonText}";
    }

    /// <summary>Rochers par modèle, et total des SCU estimés.</summary>
    private void FillModels(IEnumerable<int> models)
    {
        double scuMin = 0, scuMax = 0;
        foreach (var g in models.GroupBy(i => i).OrderByDescending(g => g.Count()))
        {
            var model = _session.Summary.Models.FirstOrDefault(m => m.Index == g.Key);
            if (model is null)
            {
                continue;
            }
            var (min, max) = PlanetRockScu.Range(model.Size);
            scuMin += min * g.Count();
            scuMax += max * g.Count();
            var shortName = model.Name.Contains('_') ? model.Name[(model.Name.LastIndexOf('_') + 1)..] : model.Name;
            ModelRows.Add(new PlanetModelRow($"{g.Count()} ×", $"{model.Size.ToString("0.0", CultureInfo.CurrentCulture)} m", $"modèle {shortName}",
                $"{PlanetMapFormat.Scu(min)}–{PlanetMapFormat.Scu(max)}"));
        }
        ScuValue = scuMax > 0 ? $"{PlanetMapFormat.Scu(scuMin)}–{PlanetMapFormat.Scu(scuMax)}" : "—";
    }

    /// <summary>Cartes « Depuis vous », hub le plus proche et position d'un point.</summary>
    private void FillPoint(double x, double y, double z, double altitude)
    {
        var player = _position.Last;
        if (player is null)
        {
            FromYouValue = "—";
            FromYouUnit = "";
            FromYouLabel = "Depuis vous";
            FromYouDetail = "Pas encore de position";
        }
        else
        {
            var d = PlanetMath.Distance(player.X, player.Y, player.Z, x, y, z);
            var cap = PlanetMapGeo.Heading(player.X, player.Y, player.Z, x, y, z);
            (FromYouValue, FromYouUnit) = PlanetMapFormat.DistanceParts(d);
            FromYouLabel = $"Depuis vous · cap {PlanetMapFormat.Heading(cap)}";
            FromYouDetail = $"Dénivelé {PlanetMapFormat.AltitudeGap(altitude - (player.DistanceToCenter - _session.Radius))}";
        }
        var hub = PlanetMapGeo.Nearest(_session.Places, x, y, z, p => p.IsHub);
        if (hub is null)
        {
            NearestHubName = "";
            NearestHubDistance = "";
        }
        else
        {
            var d = PlanetMath.Distance(x, y, z, hub.X, hub.Y, hub.Z);
            // cap à suivre en partant du hub, pour rejoindre le point
            var cap = PlanetMapGeo.Heading(hub.X, hub.Y, hub.Z, x, y, z);
            NearestHubName = hub.Name;
            NearestHubDistance = $"{PlanetMapFormat.Kilometers(d, 1)} km · {PlanetMapFormat.Heading(cap)}";
        }
        PositionText = PlanetMapFormat.Position(x, y, z);
        var (lat, lon) = PlanetMapView.ToLatLon(x, y, z);
        LatLonText = PlanetMapFormat.LatLon(lat, lon);
    }

    private static string Rocks(int n) => n == 1 ? "1 rocher" : $"{n} rochers";

    private static string KindLabel(MiningKind kind) => kind switch
    {
        MiningKind.Fps => "minerai à pied",
        MiningKind.GroundVehicle => "minerai pour véhicule",
        _ => "minerai de vaisseau",
    };
}
