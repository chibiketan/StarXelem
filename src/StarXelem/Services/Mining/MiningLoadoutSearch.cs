using System.Diagnostics;
using System.Globalization;

namespace StarXelem.Services.Mining;

/// <summary>Critère de classement du meilleur loadout (décisions du 2026-12-08).</summary>
public enum MiningSearchCriterion
{
    /// <summary>Masse max brisable, la plus grande. Le temps à une masse donnée suit le même ordre : les deux ne dépendent que de P(1 − R).</summary>
    MaxMass,

    /// <summary>Puissance d'extraction des têtes actives, la plus grande, parmi les loadouts qui brisent le rocher.</summary>
    Extraction,

    /// <summary>Instabilité, la plus faible, parmi les loadouts qui brisent le rocher.</summary>
    Instability,
}

/// <summary>Gadget de la recherche.</summary>
public enum MiningSearchGadgetMode
{
    /// <summary>Celui du bloc Rocher, appliqué tel quel partout.</summary>
    Rock,

    /// <summary>Le meilleur : parmi les gadgets possédés pour « Mes vaisseaux », parmi tous pour les nouveaux loadouts.</summary>
    Best,

    /// <summary>Aucun gadget.</summary>
    None,
}

/// <summary>Demande de recherche du meilleur loadout.</summary>
/// <param name="Sample">Rocher et composition ; sa masse est la masse saisie, ou 1 kg sans masse.</param>
/// <param name="Mass">Masse saisie, ou null : sans masse, extraction et instabilité classent tous les loadouts.</param>
/// <param name="RockGadget">Gadget du bloc Rocher, appliqué en mode <see cref="MiningSearchGadgetMode.Rock"/>.</param>
/// <param name="ActiveModulesOn">Interrupteur des modules actifs du bloc Loadout.</param>
/// <param name="MaxOperators">Têtes actives au plus (une tête active = un opérateur).</param>
/// <param name="Models">Tous les modèles de vaisseau (pour rattacher les vaisseaux possédés).</param>
/// <param name="SelectedModelKeys">Modèles à essayer.</param>
public sealed record MiningSearchRequest(
    MiningRockSample Sample,
    float? Mass,
    MiningSearchCriterion Criterion,
    MiningSearchGadgetMode GadgetMode,
    MiningModifier? RockGadget,
    bool ActiveModulesOn,
    int MaxOperators,
    IReadOnlyList<MiningShipModel> Models,
    IReadOnlySet<string> SelectedModelKeys);

/// <summary>Tête active d'un loadout trouvé.</summary>
/// <param name="Modules">Module de chaque emplacement (null : emplacement vide), dans l'ordre des emplacements.</param>
public sealed record MiningSearchHead(MiningLaser Laser, float CraftFactor, IReadOnlyList<MiningModifier?> Modules)
{
    public bool IsCrafted => Math.Abs(CraftFactor - 1f) > 0.0001f;

    public MiningHeadSetup ToSetup(bool activeModulesOn) => new(Laser, Modules.OfType<MiningModifier>().ToList(), activeModulesOn, CraftFactor);
}

/// <summary>Pièce à acquérir : « Manque 2 Rieger-C3 ».</summary>
public sealed record MiningSearchMissing(string Name, int Count);

/// <summary>Loadout trouvé (ou loadout affiché, évalué pour comparaison).</summary>
/// <param name="Ship">Vaisseau possédé : celui de « Mes vaisseaux », ou la variante possédée d'un nouveau loadout. Null pour un modèle non possédé.</param>
/// <param name="Heads">Une entrée par port, dans l'ordre des têtes de l'écran ; null pour une tête inactive.</param>
/// <param name="Changes">« Mes vaisseaux » : changements à faire sur le vaisseau, avec la provenance des pièces.</param>
/// <param name="Missing">Nouveaux loadouts : pièces à acquérir.</param>
/// <param name="ShipMissing">Nouveaux loadouts : vaisseau non possédé.</param>
public sealed record MiningSearchLoadout(
    MiningShipModel Model,
    MiningOwnedShip? Ship,
    IReadOnlyList<MiningSearchHead?> Heads,
    MiningModifier? Gadget,
    MiningRockResult Result,
    float Extraction,
    IReadOnlyList<string> Changes,
    IReadOnlyList<MiningSearchMissing> Missing,
    bool ShipMissing)
{
    public int Operators => Heads.Count(head => head != null);

    /// <summary>Pièces à changer ou à acquérir, pour départager deux loadouts de même valeur.</summary>
    public int Pieces => Changes.Count + Missing.Sum(missing => missing.Count) + (ShipMissing ? 1 : 0);

    /// <summary>Têtes (tête, craft, modules) par port et gadget : deux loadouts de même signature sont identiques.</summary>
    public string Signature => string.Join('|', Heads.Select(head => head == null
                                   ? "-"
                                   : $"{MiningIds.Normalize(head.Laser.Id)}:{head.CraftFactor.ToString("0.0000", CultureInfo.InvariantCulture)}:"
                                     + string.Join(',', head.Modules.OfType<MiningModifier>().Select(module => MiningIds.Normalize(module.Id)).Order(StringComparer.Ordinal))))
                               + "|" + MiningIds.Normalize(Gadget?.Id);
}

/// <summary>Ligne de « Mes vaisseaux » : le meilleur loadout d'un vaisseau possédé, ou la raison de son absence.</summary>
public sealed record MiningSearchOwnedEntry(MiningOwnedShip Ship, MiningShipModel Model, MiningSearchLoadout? Best, string? Status);

/// <param name="Combinations">Combinaisons de têtes et de modules évaluées.</param>
public sealed record MiningSearchResult(IReadOnlyList<MiningSearchOwnedEntry> Owned, IReadOnlyList<MiningSearchLoadout> New, long Combinations, TimeSpan Elapsed);

/// <summary>
/// Recherche du meilleur loadout pour un rocher (étape 5 de l'écran Minage) : sans dépendance à l'interface, annulable.
/// </summary>
/// <remarks>
/// <para>
/// Tous les modificateurs utiles (puissance, extraction, résistance, instabilité) sont des facteurs : P = Σ puissance des têtes actives,
/// R = R₀ × Π facteurs de résistance (têtes, modules, gadget), I = I₀ × Π facteurs d'instabilité. Masse max = P(1 − R) ÷ atténuation.
/// </para>
/// <para>
/// Pour chaque port, les options sont une tête et un ensemble de modules utiles au critère (un module qui n'améliore aucune des grandeurs du critère
/// n'est pas proposé). Les combinaisons sont parcourues en profondeur avec élagage : une branche dont la borne optimiste ne peut pas atteindre le
/// meilleur résultat (ou le 25ᵉ, pour les nouveaux loadouts) est abandonnée. Pour les nouveaux loadouts, pièces illimitées, les têtes et modules
/// dominés (non possédés) et les options dominées d'un port sont écartés, et les ports identiques ne sont parcourus qu'une fois par ordre de leurs
/// options. Pour « Mes vaisseaux », le stock (pièces montées sur le vaisseau et hors vaisseau) limite les pièces, et les ex æquo sont départagés par
/// le nombre de changements.
/// </para>
/// </remarks>
public static class MiningLoadoutSearch
{
    /// <summary>Nouveaux loadouts calculés : 5 affichés, puis les 25 avec « Afficher plus ».</summary>
    public const int NewLoadoutLimit = 25;

