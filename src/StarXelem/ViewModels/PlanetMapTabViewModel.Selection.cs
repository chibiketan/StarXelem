using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Overlay;
using StarXelem.Services.Position;
using StarXelem.Services.Position.Screen;

namespace StarXelem.ViewModels;

/// <summary>Ligne « Rochers par modèle » de la fiche d'un amas.</summary>
public sealed record PlanetModelRow(string Count, string Size, string Model, string Scu);

/// <summary>Sous-étape 6b : fiche de l'amas choisi, cible, position du joueur et recherche d'un lieu.</summary>
public partial class PlanetMapTabViewModel
{
    /// <summary>Âge au-delà duquel la position passe en Attention.</summary>
    private static readonly TimeSpan OldPosition = TimeSpan.FromSeconds(60);

    private DispatcherTimer? _ageTimer;

    /// <summary>Onglet du panneau de droite : vrai pour « Amas », faux pour « Filtres ».</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltersTab))]
    private bool _isClusterTab;

    public bool IsFiltersTab => !IsClusterTab;

    [RelayCommand]
    private void ShowFiltersTab() => IsClusterTab = false;

    [RelayCommand]
    private void ShowClusterTab() => IsClusterTab = true;

    // ------------------------------------------------------------------ fiche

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

    // ------------------------------------------------------------------ cible

    /// <summary>Cible de la carte : trait pointillé depuis le joueur.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetLabel), nameof(IsSelectionTarget))]
    private PlanetMapTarget? _target;

    partial void OnTargetChanged(PlanetMapTarget? value) => _targetService.Target = value;

    /// <summary>L'overlay de guidage est affiché par-dessus le jeu.</summary>
    [ObservableProperty]
    private bool _isOverlayOpen;

