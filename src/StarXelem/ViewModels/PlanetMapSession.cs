using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using StarXelem.Data;
using StarXelem.Services.Mining;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Points;

namespace StarXelem.ViewModels;

/// <summary>Données communes aux blocs de l'écran « Carte de Nyx I » : résumé de la base, lieux, noms et types des minerais.</summary>
public sealed partial class PlanetMapSession : ObservableObject
{
    private readonly IPlanetMapStore _store;
    private readonly IMineralSignatureRepository _signatures;
    private readonly ILogger _logger;
    private Dictionary<string, string> _mineralNames = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, MiningKind> _miningKinds = new(StringComparer.OrdinalIgnoreCase);

    public PlanetMapSession(IPlanetMapStore store, IMineralSignatureRepository signatures, ILogger logger)
    {
        _store = store;
        _signatures = signatures;
        _logger = logger;
    }

    /// <summary>Résumé de la base de la carte.</summary>
    public PlanetMapSummary Summary { get; private set; } = PlanetMapSummary.Empty;

    /// <summary>Minerais de la version chargée, dans l'ordre du calcul ; vide tant que le p4k n'est pas lu.</summary>
    public IReadOnlyList<string> MineralKeys { get; set; } = [];

    /// <summary>Lieux de la planète (les hubs sont affichés).</summary>
    [ObservableProperty]
    private IReadOnlyList<PlanetMapPlace> _places = [];

    /// <summary>Points de l'utilisateur, affichés ou non.</summary>
    [ObservableProperty]
    private IReadOnlyList<PlanetUserPoint> _points = [];

    /// <summary>Rayon de la planète, en mètres.</summary>
    [ObservableProperty]
    private double _radius = 1_000_000;

    /// <summary>Relit le résumé de la base.</summary>
    public async Task RefreshSummaryAsync()
    {
        try
        {
            Summary = await _store.GetSummaryAsync();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Lecture de la base de la carte impossible");
            Summary = PlanetMapSummary.Empty;
        }
    }

    /// <summary>Nom du minerai dans le jeu, ou sa clé avec une majuscule s'il est inconnu.</summary>
    public string MineralName(string key) =>
        _mineralNames.TryGetValue(key, out var name) ? name : key.Length == 0 ? key : char.ToUpperInvariant(key[0]) + key[1..];

    /// <summary>Signature d'un rocher de ce minerai sur Nyx I, ou null si elle est inconnue.</summary>
    public int? SignatureOf(string key) => Summary.MineralInfos.FirstOrDefault(i => string.Equals(i.Key, key, StringComparison.OrdinalIgnoreCase))?.Signature;

    /// <summary>Clé, nom et type de minage des minerais connus (database.db).</summary>
    public async Task LoadMineralNamesAsync(CancellationToken cancellationToken)
    {
        try
        {
            var all = await _signatures.GetAllAsync(cancellationToken);
            _mineralNames = all.GroupBy(s => s.MineralKey, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().MineralName, StringComparer.OrdinalIgnoreCase);
            _miningKinds = all.GroupBy(s => s.MineralKey, StringComparer.OrdinalIgnoreCase)
                .Where(g => Enum.TryParse<MiningKind>(g.First().MiningType, out _))
                .ToDictionary(g => g.Key, g => Enum.Parse<MiningKind>(g.First().MiningType), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Noms des minerais indisponibles");
        }
    }

    /// <summary>Type de minage d'un minerai : celui de la base, sinon déduit de la signature de Nyx I.</summary>
    public MiningKind MiningKindOf(string key) =>
        _miningKinds.TryGetValue(key, out var kind)
            ? kind
            : SignatureOf(key) switch
            {
                PlanetRockSignatures.Fps => MiningKind.Fps,
                PlanetRockSignatures.GroundVehicle => MiningKind.GroundVehicle,
                _ => MiningKind.ShipOrSurface,
            };

    /// <summary>Le minerai donne des gemmes, à pied ou en véhicule : leur nombre dépend du minerai, pas de la taille du rocher, qui n'a donc pas de SCU.</summary>
    public bool IsGem(string key) => MiningKindOf(key) != MiningKind.ShipOrSurface;
}