    public static MiningSearchResult Run(MiningCatalog catalog, MiningPlayerData player, MiningSearchRequest request, CancellationToken token)
    {
        var watch = Stopwatch.StartNew();
        var engine = new Engine(catalog, player, request, token);

        var owned = new List<MiningSearchOwnedEntry>();
        foreach (var ship in player.Ships)
        {
            token.ThrowIfCancellationRequested();
            var model = engine.ModelOf(ship);
            if (model == null || !request.SelectedModelKeys.Contains(model.Key))
            {
                continue;
            }
            if (ship.IsLoadoutPending)
            {
                owned.Add(new MiningSearchOwnedEntry(ship, model, null, "Loadout en cours de lecture"));
            }
            else if (ship.LoadoutError || ship.Heads == null)
            {
                owned.Add(new MiningSearchOwnedEntry(ship, model, null, "Loadout illisible"));
            }
            else
            {
                var best = engine.BestOwned(ship, model);
                owned.Add(new MiningSearchOwnedEntry(ship, model, best,
                    best == null ? NoLoadoutStatus(request) : null));
            }
        }
        var sortedOwned = owned
            .OrderBy(entry => entry.Best == null ? 1 : 0)
            .ThenBy(entry => entry.Best, Comparer<MiningSearchLoadout?>.Create((a, b) => a == null || b == null ? 0 : Compare(a, b, request)))
            .ToList();

        var news = engine.NewLoadouts();
        return new MiningSearchResult(sortedOwned, news, engine.Combinations, watch.Elapsed);
    }

    // Pour la masse max, un loadout qui ne brise pas le rocher à la masse saisie reste classé : seul celui qui ne le brise à aucune masse est écarté
    private static string NoLoadoutStatus(MiningSearchRequest request) =>
        request is { Criterion: not MiningSearchCriterion.MaxMass, Mass: { } mass }
            ? $"Aucun loadout ne brise ce rocher à {mass.ToString("N0", CultureInfo.GetCultureInfo("fr-FR"))} kg"
            : "Aucun loadout ne brise ce rocher";

    /// <summary>Évalue un loadout donné (le loadout affiché) avec les mêmes règles que la recherche.</summary>
    public static MiningSearchLoadout Evaluate(MiningShipModel model, MiningOwnedShip? ship, IReadOnlyList<MiningSearchHead?> heads, MiningModifier? gadget,
        MiningSearchRequest request)
    {
        var setups = heads.OfType<MiningSearchHead>().Select(head => head.ToSetup(request.ActiveModulesOn)).ToList();
        var result = MiningCalculator.Compute(request.Sample, setups, gadget);
        return new MiningSearchLoadout(model, ship, heads, gadget, result, setups.Sum(MiningCalculator.ExtractionPower), [], [], false);
    }

    /// <summary>Valeur du critère, la plus grande étant la meilleure (instabilité changée de signe).</summary>
    public static float Score(MiningSearchLoadout loadout, MiningSearchCriterion criterion) => criterion switch
    {
        MiningSearchCriterion.Extraction => loadout.Extraction,
        MiningSearchCriterion.Instability => -loadout.Result.Instability,
        _ => loadout.Result.MaxMass,
    };

    /// <summary>Le meilleur en premier : critère, puis moins de pièces à changer ou à acquérir, moins d'opérateurs, puis l'autre critère.</summary>
    public static int Compare(MiningSearchLoadout a, MiningSearchLoadout b, MiningSearchRequest request)
    {
        // Un loadout qui ne brise pas le rocher passe après, pour l'extraction et l'instabilité
        if (request.Criterion != MiningSearchCriterion.MaxMass && request.Mass != null && a.Result.IsBreakable != b.Result.IsBreakable)
        {
            return a.Result.IsBreakable ? -1 : 1;
        }
        var score = CompareValues(Score(b, request.Criterion), Score(a, request.Criterion));
        if (score != 0)
        {
            return score;
        }
        var pieces = a.Pieces.CompareTo(b.Pieces);
        if (pieces != 0)
        {
            return pieces;
        }
        var operators = a.Operators.CompareTo(b.Operators);
        if (operators != 0)
        {
            return operators;
        }
        return request.Criterion == MiningSearchCriterion.MaxMass
            ? CompareValues(a.Result.Instability, b.Result.Instability)
            : CompareValues(b.Result.MaxMass, a.Result.MaxMass);
    }

    /// <summary>Comparaison avec une tolérance relative : les arrondis des produits de facteurs ne départagent pas deux loadouts.</summary>
    private static int CompareValues(float a, float b) => Engine.Close(a, b) ? 0 : a.CompareTo(b);

    /// <summary>Facteurs multiplicatifs des statistiques utiles à la recherche.</summary>
    private readonly record struct Factors(float Power, float Extraction, float Resistance, float Instability)
    {
        public static readonly Factors One = new(1f, 1f, 1f, 1f);

        public static Factors Of(IEnumerable<MiningStatModifier> modifiers)
        {
            float power = 1f, extraction = 1f, resistance = 1f, instability = 1f;
            foreach (var modifier in modifiers)
            {
                if (!modifier.IsMultiplicative)
                {
                    continue;
                }
                switch (modifier.Stat)
                {
                    case MiningStat.FracturePower:
                        power *= modifier.Value;
                        break;
                    case MiningStat.ExtractionPower:
                        extraction *= modifier.Value;
                        break;
                    case MiningStat.Resistance:
                        resistance *= modifier.Value;
                        break;
                    case MiningStat.Instability:
                        instability *= modifier.Value;
                        break;
                }
            }
            return new Factors(power, extraction, resistance, instability);
        }
    }

    /// <summary>Tête utilisable : du catalogue, possédée hors vaisseau, ou montée sur un port du vaisseau.</summary>
    /// <param name="Key">Clé du stock : « mounted:j » (pièce montée sur le port j), sinon « laser:id:craft ».</param>
    /// <param name="MountedPort">Port où la tête est montée (« Mes vaisseaux »), null sinon.</param>
    private sealed record LaserPiece(MiningLaser Laser, float Craft, string Key, int? MountedPort)
    {
        public string Name => Math.Abs(Craft - 1f) > 0.0001f ? $"{Laser.Name} (craft {Engine.Factor(Craft)})" : Laser.Name;
    }

    /// <summary>Option d'un port : tête inactive, ou une tête et ses modules utiles.</summary>
    private sealed class Option
    {
        public static readonly Option Inactive = new() { Laser = null, Modules = [], Keys = [] };

        public required LaserPiece? Laser { get; init; }
        public required MiningModifier[] Modules { get; init; }
        public required string[] Keys { get; init; }
        public float Power { get; init; }
        public float Extraction { get; init; }
        public float Resistance { get; init; } = 1f;
        public float Instability { get; init; } = 1f;

        /// <summary>Pièces de cette tête hors du stock (nouveaux loadouts), pour l'élagage des options dominées.</summary>
        public int Unowned { get; init; }

        public float Order { get; init; }
        public bool IsActive => Laser != null;
        public int Pieces => Keys.Length;
    }

    /// <summary>Gadget essayé, avec ses facteurs.</summary>
    private sealed record GadgetOption(MiningModifier? Gadget, float Resistance, float Instability, bool Owned);