    [RelayCommand]
    private void ToggleOverlay() => _overlay.Toggle();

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
            Target = new PlanetMapTarget($"{MineralName(c.Mineral)} · {CardTitle}", c.X, c.Y, c.Z, c, null);
        }
        else if (SelectedPlace is { } p)
        {
            Target = new PlanetMapTarget(p.Name, p.X, p.Y, p.Z, null, p);
        }
        OnPropertyChanged(nameof(IsSelectionTarget));
        OnPropertyChanged(nameof(TargetLabel));
    }

    /// <summary>Clic sur la carte : amas ou lieu sous la souris.</summary>
    public void OnMapItemClicked(object? item)
    {
        switch (item)
        {
            case PlanetMapMark mark:
                SelectedPlace = null;
                SelectedCluster = mark.Cluster;
                IsClusterTab = true;
                break;
            case PlanetMapPlace place:
                SelectedCluster = null;
                SelectedPlace = place;
                IsClusterTab = true;
                break;
        }
        UpdateSelection();
    }

    /// <summary>Remplit la fiche de l'amas ou du lieu choisi.</summary>
    private void UpdateSelection()
    {
        OnPropertyChanged(nameof(IsSelectionTarget));
        OnPropertyChanged(nameof(TargetLabel));
        OnPropertyChanged(nameof(HasPlace));
        ModelRows.Clear();
        var player = _position.Last;
        if (SelectedCluster is { } c)
        {
            var filter = BuildFilter();
            var n = filter.RocksOf(c);
            var other = ApplyRule ? c.Rocks : c.RocksWithRule;
            var name = MineralName(c.Mineral);
            CardCaption = $"{name} · {KindLabel(MiningTypeOf(c.Mineral))}";
            CardTitle = n == 1 ? "1 rocher prévu" : $"{n} rochers prévus";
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

            var sig = _summary.MineralInfos.FirstOrDefault(i => string.Equals(i.Key, c.Mineral, StringComparison.OrdinalIgnoreCase))?.Signature;
            SignatureValue = sig is { } s ? (n * s).ToString("N0", CultureInfo.CurrentCulture) : "—";
            SignatureDetail = sig is { } s2 ? $"{n} × {s2.ToString("N0", CultureInfo.CurrentCulture)}" : "Signature inconnue";

            double scuMin = 0, scuMax = 0;
            foreach (var g in filter.ModelsOf(c).GroupBy(i => i).OrderByDescending(g => g.Count()))
            {
                var model = _summary.Models.FirstOrDefault(m => m.Index == g.Key);
                if (model is null)
                {
                    continue;
                }
                var (min, max) = PlanetRockScu.Range(model.Size);
                scuMin += min * g.Count();
                scuMax += max * g.Count();
                var shortName = model.Name.Contains('_') ? model.Name[(model.Name.LastIndexOf('_') + 1)..] : model.Name;
                ModelRows.Add(new PlanetModelRow($"{g.Count()} ×", $"{model.Size.ToString("0.0", CultureInfo.CurrentCulture)} m", $"modèle {shortName}",
                    $"{FormatScu(min)}–{FormatScu(max)}"));
            }
            ScuValue = scuMax > 0 ? $"{FormatScu(scuMin)}–{FormatScu(scuMax)}" : "—";
            SlopeValue = $"{Math.Round(c.SlopeDeg):0}°";
            SlopeDetail = $"Altitude {Math.Round(c.Altitude).ToString("N0", CultureInfo.CurrentCulture)} m";
            OtherRuleText = ApplyRule
                ? $"Sans la règle de la roche nue : {Rocks(other)}."
                : $"Avec la règle de la roche nue : {Rocks(other)}.";
            FillPoint(c.X, c.Y, c.Z, c.Altitude, player);
            CoordinatesText = $"{name} · {CardTitle} · nyx1 {PositionText} km · lat {LatLonText}";
        }
        else if (SelectedPlace is { } p)
        {
            var alt = Math.Sqrt(p.X * p.X + p.Y * p.Y + p.Z * p.Z) - Radius;
            CardCaption = p.IsHub ? "Hub de la mobiGlas" : p.Kind.Length > 0 ? "Lieu caché" : "Lieu sans fiche";
            CardTitle = p.Name;
            FillPoint(p.X, p.Y, p.Z, alt, player);
            CoordinatesText = $"{p.Name} · nyx1 {PositionText} km · lat {LatLonText}";
        }
    }

    /// <summary>Cartes « Depuis vous », hub le plus proche et position d'un point.</summary>
    private void FillPoint(double x, double y, double z, double altitude, PlayerPosition? player)
    {
        if (player is null)
        {
            FromYouValue = "—";
            FromYouUnit = "";
            FromYouLabel = "Depuis vous";
            FromYouDetail = "Pas encore de position";
        }
        else
        {
            var d = PlanetMapGeo.Distance(player.X, player.Y, player.Z, x, y, z);
            var cap = PlanetMapGeo.Heading(player.X, player.Y, player.Z, x, y, z);
            (FromYouValue, FromYouUnit) = d >= 1000 ? ((d / 1000).ToString(d >= 100_000 ? "N0" : "N2", CultureInfo.CurrentCulture), "km")
                : (d.ToString("N0", CultureInfo.CurrentCulture), "m");
            FromYouLabel = $"Depuis vous · cap {Math.Round(cap) % 360:0}°";
            var dz = altitude - (player.DistanceToCenter - Radius);
            FromYouDetail = $"Dénivelé {(dz >= 0 ? "+" : "−")}{Math.Abs(Math.Round(dz)).ToString("N0", CultureInfo.CurrentCulture)} m";
        }
        var hub = PlanetMapGeo.Nearest(Places, x, y, z, p => p.IsHub);
        if (hub is null)
        {
            NearestHubName = "";
            NearestHubDistance = "";
        }
        else
        {
            var d = PlanetMapGeo.Distance(x, y, z, hub.X, hub.Y, hub.Z);
            // cap à suivre en partant du hub, pour rejoindre le point
            var cap = PlanetMapGeo.Heading(hub.X, hub.Y, hub.Z, x, y, z);
            NearestHubName = hub.Name;
            NearestHubDistance = $"{(d / 1000).ToString(d >= 100_000 ? "N0" : "N1", CultureInfo.CurrentCulture)} km · {Math.Round(cap) % 360:0}°";
        }
        PositionText = string.Join(" / ", new[] { x, y, z }.Select(v => Signed((v / 1000).ToString("0.0000", CultureInfo.CurrentCulture))));
        var (lat, lon) = PlanetMapView.ToLatLon(x, y, z);
        LatLonText = $"{Signed(lat.ToString("0.00", CultureInfo.CurrentCulture))}° / {Signed(lon.ToString("0.00", CultureInfo.CurrentCulture))}°";
    }

    private static string Signed(string text) => text.Replace('-', '−');

    private static string Rocks(int n) => n == 1 ? "1 rocher" : $"{n} rochers";

    /// <summary>Deux décimales sous 0,1 SCU : un cristal à miner à pied n'en donne que quelques centièmes.</summary>
    internal static string FormatScu(double v) => v.ToString(v < 0.1 ? "0.00" : v < 10 ? "0.0" : "0", CultureInfo.CurrentCulture);

    // ------------------------------------------------------------------ position du joueur

    [ObservableProperty]
    private PlayerPosition? _player;

    [ObservableProperty]
    private IReadOnlyList<PlayerPosition> _trail = [];

    [ObservableProperty]
    private bool _isListening;

    /// <summary>Lecture régulière de la position à l'écran.</summary>
    [ObservableProperty]
    private bool _isReadingScreen;

    /// <summary>Raison pour laquelle aucune position n'est lue à l'écran, ou vide.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScreenHint))]
    private string _screenHint = "";

    public bool HasScreenHint => ScreenHint.Length > 0;

    /// <summary>Déplacement, en mètres, à partir duquel une position lue à l'écran met à jour la fiche affichée.</summary>
    private const double SelectionStep = 10;

    /// <summary>Position avec laquelle la fiche a été remplie.</summary>
    private PlayerPosition? _selectionPlayer;

    /// <summary>Bandeau de position (en haut à gauche de la carte).</summary>
    [ObservableProperty]
    private string _positionBanner = "Pas encore de position";

    [ObservableProperty]
    private bool _isPositionOld;

    [ObservableProperty]
    private bool _hasPosition;

    /// <summary>Dernière copie refusée, affichée quelques secondes sous le bandeau.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPositionError))]
    private string _positionError = "";

    public bool HasPositionError => PositionError.Length > 0;

    private DateTime _errorUntil;

    private void InitPosition()
    {
        _position.PositionReceived += (_, _) => Dispatcher.UIThread.Post(OnPositionChanged);
        _position.CopyRejected += (_, reason) => Dispatcher.UIThread.Post(() => ShowPositionError(reason));
        _position.ListeningChanged += (_, _) => Dispatcher.UIThread.Post(() => IsListening = _position.IsListening);
        _ntp.StatusChanged += (_, _) => Dispatcher.UIThread.Post(UpdatePositionBanner);
        IsListening = _position.IsListening;
        _screenPosition.StateChanged += (_, _) => Dispatcher.UIThread.Post(UpdateScreenState);
        UpdateScreenState();
        OnPositionChanged();
        _ageTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => UpdatePositionBanner());
        _ageTimer.Start();
    }

    private void OnPositionChanged()
    {
        Player = _position.Last;
        Trail = _position.History.ToList();
        HasPosition = Player is not null;
        UpdatePositionBanner();
        // une lecture par seconde : la fiche n'est refaite que si le joueur a bougé
        if (Player is not { Source: PlayerPositionSource.Screen } p || _selectionPlayer is not { } last
            || PlanetMapGeo.Distance(p.X, p.Y, p.Z, last.X, last.Y, last.Z) >= SelectionStep)
        {
            _selectionPlayer = Player;
            UpdateSelection();
        }
    }

    private void UpdateScreenState()
    {
        IsReadingScreen = _screenPosition.IsEnabled;
        ScreenHint = _screenPosition.Status is ScreenReadStatus.GameNotFound or ScreenReadStatus.Unreadable
            ? PlanetOverlayState.ScreenHint(_screenPosition.Status)
            : "";
    }

    /// <summary>« Lecture écran » : lit régulièrement la position affichée par <c>r_DisplayInfo 1</c> ; le choix est gardé d'une session à l'autre.</summary>
    [RelayCommand]
    private Task ToggleScreenReadingAsync() => _screenPosition.SetEnabledAsync(!_screenPosition.IsEnabled);

    private void ShowPositionError(string reason)
    {
        PositionError = $"Copie refusée : {reason}";
        _errorUntil = DateTime.UtcNow.AddSeconds(8);
    }

    private void UpdatePositionBanner()
    {
        if (PositionError.Length > 0 && DateTime.UtcNow > _errorUntil)
        {
            PositionError = "";
        }
        var clock = _ntp.RoundTrip is { } rt && _ntp.IsSynchronized
            ? $"heure NTP ±{Math.Max(1, Math.Round(rt.TotalMilliseconds / 2)):0} ms"
            : "heure du PC, NTP indisponible";
        if (Player is not { } p)
        {
            IsPositionOld = false;
            PositionBanner = $"Pas encore de position · {clock}";
            return;
        }
        var age = _ntp.Correct(DateTime.UtcNow) - p.Utc;
        IsPositionOld = age > OldPosition;
        if (p.Source == PlayerPositionSource.Screen)
        {
            PositionBanner = $"Position lue à l'écran il y a {FormatDuration(age < TimeSpan.Zero ? TimeSpan.Zero : age)}";
            return;
        }
        PositionBanner = $"Position d'il y a {FormatDuration(age < TimeSpan.Zero ? TimeSpan.Zero : age)} · {clock}";
    }

    /// <summary>« Écoute /showlocation » : écoute du presse-papiers, sur clic seulement.</summary>
    [RelayCommand]
    private void ToggleListening()
    {
        if (_position.IsListening)
        {
            _position.StopListening();
        }
        else if (!_position.StartListening(out var error))
        {
            ShowPositionError(error ?? "écoute du presse-papiers impossible");
        }
        IsListening = _position.IsListening;
    }

    [RelayCommand]
    private void CenterOnMe()
    {
        if (Player is { } p)
        {
            CenterRequest = new PlanetMapCenterRequest(p.Latitude, p.Longitude, 0);
        }
    }

    // ------------------------------------------------------------------ recherche

    /// <summary>Texte de « Rechercher un lieu… ».</summary>
    [ObservableProperty]
    private string _searchText = "";

    /// <summary>Lieux dont le nom contient le texte cherché (hubs d'abord).</summary>
    public ObservableCollection<PlanetMapPlace> SearchResults { get; } = [];

    [ObservableProperty]
    private bool _isSearchOpen;

    partial void OnSearchTextChanged(string value)
    {
        SearchResults.Clear();
        var text = value.Trim();
        if (text.Length >= 2)
        {
            foreach (var place in Places.Where(p => p.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))
                         .OrderByDescending(p => p.IsHub)
                         .ThenBy(p => p.Name.StartsWith(text, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1)
                         .ThenBy(p => p.Name, StringComparer.CurrentCulture)
                         .Take(10))
            {
                SearchResults.Add(place);
            }
        }
        IsSearchOpen = SearchResults.Count > 0;
    }

    /// <summary>Lieu choisi dans la recherche : la carte se centre dessus et sa fiche s'ouvre.</summary>
    [ObservableProperty]
    private PlanetMapPlace? _searchedPlace;

    partial void OnSearchedPlaceChanged(PlanetMapPlace? value)
    {
        if (value is null)
        {
            return;
        }
        IsSearchOpen = false;
        SearchText = "";
        var (lat, lon) = PlanetMapView.ToLatLon(value.X, value.Y, value.Z);
        CenterRequest = new PlanetMapCenterRequest(lat, lon, 20_000);
        // un lieu caché ou sans fiche n'est dessiné que si sa couche est cochée
        if (!value.IsHub)
        {
            if (value.Kind.Length > 0)
            {
                ShowHiddenPlaces = true;
            }
            else
            {
                ShowNoSheetPlaces = true;
            }
        }
        OnMapItemClicked(value);
        SearchedPlace = null;
    }
}
