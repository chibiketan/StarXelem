using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StarXelem.Services.Mining;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Overlay;
using StarXelem.Services.Planet.Points;
using StarXelem.Services.Position;

namespace StarXelem.ViewModels;

/// <summary>Fiche de l'amas, du lieu ou du point choisi, et cible de l'overlay.</summary>
public sealed partial class PlanetMapSelectionViewModel : ObservableObject
{
    private readonly PlanetMapSession _session;
    private readonly PlanetMapFiltersViewModel _filters;
    private readonly PlanetMapRocksViewModel _rocks;
    private readonly IPlayerPositionService _position;
    private readonly IPlanetTargetService _targetService;

    /// <summary>Amas dont les rochers sont en cours de calcul.</summary>
    private PlanetMapCellKey? _loadingRocks;

    public PlanetMapSelectionViewModel(PlanetMapSession session, PlanetMapFiltersViewModel filters, PlanetMapPointsViewModel points, PlanetMapRocksViewModel rocks,
        IPlayerPositionService position, IPlanetTargetService targetService)
    {
        _session = session;
        _filters = filters;
        Points = points;
        _rocks = rocks;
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

    /// <summary>Points de l'utilisateur : modification et suppression depuis la fiche.</summary>
    public PlanetMapPointsViewModel Points { get; }

    /// <summary>Amas choisi sur la carte.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCluster), nameof(HasClusterScu), nameof(HasNothingSelected))]
    private PlanetMapCluster? _selectedCluster;

    /// <summary>Lieu choisi sur la carte ou dans la recherche.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlace), nameof(HasNothingSelected))]
    private PlanetMapPlace? _selectedPlace;

    /// <summary>Point de l'utilisateur choisi sur la carte, dans la liste ou dans la recherche.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPoint), nameof(HasNothingSelected))]
    private PlanetUserPoint? _selectedPoint;

    public bool HasPoint => SelectedPoint is not null;

    /// <summary>Icône, note et serveur du point choisi.</summary>
    [ObservableProperty]
    private PlanetPointCard? _pointCard;

    /// <summary>La fiche demande de confirmer la suppression du point.</summary>
    [ObservableProperty]
    private bool _isConfirmingDelete;

    /// <summary>Le texte à partager vient d'être copié.</summary>
    [ObservableProperty]
    private bool _isPointCopied;

    public string DeleteQuestion => $"Supprimer « {SelectedPoint?.Name} » ? Cette action est définitive.";

    public bool HasCluster => SelectedCluster is not null;

    public bool HasClusterScu => HasCluster && HasScu;

    public bool HasPlace => SelectedPlace is not null && SelectedCluster is null;

    public bool HasNothingSelected => SelectedCluster is null && SelectedPlace is null && SelectedPoint is null;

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

    /// <summary>L'amas a des SCU : faux pour les gemmes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasClusterScu))]
    private bool _hasScu;

    /// <summary>« Calculés » ou « Estimés ».</summary>
    [ObservableProperty]
    private string _scuLabel = "";

    /// <summary>D'où viennent les SCU affichés.</summary>
    [ObservableProperty]
    private string _scuNote = "";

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

    /// <summary>Amas, lieu ou point de la fiche : entouré sur la carte.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetLabel), nameof(IsSelectionTarget))]
    private PlanetMapTarget? _selected;

    /// <summary>« Centrer la carte ici » : la carte doit montrer l'élément de la fiche.</summary>
    public event EventHandler<PlanetMapTarget>? CenterRequested;

    [RelayCommand]
    private void Center()
    {
        if (Selected is { } selected)
        {
            CenterRequested?.Invoke(this, selected);
        }
    }

    /// <summary>L'amas, le lieu ou le point affiché est la cible.</summary>
    public bool IsSelectionTarget => Target?.IsSame(Selected) == true;

    public string TargetLabel => IsSelectionTarget ? "Ne plus cibler" : "Cibler";

    [RelayCommand]
    private void ToggleTarget()
    {
        if (IsSelectionTarget)
        {
            Target = null;
        }
        else if (Selected is { } selected)
        {
            Target = selected;
        }
    }

    private static PlanetMapTarget TargetOf(PlanetUserPoint point) => new(point.Name, point.X, point.Y, point.Z, null, null, point);

    [RelayCommand]
    private void AskDelete()
    {
        IsPointCopied = false;
        IsConfirmingDelete = true;
    }

    [RelayCommand]
    private void CancelDelete() => IsConfirmingDelete = false;

    [RelayCommand]
    private Task DeletePointAsync()
    {
        IsConfirmingDelete = false;
        return SelectedPoint is { } point ? Points.DeleteAsync(point) : Task.CompletedTask;
    }

    /// <summary>Un point a été créé ou modifié : sa fiche s'affiche, et la cible suit s'il est ciblé.</summary>
    public void OnPointSaved(PlanetUserPoint point)
    {
        if (Target?.UserPoint?.Id == point.Id)
        {
            Target = TargetOf(point);
        }
        Select(null, null, point);
    }

    /// <summary>Un point a été supprimé : il n'est plus affiché ni ciblé.</summary>
    public void OnPointDeleted(PlanetUserPoint point)
    {
        if (Target?.UserPoint?.Id == point.Id)
        {
            Target = null;
        }
        if (SelectedPoint?.Id == point.Id)
        {
            Select(null, null);
        }
    }

    /// <summary>Choisit l'amas, le lieu ou le point dont la fiche s'affiche.</summary>
    public void Select(PlanetMapCluster? cluster, PlanetMapPlace? place, PlanetUserPoint? point = null)
    {
        IsConfirmingDelete = false;
        IsPointCopied = false;
        SelectedPoint = point;
        OnPropertyChanged(nameof(DeleteQuestion));
        SelectedPlace = place;
        SelectedCluster = cluster;
        Update();
    }

    /// <summary>Remplit la fiche de l'amas, du lieu ou du point choisi.</summary>
    public void Update()
    {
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
        else if (SelectedPoint is { } point)
        {
            FillUserPoint(point);
        }
        // après la fiche : le nom d'un amas reprend son titre
        Selected = SelectedCluster is { } c ? new PlanetMapTarget($"{_session.MineralName(c.Mineral)} · {CardTitle}", c.X, c.Y, c.Z, c, null)
            : SelectedPlace is { } p ? new PlanetMapTarget(p.Name, p.X, p.Y, p.Z, null, p)
            : SelectedPoint is { } own ? TargetOf(own)
            : null;
    }

    private void FillUserPoint(PlanetUserPoint p)
    {
        PointCard = PlanetPointCard.Create(p, Points.CurrentServer, _session.Radius);
        CardCaption = $"Mon point · {PlanetUserPointLook.IconOf(p.Icon).Label.ToLower(CultureInfo.CurrentCulture)}";
        CardTitle = p.Name;
        FillPoint(p.X, p.Y, p.Z, PlanetMath.Length(p.X, p.Y, p.Z) - _session.Radius);
        CoordinatesText = $"{p.Name} · nyx1 {PositionText} km · lat {LatLonText}";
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

        FillModels(c, filter);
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

    /// <summary>SCU de chaque rocher et leur total, ou leurs fourchettes par modèle tant que les rochers ne sont pas calculés.</summary>
    private void FillModels(PlanetMapCluster c, PlanetClusterFilter filter)
    {
        HasScu = !_session.IsGem(c.Mineral);
        if (!HasScu)
        {
            ScuNote = "Le nombre de gemmes dépend du minerai, pas de la taille du rocher.";
            return;
        }
        var rocks = _rocks.Find(c);
        if (rocks is null)
        {
            _ = LoadRocksAsync(c);
        }
        if (rocks is { Count: > 0 })
        {
            FillRocks(rocks.Where(r => r.IsShown(filter.ApplyRule)));
        }
        else
        {
            FillRanges(filter.ModelsOf(c));
        }
    }

    /// <summary>Calcule les rochers de l'amas, puis remplit de nouveau la fiche s'il est toujours choisi.</summary>
    private async Task LoadRocksAsync(PlanetMapCluster c)
    {
        var key = PlanetMapCellKey.Of(c);
        if (_loadingRocks == key)
        {
            return;
        }
        _loadingRocks = key;
        var loaded = await _rocks.LoadAsync(c);
        if (_loadingRocks == key)
        {
            _loadingRocks = null;
        }
        if (loaded && SelectedCluster == c)
        {
            Update();
        }
    }

    /// <summary>Une ligne par modèle et par SCU affichés, du plus gros rocher au plus petit.</summary>
    private void FillRocks(IEnumerable<PlanetMapRock> rocks)
    {
        double total = 0;
        var hasEstimate = false;
        var rows = new List<(PlanetMapRockModel Model, double Scu, string Text)>();
        foreach (var rock in rocks)
        {
            if (ModelOf(rock.Model) is not { } model)
            {
                continue;
            }
            var scu = PlanetRockScu.Of(model.Name, model.Size, rock.Scale);
            var measured = PlanetRockScu.IsMeasured(model.Name);
            hasEstimate |= !measured;
            total += scu;
            rows.Add((model, scu, measured ? PlanetMapFormat.ExactScu(scu) : $"≈ {PlanetMapFormat.Scu(scu)}"));
        }
        foreach (var g in rows.OrderByDescending(r => r.Scu).GroupBy(r => (r.Model, r.Text)))
        {
            AddRow(g.Key.Model, g.Count(), g.Key.Text);
        }
        ScuValue = total <= 0 ? "—" : hasEstimate ? $"≈ {PlanetMapFormat.Scu(total)}" : PlanetMapFormat.ExactScu(total);
        ScuLabel = hasEstimate ? "Estimés" : "Calculés";
        ScuNote = hasEstimate
            ? "≈ : modèle jamais mesuré en jeu. L'échelle du rocher est calculée, mais ses SCU sont estimés d'après la taille du modèle."
            : "SCU calculés pour chaque rocher : sa taille est toujours la même, seules les qualités et la composition changent.";
    }

    private void FillRanges(IEnumerable<int> models)
    {
        double scuMin = 0, scuMax = 0;
        foreach (var g in models.GroupBy(i => i).OrderByDescending(g => g.Count()))
        {
            if (ModelOf(g.Key) is not { } model)
            {
                continue;
            }
            var (min, max) = PlanetRockScu.Range(model);
            scuMin += min * g.Count();
            scuMax += max * g.Count();
            AddRow(model, g.Count(), $"{PlanetMapFormat.Scu(min)}–{PlanetMapFormat.Scu(max)}");
        }
        ScuValue = scuMax > 0 ? $"{PlanetMapFormat.Scu(scuMin)}–{PlanetMapFormat.Scu(scuMax)}" : "—";
        ScuLabel = "Estimés";
        ScuNote = "Fourchettes de SCU : la taille de chaque rocher n'est pas calculée, il faut les données de la même version du jeu.";
    }

    private PlanetMapRockModel? ModelOf(int index) => _session.Summary.Models.FirstOrDefault(m => m.Index == index);

    private void AddRow(PlanetMapRockModel model, int count, string scu)
    {
        var shortName = model.Name.Contains('_') ? model.Name[(model.Name.LastIndexOf('_') + 1)..] : model.Name;
        ModelRows.Add(new PlanetModelRow($"{count} ×", $"{model.Size.ToString("0.0", CultureInfo.CurrentCulture)} m", $"modèle {shortName}", scu));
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