    /// <summary>Combinaison retenue : option choisie à chaque position du parcours, et gadget.</summary>
    private sealed record Leaf(int[] Chosen, int Gadget, float Score, float Secondary, int Operators, int Missing);

    /// <summary>Stock du joueur : nombre de pièces par clé, et noms des pièces.</summary>
    private sealed class Stock
    {
        public Dictionary<string, int> Counts { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> Names { get; } = new(StringComparer.Ordinal);

        public void Add(string key, string name, int count)
        {
            Counts[key] = Counts.GetValueOrDefault(key) + count;
            Names.TryAdd(key, name);
        }

        public int Count(string key) => Counts.GetValueOrDefault(key);
    }

    private sealed class Engine
    {
        private const float RelativeTolerance = 1e-5f;
        private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

        private readonly MiningCatalog _catalog;
        private readonly MiningPlayerData _player;
        private readonly MiningSearchRequest _request;
        private readonly CancellationToken _token;
        private readonly float _baseResistance;
        private readonly float _baseInstability;
        private readonly float _decay;

        public Engine(MiningCatalog catalog, MiningPlayerData player, MiningSearchRequest request, CancellationToken token)
        {
            _catalog = catalog;
            _player = player;
            _request = request;
            _token = token;
            _baseResistance = MiningCalculator.BaseResistance(request.Sample);
            _baseInstability = MiningCalculator.BaseInstability(request.Sample, out _);
            _decay = request.Sample.Rock.Globals.DecayPerMass;
        }

        public long Combinations { get; set; }

        private MiningSearchCriterion Criterion => _request.Criterion;
        private bool UsesExtraction => Criterion == MiningSearchCriterion.Extraction;
        private bool UsesInstability => Criterion != MiningSearchCriterion.Extraction;

        // Tolérance purement relative : sans masse saisie, l'instabilité est calculée pour 1 kg et ses valeurs sont minuscules
        // (l'infini, valeur des branches qui ne brisent pas le rocher, n'est proche que de lui-même).
        public static bool Close(float a, float b) =>
            a == b || float.IsFinite(a) && float.IsFinite(b) && Math.Abs(a - b) <= RelativeTolerance * Math.Max(Math.Abs(a), Math.Abs(b));

        private static bool AtLeast(float a, float b) => a >= b || Close(a, b);

        private static bool AtMost(float a, float b) => a <= b || Close(a, b);

        public static string Factor(float value) => "×" + value.ToString("0.00", French);

        public MiningShipModel? ModelOf(MiningOwnedShip ship)
        {
            var guid = ship.Ports.FirstOrDefault()?.ShipGuid;
            return _request.Models.FirstOrDefault(model => model.Contains(guid));
        }

        // ---------- Critère ----------

        /// <summary>Le module améliore au moins une grandeur du critère (ou du critère de départage).</summary>
        private bool Improves(Factors f) =>
            f.Power > 1f && !Close(f.Power, 1f)
            || f.Resistance < 1f && !Close(f.Resistance, 1f)
            || UsesExtraction && f.Extraction > 1f && !Close(f.Extraction, 1f)
            || UsesInstability && f.Instability < 1f && !Close(f.Instability, 1f);

        /// <summary>Sans effet sur les grandeurs du critère : un tel module monté peut rester où il est.</summary>
        private bool IsNeutral(Factors f) =>
            Close(f.Power, 1f) && Close(f.Resistance, 1f) && (!UsesExtraction || Close(f.Extraction, 1f)) && (!UsesInstability || Close(f.Instability, 1f));

        /// <summary><paramref name="a"/> au moins aussi bon que <paramref name="b"/> sur toutes les grandeurs du critère.</summary>
        private bool Dominates(Factors a, Factors b) =>
            AtLeast(a.Power, b.Power) && AtMost(a.Resistance, b.Resistance)
            && (!UsesExtraction || AtLeast(a.Extraction, b.Extraction))
            && (!UsesInstability || AtMost(a.Instability, b.Instability));

        private bool StrictlyBetter(Factors a, Factors b) =>
            !Close(a.Power, b.Power) || !Close(a.Resistance, b.Resistance)
            || UsesExtraction && !Close(a.Extraction, b.Extraction)
            || UsesInstability && !Close(a.Instability, b.Instability);

        /// <summary>Facteurs d'un module tel qu'il compte : un module actif est sans effet quand les modules actifs sont coupés.</summary>
        private Factors ModuleFactors(MiningModifier module) =>
            module.IsActive && !_request.ActiveModulesOn ? Factors.One : Factors.Of(module.Modifiers);

        private static Factors LaserFactors(LaserPiece piece)
        {
            var f = Factors.Of(piece.Laser.Modifiers);
            return f with { Power = piece.Laser.FracturePower * piece.Craft, Extraction = piece.Laser.ExtractionPower * piece.Craft };
        }

        private static bool Fits(MiningShipPort port, MiningLaser laser) => port.Accepts(laser) || MiningIds.Same(laser.Id, port.DefaultLaserId);

        private static string LaserKey(MiningLaser laser, float craft) =>
            $"laser:{MiningIds.Normalize(laser.Id)}:{craft.ToString("0.0000", CultureInfo.InvariantCulture)}";

        private static string ModuleKey(MiningModifier module) => $"module:{MiningIds.Normalize(module.Id)}";

        private static string GadgetKey(MiningModifier gadget) => $"gadget:{MiningIds.Normalize(gadget.Id)}";

        private static string HeadName(int port) => $"tête {port + 1}";

        // ---------- Options ----------

        /// <summary>Ensembles de modules (sans ordre) d'au plus <paramref name="slots"/> modules : un module actif identique ne compte qu'une fois par tête, sauf les Surge.</summary>
        private static IEnumerable<MiningModifier[]> ModuleSets(IReadOnlyList<MiningModifier> candidates, int slots, Func<MiningModifier, int> limit)
        {
            var current = new List<MiningModifier>(slots);

            IEnumerable<MiningModifier[]> Recurse(int start)
            {
                yield return current.ToArray();
                if (current.Count >= slots)
                {
                    yield break;
                }
                for (var i = start; i < candidates.Count; i++)
                {
                    var module = candidates[i];
                    var already = current.Count(m => ReferenceEquals(m, module));
                    var max = module.IsActive && !MiningCalculator.IsStackingActive(module) ? Math.Min(1, limit(module)) : limit(module);
                    if (already >= max)
                    {
                        continue;
                    }
                    current.Add(module);
                    foreach (var set in Recurse(i))
                    {
                        yield return set;
                    }
                    current.RemoveAt(current.Count - 1);
                }
            }

            return Recurse(0);
        }

        private Option MakeOption(LaserPiece piece, MiningModifier[] modules, Stock stock, bool countUnowned)
        {
            var setup = new MiningHeadSetup(piece.Laser, modules, _request.ActiveModulesOn, piece.Craft);
            var power = MiningCalculator.FracturePower(setup);
            var extraction = MiningCalculator.ExtractionPower(setup);
            var f = Factors.Of(piece.Laser.Modifiers.Concat(MiningCalculator.EffectiveModules(setup).SelectMany(module => module.Modifiers)));
            var keys = new string[modules.Length + 1];
            keys[0] = piece.Key;
            for (var i = 0; i < modules.Length; i++)
            {
                keys[i + 1] = ModuleKey(modules[i]);
            }
            var unowned = countUnowned ? keys.GroupBy(key => key).Sum(group => Math.Max(0, group.Count() - stock.Count(group.Key))) : 0;
            return new Option
            {
                Laser = piece,
                Modules = modules,
                Keys = keys,
                Power = power,
                Extraction = extraction,
                Resistance = f.Resistance,
                Instability = f.Instability,
                Unowned = unowned,
                Order = OrderOf(power, extraction, f.Resistance, f.Instability),
            };
        }

        /// <summary>Clé de tri des options, croissante avec chaque grandeur utile (une option dominante n'est jamais classée après).</summary>
        private float OrderOf(float power, float extraction, float resistance, float instability) => Criterion switch
        {
            MiningSearchCriterion.Extraction => extraction,
            MiningSearchCriterion.Instability => -instability,
            _ => power * (1f - Math.Clamp(_baseResistance * resistance, 0f, 1f)),
        };

        private List<Option> BuildOptions(MiningShipPort port, IEnumerable<LaserPiece> lasers, IReadOnlyList<MiningModifier> modules, Stock stock,
            Func<MiningModifier, int> limit, bool countUnowned)
        {
            var options = new List<Option> { Option.Inactive };
            foreach (var piece in lasers.Where(piece => Fits(port, piece.Laser)))
            {
                var candidates = modules.Where(module => module.Size == piece.Laser.ModuleSlotSize).ToList();
                foreach (var set in ModuleSets(candidates, piece.Laser.ModuleSlots, limit))
                {
                    options.Add(MakeOption(piece, set, stock, countUnowned));
                }
            }
            return options;
        }

        /// <summary>Écarte les options d'un port dominées par une autre : au moins aussi bonne partout, pas plus de pièces hors stock ni de pièces.</summary>
        private List<Option> KeepUndominated(List<Option> options)
        {
            var sorted = options.Where(option => option.IsActive).OrderByDescending(option => option.Order).ThenBy(option => option.Pieces).ToList();
            var kept = new List<Option>();
            foreach (var option in sorted)
            {
                var dominated = kept.Any(other =>
                    AtLeast(other.Power, option.Power) && AtMost(other.Resistance, option.Resistance)
                    && (!UsesExtraction || AtLeast(other.Extraction, option.Extraction))
                    && (!UsesInstability || AtMost(other.Instability, option.Instability))
                    && other.Unowned <= option.Unowned && other.Pieces <= option.Pieces);
                if (!dominated)
                {
                    kept.Add(option);
                }
            }
            return [Option.Inactive, .. kept];
        }

        /// <summary>Gadgets essayés selon le mode : celui du rocher, aucun, ou le meilleur (possédés seulement, ou tous).</summary>
        private GadgetOption[] Gadgets(Stock stock, bool ownedOnly)
        {
            GadgetOption Make(MiningModifier? gadget)
            {
                var f = gadget != null ? Factors.Of(gadget.Modifiers) : Factors.One;
                return new GadgetOption(gadget, f.Resistance, f.Instability, gadget == null || stock.Count(GadgetKey(gadget)) > 0);
            }

            return _request.GadgetMode switch
            {
                MiningSearchGadgetMode.Rock => [Make(_request.RockGadget) with { Owned = true }],
                MiningSearchGadgetMode.None => [Make(null)],
                _ => new[] { Make(null) }
                    .Concat(_catalog.Gadgets
                        .Where(gadget => stock.Count(GadgetKey(gadget)) > 0 || !ownedOnly && MiningCatalogFilter.IsListed(gadget))
                        .Select(Make))
                    .ToArray(),
            };
        }

        /// <summary>Pièces possédées hors vaisseau : têtes, modules et gadgets.</summary>
        private (Stock Stock, List<LaserPiece> Lasers) FreeStock()
        {
            var stock = new Stock();
            var lasers = new List<LaserPiece>();
            foreach (var item in _player.Items)
            {
                if (item.Laser is { } laser)
                {
                    var key = LaserKey(laser, item.CraftedPowerFactor);
                    if (!stock.Counts.ContainsKey(key))
                    {
                        lasers.Add(new LaserPiece(laser, item.CraftedPowerFactor, key, null));
                    }
                    stock.Add(key, lasers.First(piece => piece.Key == key).Name, item.Count);
                }
                else if (item.Modifier is { IsGadget: true } gadget)
                {
                    stock.Add(GadgetKey(gadget), gadget.Name, item.Count);
                }
                else if (item.Modifier is { } module)
                {
                    stock.Add(ModuleKey(module), module.Name, item.Count);
                }
            }
            return (stock, lasers);
        }

        /// <summary>Lieu d'une pièce possédée hors vaisseau (premier lot trouvé).</summary>
        private string LocationOf(Func<MiningOwnedItem, bool> match) =>
            _player.Items.FirstOrDefault(match)?.Location?.Name is { Length: > 0 } name ? name : "lieu inconnu";

        // ---------- Mes vaisseaux ----------

        /// <summary>Meilleur loadout d'un vaisseau possédé avec ses pièces et celles hors vaisseau ; à valeur égale, le moins de changements.</summary>
        public MiningSearchLoadout? BestOwned(MiningOwnedShip ship, MiningShipModel model)
        {
            var ports = MiningShipModel.OrderPorts(ship.Ports);
            var (stock, freeLasers) = FreeStock();

            // Pièces montées : la tête de chaque port (pièce unique) et ses modules, qui rejoignent le stock du vaisseau
            var mounted = new (LaserPiece? Piece, List<MiningModifier> Modules)[ports.Count];
            for (var j = 0; j < ports.Count; j++)
            {
                mounted[j] = (null, []);
            }
            foreach (var head in ship.Heads ?? [])
            {
                var j = IndexOfPort(ports, head.Port);
                if (j < 0)
                {
                    continue;
                }
                var piece = head.Laser != null ? new LaserPiece(head.Laser, head.CraftedPowerFactor, $"mounted:{j}", j) : null;
                mounted[j] = (piece, head.Modules.ToList());
                if (piece != null)
                {
                    stock.Add(piece.Key, piece.Name, 1);
                }
                foreach (var module in head.Modules)
                {
                    stock.Add(ModuleKey(module), module.Name, 1);
                }
            }

            var lasers = mounted.Select(m => m.Piece).OfType<LaserPiece>().Concat(freeLasers).ToList();
            var modules = UsefulModules(_player.Items.Select(item => item.Modifier).Concat(mounted.SelectMany(m => m.Modules)), stock, pruneUnowned: false);
            var options = ports.Select(port => BuildOptions(port, lasers, modules, stock, module => stock.Count(ModuleKey(module)), countUnowned: false)).ToList();

            var explorer = new Explorer(this, ports, options, Gadgets(stock, ownedOnly: true), stock, enforceStock: true, topCount: 0, shipMissing: 0);
            explorer.Run();
            if (explorer.Leaves.Count == 0)
            {
                return null;
            }

            // Ex æquo : chaque répartition sur des ports identiques est essayée, et la moins coûteuse en changements est retenue
            MiningSearchLoadout? best = null;
            foreach (var leaf in explorer.Leaves)
            {
                foreach (var byPort in explorer.Assignments(leaf, permuteIdentical: true))
                {
                    var (heads, changes) = OwnedLayout(ports, mounted, byPort);
                    var candidate = Build(model, ship, heads, explorer.GadgetOf(leaf), changes, [], false);
                    if (best == null || Compare(candidate, best, _request) < 0)
                    {
                        best = candidate;
                    }
                }
            }
            return best;
        }

        private static int IndexOfPort(IReadOnlyList<MiningShipPort> ports, MiningShipPort? port)
        {
            if (port == null)
            {
                return -1;
            }
            for (var j = 0; j < ports.Count; j++)
            {
                if (ports[j].MountPortPath == port.MountPortPath && ports[j].PortName == port.PortName)
                {
                    return j;
                }
            }
            return -1;
        }

        /// <summary>
        /// Place les pièces d'une solution sur le vaisseau et décrit les changements : têtes déplacées ou prises hors vaisseau, modules ajoutés (pris
        /// sur une autre tête du vaisseau, sinon hors vaisseau), modules retirés. Un module sans effet sur le critère reste où il est tant que sa place
        /// n'est pas demandée.
        /// </summary>
        private (MiningSearchHead?[] Heads, List<string> Changes) OwnedLayout(IReadOnlyList<MiningShipPort> ports,
            (LaserPiece? Piece, List<MiningModifier> Modules)[] mounted, Option?[] byPort)
        {
            var changes = new List<string>();
            var heads = new MiningSearchHead?[ports.Count];
            var usedPieces = byPort.Where(option => option?.Laser?.MountedPort != null).Select(option => option!.Laser!.MountedPort!.Value).ToHashSet();

            // Modules disponibles sur le vaisseau : ceux des têtes non utilisées, puis ceux retirés des têtes utilisées
            var shipSupply = new List<(MiningModifier Module, int FromPort, int? SlotOwner, int Slot)>();
            for (var k = 0; k < mounted.Length; k++)
            {
                if (!usedPieces.Contains(k))
                {
                    shipSupply.AddRange(mounted[k].Modules.Select(module => (module, k, (int?)null, -1)));
                }
            }
            var freeModules = _player.Items
                .Where(item => item.Modifier is { IsGadget: false })
                .GroupBy(item => ModuleKey(item.Modifier!))
                .ToDictionary(group => group.Key, group => group.Sum(item => item.Count));

            var slotsByPort = new MiningModifier?[ports.Count][];
            var toRemove = new bool[ports.Count][];
            var replaced = new bool[ports.Count][];
            var needs = new List<MiningModifier>[ports.Count];

            for (var j = 0; j < ports.Count; j++)
            {
                if (byPort[j] is not { Laser: { } piece } option)
                {
                    continue;
                }
                if (piece.MountedPort != j)
                {
                    changes.Add(piece.MountedPort is { } from
                        ? $"{piece.Name} de la {HeadName(from)} en {HeadName(j)}"
                        : $"{piece.Name} ({LocationOf(item => item.Laser != null && LaserKey(item.Laser, item.CraftedPowerFactor) == piece.Key)}) en {HeadName(j)}");
                }

                var slots = new MiningModifier?[piece.Laser.ModuleSlots];
                if (piece.MountedPort is { } origin)
                {
                    for (var i = 0; i < slots.Length && i < mounted[origin].Modules.Count; i++)
                    {
                        slots[i] = mounted[origin].Modules[i];
                    }
                }
                var need = option.Modules.ToList();
                var kept = new bool[slots.Length];
                for (var i = 0; i < slots.Length; i++)
                {
                    if (slots[i] is { } current && need.FirstOrDefault(module => MiningIds.Same(module.Id, current.Id)) is { } match)
                    {
                        need.Remove(match);
                        kept[i] = true;
                    }
                }
                toRemove[j] = new bool[slots.Length];
                for (var i = 0; i < slots.Length; i++)
                {
                    if (!kept[i] && slots[i] is { } current && !IsNeutral(ModuleFactors(current)))
                    {
                        toRemove[j][i] = true;
                        shipSupply.Add((current, piece.MountedPort ?? j, j, i));
                    }
                }
                replaced[j] = new bool[slots.Length];
                slotsByPort[j] = slots;
                needs[j] = need;
                // Les modules conservés ne bougent pas : les emplacements libres ou à libérer reçoivent les modules demandés
                for (var i = 0; i < slots.Length; i++)
                {
                    if (kept[i])
                    {
                        replaced[j][i] = true;
                    }
                }
            }

            var consumed = new HashSet<(int, int)>();
            for (var j = 0; j < ports.Count; j++)
            {
                if (needs[j] is not { } need)
                {
                    continue;
                }
                var slots = slotsByPort[j];
                foreach (var module in need)
                {
                    // Emplacement : un module à retirer, sinon un emplacement vide, sinon un module sans effet
                    var slot = Enumerable.Range(0, slots.Length).Where(i => !replaced[j][i]).OrderBy(i => toRemove[j][i] ? 0 : slots[i] == null ? 1 : 2)
                        .DefaultIfEmpty(-1).First();
                    if (slot < 0)
                    {
                        break;
                    }
                    // Provenance : un module retiré ou inutilisé sur le vaisseau, sinon hors vaisseau
                    var source = shipSupply.FindIndex(entry => MiningIds.Same(entry.Module.Id, module.Id)
                                                               && (entry.SlotOwner == null || !consumed.Contains((entry.SlotOwner.Value, entry.Slot)))
                                                               && !(entry.SlotOwner == j && entry.Slot == slot));
                    if (source >= 0)
                    {
                        var entry = shipSupply[source];
                        shipSupply.RemoveAt(source);
                        if (entry.SlotOwner is { } owner)
                        {
                            consumed.Add((owner, entry.Slot));
                        }
                        changes.Add($"{module.Name} de la {HeadName(entry.FromPort)} en {HeadName(j)}");
                    }
                    else
                    {
                        var key = ModuleKey(module);
                        freeModules[key] = freeModules.GetValueOrDefault(key) - 1;
                        changes.Add($"{module.Name} ({LocationOf(item => item.Modifier is { IsGadget: false } m && MiningIds.Same(m.Id, module.Id))}) en {HeadName(j)}");
                    }
                    if (toRemove[j][slot])
                    {
                        // Remplacé : le retrait est compris dans l'échange
                        consumed.Add((j, slot));
                    }
                    slots[slot] = module;
                    replaced[j][slot] = true;
                }
            }

            for (var j = 0; j < ports.Count; j++)
            {
                if (byPort[j] is not { Laser: { } piece })
                {
                    continue;
                }
                var slots = slotsByPort[j];
                for (var i = 0; i < slots.Length; i++)
                {
                    if (toRemove[j][i] && !replaced[j][i])
                    {
                        if (!consumed.Contains((j, i)))
                        {
                            changes.Add($"{slots[i]!.Name} retiré de la {HeadName(j)}");
                        }
                        slots[i] = null;
                    }
                }
                heads[j] = new MiningSearchHead(piece.Laser, piece.Craft, slots);
            }
            return (heads, changes);
        }

        /// <summary>
        /// Modules utiles au critère. Pour les pièces illimitées (<paramref name="pruneUnowned"/>), un module non possédé dominé par un module
        /// passif ou empilable (Surge) n'est pas essayé : il ne ferait jamais mieux.
        /// </summary>
        private List<MiningModifier> UsefulModules(IEnumerable<MiningModifier?> modules, Stock stock, bool pruneUnowned)
        {
            var useful = modules
                .OfType<MiningModifier>()
                .Where(module => !module.IsGadget && Improves(ModuleFactors(module)))
                .DistinctBy(module => MiningIds.Normalize(module.Id))
                .ToList();
            if (!pruneUnowned)
            {
                return useful;
            }
            return useful
                .Where(module => stock.Count(ModuleKey(module)) > 0 || !useful.Any(other =>
                    !ReferenceEquals(other, module)
                    && (!other.IsActive || MiningCalculator.IsStackingActive(other))
                    && Dominates(ModuleFactors(other), ModuleFactors(module))
                    && (StrictlyBetter(ModuleFactors(other), ModuleFactors(module)) || string.CompareOrdinal(other.Id, module.Id) < 0)))
                .ToList();
        }

        // ---------- Nouveaux loadouts ----------

        /// <summary>
        /// Meilleures combinaisons du p4k avec au moins une pièce à acquérir ou un vaisseau non possédé. Un modèle possédé est cherché depuis chaque
        /// vaisseau possédé de ce modèle (ses pièces montées comptent comme possédées), sinon depuis le modèle seul.
        /// </summary>
        public IReadOnlyList<MiningSearchLoadout> NewLoadouts()
        {
            var found = new List<MiningSearchLoadout>();
            foreach (var model in _request.Models.Where(model => _request.SelectedModelKeys.Contains(model.Key)))
            {
                _token.ThrowIfCancellationRequested();
                var ships = _player.Ships.Where(ship => !ship.IsLoadoutPending && !ship.LoadoutError && ship.Heads != null && ModelOf(ship) == model).ToList();
                if (ships.Count == 0)
                {
                    found.AddRange(NewLoadoutsFrom(model, null));
                }
                foreach (var ship in ships)
                {
                    found.AddRange(NewLoadoutsFrom(model, ship));
                }
            }

            // Même loadout depuis deux vaisseaux du même modèle : celui qui demande le moins d'achats
            return found
                .GroupBy(loadout => $"{loadout.Model.Key}#{loadout.Signature}")
                .Select(group => group.OrderBy(loadout => loadout.Pieces).First())
                .OrderBy(loadout => loadout, Comparer<MiningSearchLoadout>.Create((a, b) => Compare(a, b, _request)))
                .Take(NewLoadoutLimit)
                .ToList();
        }

        private IEnumerable<MiningSearchLoadout> NewLoadoutsFrom(MiningShipModel model, MiningOwnedShip? ship)
        {
            var ports = ship != null ? MiningShipModel.OrderPorts(ship.Ports) : model.Ports;
            var (stock, freeLasers) = FreeStock();
            var ownedLasers = freeLasers.ToList();
            foreach (var head in ship?.Heads ?? [])
            {
                if (head.Laser == null)
                {
                    continue;
                }
                var key = LaserKey(head.Laser, head.CraftedPowerFactor);
                if (stock.Count(key) == 0)
                {
                    ownedLasers.Add(new LaserPiece(head.Laser, head.CraftedPowerFactor, key, null));
                }
                stock.Add(key, ownedLasers.First(piece => piece.Key == key).Name, 1);
                foreach (var module in head.Modules)
                {
                    stock.Add(ModuleKey(module), module.Name, 1);
                }
            }

            var catalogLasers = _catalog.Lasers
                .Select(laser => new LaserPiece(laser, 1f, LaserKey(laser, 1f), null))
                .Where(piece => stock.Count(piece.Key) == 0)
                .ToList();
            var modules = UsefulModules(_catalog.Modules.Where(MiningCatalogFilter.IsListed).Concat(_player.Items.Select(item => item.Modifier))
                .Concat(ship?.Heads?.SelectMany(head => head.Modules) ?? []), stock, pruneUnowned: true);
            foreach (var module in modules)
            {
                stock.Names.TryAdd(ModuleKey(module), module.Name);
            }

            var options = ports.Select(port =>
            {
                var candidates = ownedLasers.Concat(catalogLasers.Where(piece => MiningCatalogFilter.IsListed(piece.Laser) || MiningIds.Same(piece.Laser.Id, port.DefaultLaserId)))
                    .Where(piece => Fits(port, piece.Laser))
                    .ToList();
                foreach (var piece in candidates)
                {
                    stock.Names.TryAdd(piece.Key, piece.Name);
                }
                return KeepUndominated(BuildOptions(port, PruneLasers(candidates, stock), modules, stock, _ => int.MaxValue, countUnowned: true));
            }).ToList();

            var explorer = new Explorer(this, ports, options, Gadgets(stock, ownedOnly: false), stock, enforceStock: false, topCount: NewLoadoutLimit,
                shipMissing: ship == null ? 1 : 0);
            explorer.Run();

            foreach (var leaf in explorer.Leaves)
            {
                var byPort = explorer.Assignments(leaf, permuteIdentical: false).First();
                var heads = new MiningSearchHead?[ports.Count];
                var used = new Dictionary<string, int>(StringComparer.Ordinal);
                for (var j = 0; j < ports.Count; j++)
                {
                    if (byPort[j] is not { Laser: { } piece } option)
                    {
                        continue;
                    }
                    var slots = new MiningModifier?[piece.Laser.ModuleSlots];
                    for (var i = 0; i < option.Modules.Length && i < slots.Length; i++)
                    {
                        slots[i] = option.Modules[i];
                    }
                    heads[j] = new MiningSearchHead(piece.Laser, piece.Craft, slots);
                    foreach (var key in option.Keys)
                    {
                        used[key] = used.GetValueOrDefault(key) + 1;
                    }
                }
                var missing = used
                    .Where(entry => entry.Value > stock.Count(entry.Key))
                    .Select(entry => new MiningSearchMissing(stock.Names.GetValueOrDefault(entry.Key, entry.Key), entry.Value - stock.Count(entry.Key)))
                    .ToList();
                var gadget = explorer.GadgetChoiceOf(leaf);
                if (_request.GadgetMode == MiningSearchGadgetMode.Best && gadget.Gadget != null && !gadget.Owned)
                {
                    missing.Add(new MiningSearchMissing(gadget.Gadget.Name, 1));
                }
                yield return Build(model, ship, heads, gadget.Gadget, [], missing, ship == null);
            }
        }

        /// <summary>Têtes non possédées dominées par une autre tête du même port (au moins aussi bonne, autant d'emplacements de même taille).</summary>
        private List<LaserPiece> PruneLasers(List<LaserPiece> lasers, Stock stock) =>
            lasers.Where(piece => stock.Count(piece.Key) > 0 || !lasers.Any(other =>
                    !ReferenceEquals(other, piece)
                    && other.Laser.ModuleSlots >= piece.Laser.ModuleSlots && other.Laser.ModuleSlotSize == piece.Laser.ModuleSlotSize
                    && Dominates(LaserFactors(other), LaserFactors(piece))
                    && (StrictlyBetter(LaserFactors(other), LaserFactors(piece)) || other.Laser.ModuleSlots > piece.Laser.ModuleSlots
                        || string.CompareOrdinal(other.Key, piece.Key) < 0)))
                .ToList();

        private MiningSearchLoadout Build(MiningShipModel model, MiningOwnedShip? ship, MiningSearchHead?[] heads, MiningModifier? gadget, List<string> changes,
            List<MiningSearchMissing> missing, bool shipMissing)
        {
            var setups = heads.OfType<MiningSearchHead>().Select(head => head.ToSetup(_request.ActiveModulesOn)).ToList();
            var result = MiningCalculator.Compute(_request.Sample, setups, gadget);
            return new MiningSearchLoadout(model, ship, heads, gadget, result, setups.Sum(MiningCalculator.ExtractionPower), changes, missing, shipMissing);
        }

        // ---------- Parcours ----------

        /// <summary>
        /// Parcours en profondeur des options de chaque port, avec élagage par borne optimiste. Les ports identiques (même taille, tags et tête
        /// d'origine) sont rangés côte à côte et leurs options choisies dans un ordre croissant : une même répartition n'est vue qu'une fois.
        /// </summary>
        private sealed class Explorer
        {
            private readonly Engine _engine;
            private readonly Option[][] _options;
            private readonly int[] _portOf;
            private readonly bool[] _sameAsPrevious;
            private readonly GadgetOption[] _gadgets;
            private readonly float _gadgetMinResistance;
            private readonly float _gadgetMinInstability;
            private readonly (int Key, int Count)[][][] _uses;
            private readonly int[] _limits;
            private readonly int[] _used;
            private readonly bool _enforceStock;
            private readonly int _topCount;
            private readonly int _shipMissing;
            private readonly int[] _chosen;
            private readonly float[] _maxPower;
            private readonly float[] _maxExtraction;
            private readonly float[] _minResistance;
            private readonly float[] _minInstability;
            private readonly float[] _buffer;
            private float _best = float.NegativeInfinity;
            private long _nodes;

            public Explorer(Engine engine, IReadOnlyList<MiningShipPort> ports, List<List<Option>> optionsByPort, GadgetOption[] gadgets, Stock stock,
                bool enforceStock, int topCount, int shipMissing)
            {
                _engine = engine;
                _gadgets = gadgets;
                _enforceStock = enforceStock;
                _topCount = topCount;
                _shipMissing = shipMissing;
                _gadgetMinResistance = gadgets.Min(gadget => gadget.Resistance);
                _gadgetMinInstability = gadgets.Min(gadget => gadget.Instability);

                // Ports identiques côte à côte
                string ClassOf(MiningShipPort port) =>
                    $"{port.Size}:{string.Join(' ', port.PortTags.Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.OrdinalIgnoreCase))}:"
                    + MiningIds.Normalize(port.DefaultLaserId);
                _portOf = Enumerable.Range(0, ports.Count).OrderBy(j => ClassOf(ports[j]), StringComparer.Ordinal).ThenBy(j => j).ToArray();
                _sameAsPrevious = _portOf.Select((j, pos) => pos > 0 && ClassOf(ports[_portOf[pos - 1]]) == ClassOf(ports[j])).ToArray();
                _options = _portOf.Select(j => optionsByPort[j].ToArray()).ToArray();

                // Stock : index des clés
                var keys = new Dictionary<string, int>(StringComparer.Ordinal);
                int IndexOf(string key)
                {
                    if (!keys.TryGetValue(key, out var index))
                    {
                        index = keys.Count;
                        keys[key] = index;
                    }
                    return index;
                }
                _uses = _options.Select(options => options.Select(option =>
                    option.Keys.GroupBy(key => key).Select(group => (IndexOf(group.Key), group.Count())).ToArray()).ToArray()).ToArray();
                _limits = new int[keys.Count];
                foreach (var (key, index) in keys)
                {
                    _limits[index] = stock.Count(key);
                }
                _used = new int[keys.Count];
                _chosen = new int[_options.Length];

                _maxPower = _options.Select(options => options.Max(option => option.Power)).ToArray();
                _maxExtraction = _options.Select(options => options.Max(option => option.Extraction)).ToArray();
                _minResistance = _options.Select(options => options.Min(option => option.Resistance)).ToArray();
                _minInstability = _options.Select(options => options.Min(option => option.Instability)).ToArray();
                _buffer = new float[_options.Length];
            }

            /// <summary>« Mes vaisseaux » : les combinaisons ex æquo du meilleur ; nouveaux loadouts : les meilleures, triées.</summary>
            public List<Leaf> Leaves { get; } = [];

            public void Run()
            {
                if (_options.Length > 0)
                {
                    Visit(0, 0f, 0f, 1f, 1f, 0);
                }
            }

            public MiningModifier? GadgetOf(Leaf leaf) => _gadgets[leaf.Gadget].Gadget;

            public GadgetOption GadgetChoiceOf(Leaf leaf) => _gadgets[leaf.Gadget];

            /// <summary>Option de chaque port (dans l'ordre des ports) ; avec <paramref name="permuteIdentical"/>, toutes les répartitions sur des ports identiques.</summary>
            public IEnumerable<Option?[]> Assignments(Leaf leaf, bool permuteIdentical)
            {
                var groups = new List<List<int>>();
                for (var pos = 0; pos < _portOf.Length; pos++)
                {
                    if (pos == 0 || !_sameAsPrevious[pos])
                    {
                        groups.Add([]);
                    }
                    groups[^1].Add(pos);
                }

                IEnumerable<Option?[]> Recurse(int groupIndex, Option?[] byPort)
                {
                    if (groupIndex == groups.Count)
                    {
                        yield return (Option?[])byPort.Clone();
                        yield break;
                    }
                    var positions = groups[groupIndex];
                    IEnumerable<List<int>> orders = permuteIdentical ? Permutations(positions) : new[] { positions };
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var order in orders)
                    {
                        // order[i] : position dont l'option va sur le port de positions[i]
                        var signature = string.Join(',', order.Select(pos => leaf.Chosen[pos]));
                        if (!seen.Add(signature))
                        {
                            continue;
                        }
                        for (var i = 0; i < positions.Count; i++)
                        {
                            var option = _options[order[i]][leaf.Chosen[order[i]]];
                            byPort[_portOf[positions[i]]] = option.IsActive ? option : null;
                        }
                        foreach (var result in Recurse(groupIndex + 1, byPort))
                        {
                            yield return result;
                        }
                    }
                }

                return Recurse(0, new Option?[_portOf.Length]);
            }

            private static IEnumerable<List<int>> Permutations(List<int> items)
            {
                if (items.Count <= 1)
                {
                    yield return items;
                    yield break;
                }
                for (var i = 0; i < items.Count; i++)
                {
                    var rest = items.Where((_, index) => index != i).ToList();
                    foreach (var permutation in Permutations(rest))
                    {
                        yield return [items[i], .. permutation];
                    }
                }
            }

            private float Threshold => _topCount > 0 ? Leaves.Count >= _topCount ? Leaves[^1].Score : float.NegativeInfinity : _best;

            private void Visit(int pos, float power, float extraction, float resistance, float instability, int operators)
            {
                if ((++_nodes & 4095) == 0)
                {
                    _engine._token.ThrowIfCancellationRequested();
                }
                if (pos == _options.Length)
                {
                    if (operators > 0)
                    {
                        Evaluate(power, extraction, resistance, instability, operators);
                    }
                    return;
                }
                var threshold = Threshold;
                if (!float.IsNegativeInfinity(threshold))
                {
                    var bound = Bound(pos, power, extraction, resistance, instability, operators);
                    if (bound < threshold && !Close(bound, threshold))
                    {
                        return;
                    }
                }

                var options = _options[pos];
                var uses = _uses[pos];
                var start = _sameAsPrevious[pos] ? _chosen[pos - 1] : 0;
                for (var k = start; k < options.Length; k++)
                {
                    var option = options[k];
                    if (option.IsActive && operators >= _engine._request.MaxOperators)
                    {
                        continue;
                    }
                    if (_enforceStock && !Available(uses[k]))
                    {
                        continue;
                    }
                    Take(uses[k], 1);
                    _chosen[pos] = k;
                    Visit(pos + 1, power + option.Power, extraction + option.Extraction, resistance * option.Resistance, instability * option.Instability,
                        operators + (option.IsActive ? 1 : 0));
                    Take(uses[k], -1);
                }
            }

            private bool Available((int Key, int Count)[] uses)
            {
                foreach (var (key, count) in uses)
                {
                    if (_used[key] + count > _limits[key])
                    {
                        return false;
                    }
                }
                return true;
            }

            private void Take((int Key, int Count)[] uses, int sign)
            {
                foreach (var (key, count) in uses)
                {
                    _used[key] += sign * count;
                }
            }

            /// <summary>Borne optimiste du critère pour les ports restants : au plus autant de têtes actives qu'il reste d'opérateurs.</summary>
            private float Bound(int pos, float power, float extraction, float resistance, float instability, int operators)
            {
                var remaining = _options.Length - pos;
                var heads = Math.Min(remaining, Math.Max(0, _engine._request.MaxOperators - operators));

                float Best(float[] source, bool largest)
                {
                    Array.Copy(source, pos, _buffer, 0, remaining);
                    Array.Sort(_buffer, 0, remaining);
                    var total = largest ? 0f : 1f;
                    for (var i = 0; i < heads; i++)
                    {
                        total = largest ? total + _buffer[remaining - 1 - i] : total * _buffer[i];
                    }
                    return total;
                }

                var maxPower = power + Best(_maxPower, largest: true);
                var minResistance = resistance * Best(_minResistance, largest: false) * _gadgetMinResistance;
                var maxMass = _engine.MaxMass(maxPower, minResistance);
                switch (_engine.Criterion)
                {
                    case MiningSearchCriterion.MaxMass:
                        return Engine.BreaksAtAll(maxMass) ? maxMass : float.NegativeInfinity;
                    case MiningSearchCriterion.Extraction:
                        return _engine.CanBreak(maxMass) ? extraction + Best(_maxExtraction, largest: true) : float.NegativeInfinity;
                    default:
                        return _engine.CanBreak(maxMass)
                            ? -_engine._baseInstability * instability * Best(_minInstability, largest: false) * _gadgetMinInstability
                            : float.NegativeInfinity;
                }
            }

            private void Evaluate(float power, float extraction, float resistance, float instability, int operators)
            {
                _engine.Combinations++;
                var bestGadget = -1;
                float bestScore = 0f, bestSecondary = 0f;
                var bestGadgetMissing = 0;
                for (var g = 0; g < _gadgets.Length; g++)
                {
                    var gadget = _gadgets[g];
                    var maxMass = _engine.MaxMass(power, resistance * gadget.Resistance);
                    if (!Engine.BreaksAtAll(maxMass) || _engine.Criterion != MiningSearchCriterion.MaxMass && !_engine.CanBreak(maxMass))
                    {
                        continue;
                    }
                    var value = _engine._baseInstability * instability * gadget.Instability;
                    var score = _engine.Criterion switch
                    {
                        MiningSearchCriterion.Extraction => extraction,
                        MiningSearchCriterion.Instability => -value,
                        _ => maxMass,
                    };
                    var secondary = _engine.Criterion == MiningSearchCriterion.MaxMass ? -value : maxMass;
                    var gadgetMissing = _topCount > 0 && !gadget.Owned ? 1 : 0;
                    if (bestGadget < 0 || Better(score, gadgetMissing, gadget.Gadget == null, secondary, bestScore, bestGadgetMissing,
                            _gadgets[bestGadget].Gadget == null, bestSecondary))
                    {
                        (bestGadget, bestScore, bestSecondary, bestGadgetMissing) = (g, score, secondary, gadgetMissing);
                    }
                }
                if (bestGadget < 0)
                {
                    return;
                }

                if (_topCount == 0)
                {
                    if (bestScore > _best && !Close(bestScore, _best))
                    {
                        _best = bestScore;
                        Leaves.Clear();
                    }
                    if (Close(bestScore, _best) && Leaves.Count < 20_000)
                    {
                        Leaves.Add(new Leaf((int[])_chosen.Clone(), bestGadget, bestScore, bestSecondary, operators, 0));
                    }
                    return;
                }

                var missing = bestGadgetMissing + _shipMissing;
                for (var key = 0; key < _used.Length; key++)
                {
                    missing += Math.Max(0, _used[key] - _limits[key]);
                }
                if (missing == 0)
                {
                    // Tout est possédé : c'est un loadout de « Mes vaisseaux »
                    return;
                }
                var leaf = new Leaf((int[])_chosen.Clone(), bestGadget, bestScore, bestSecondary, operators, missing);
                var index = Leaves.FindIndex(other => Ranks(leaf, other) < 0);
                if (index < 0)
                {
                    if (Leaves.Count < _topCount)
                    {
                        Leaves.Add(leaf);
                    }
                    return;
                }
                Leaves.Insert(index, leaf);
                if (Leaves.Count > _topCount)
                {
                    Leaves.RemoveAt(Leaves.Count - 1);
                }
            }

            /// <summary>Gadget : le meilleur critère, puis le moins d'achats, sans gadget plutôt qu'un gadget inutile, puis l'autre critère.</summary>
            private static bool Better(float score, int missing, bool none, float secondary, float otherScore, int otherMissing, bool otherNone,
                float otherSecondary)
            {
                if (!Close(score, otherScore))
                {
                    return score > otherScore;
                }
                if (missing != otherMissing)
                {
                    return missing < otherMissing;
                }
                if (!Close(secondary, otherSecondary))
                {
                    return secondary > otherSecondary;
                }
                return none && !otherNone;
            }

            /// <summary>Ordre des nouveaux loadouts : critère, pièces à acquérir, opérateurs, autre critère.</summary>
            private static int Ranks(Leaf a, Leaf b)
            {
                if (!Close(a.Score, b.Score))
                {
                    return b.Score.CompareTo(a.Score);
                }
                if (a.Missing != b.Missing)
                {
                    return a.Missing.CompareTo(b.Missing);
                }
                if (a.Operators != b.Operators)
                {
                    return a.Operators.CompareTo(b.Operators);
                }
                return Close(a.Secondary, b.Secondary) ? 0 : b.Secondary.CompareTo(a.Secondary);
            }
        }

        // ---------- Calcul ----------

        private float MaxMass(float power, float resistanceFactor)
        {
            var effective = power * (1f - Math.Clamp(_baseResistance * resistanceFactor, 0f, 1f));
            return _decay > 0 ? effective / _decay : effective;
        }

        /// <summary>Brise le rocher à la masse saisie (toujours vrai sans masse).</summary>
        private bool CanBreak(float maxMass) => BreaksAtAll(maxMass) && (_request.Mass is not { } mass || maxMass > mass && !Close(maxMass, mass));

        /// <summary>
        /// Brise le rocher à une masse au moins : un loadout de masse max nulle (moins d'un demi-kilo, arrondis compris) est écarté pour tous les
        /// critères (décision du 2026-12-09).
        /// </summary>
        public static bool BreaksAtAll(float maxMass) => maxMass >= 0.5f;
    }
}
