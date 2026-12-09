using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using StarXelem.Services.Mining;

namespace StarXelem.ViewModels.Mining;

/// <summary>Données dont ont besoin les listes de choix : catalogue, objets possédés et vaisseau affiché.</summary>
public sealed record MiningChoiceContext(MiningCatalog Catalog, MiningPlayerData Player, string ShipName);

/// <summary>Tête choisie dans une liste, avec son facteur de craft (1 pour une tête du catalogue).</summary>
public sealed record MiningLaserChoice(MiningLaser Laser, float CraftFactor);

/// <summary>
/// Tête d'un vaisseau dans le bloc Loadout : interrupteur, tête choisie, emplacements de module et statistiques. Une tête inactive sort du calcul.
/// </summary>
public sealed partial class MiningHeadViewModel : MiningChooserHost
{
    private readonly Func<MiningChoiceContext> _context;
    private readonly Action _changed;
    private bool _applying;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(SubTitle))] private bool _isActive = true;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Name), nameof(SizeText), nameof(SubTitle), nameof(IsCrafted), nameof(CraftToolTip))]
    private MiningLaser? _laser;

    [ObservableProperty] private string _powerText = "—";
    [ObservableProperty] private string _resistanceText = "—";
    [ObservableProperty] private string _instabilityText = "—";
    [ObservableProperty] private bool _isPowerUp;
    [ObservableProperty] private bool _isResistanceUp;
    [ObservableProperty] private bool _isResistanceDown;
    [ObservableProperty] private bool _isInstabilityUp;
    [ObservableProperty] private bool _isInstabilityDown;

    /// <param name="index">Rang de la tête, à partir de 1.</param>
    /// <param name="port">Port du catalogue, ou null si le loadout ne le relie à aucun port connu.</param>
    /// <param name="position">Position lue dans le nom du port (« avant », « bâbord »…), ou null.</param>
    /// <param name="originLaser">Tête montée (vaisseau possédé) ou d'origine (modèle).</param>
    /// <param name="originCraftFactor">Facteur de craft de la tête montée.</param>
    /// <param name="unknownName">Nom de la tête montée quand elle n'est pas dans le catalogue.</param>
    /// <param name="originModules">Modules montés ou d'origine.</param>
    public MiningHeadViewModel(int index, MiningShipPort? port, string? position, MiningLaser? originLaser, float originCraftFactor, string? unknownName,
        IReadOnlyList<MiningModifier> originModules, Func<MiningChoiceContext> context, Action changed)
    {
        Index = index;
        Port = port;
        Position = position;
        OriginLaser = originLaser;
        OriginCraftFactor = originCraftFactor;
        UnknownName = unknownName;
        OriginModules = originModules;
        _context = context;
        _changed = changed;
        _laser = originLaser;
        CraftedPowerFactor = originCraftFactor;
        RebuildSlots(originModules);
    }

    public int Index { get; }
    public MiningShipPort? Port { get; }
    public string? Position { get; }
    public MiningLaser? OriginLaser { get; }
    public float OriginCraftFactor { get; }
    public string? UnknownName { get; }
    public IReadOnlyList<MiningModifier> OriginModules { get; }

    /// <summary>Facteur de puissance du craft de la tête choisie, 1 sinon.</summary>
    public float CraftedPowerFactor { get; private set; }

    public ObservableCollection<MiningModuleSlotViewModel> Slots { get; } = [];

    public string Name => Laser?.Name ?? UnknownName ?? "Aucune tête";

    /// <summary>« TÊTE 1 · AVANT ».</summary>
    public string Title => Position is { Length: > 0 } ? $"TÊTE {Index} · {Position.ToUpperInvariant()}" : $"TÊTE {Index}";

    public string SizeText => $"taille {Laser?.Size ?? Port?.Size ?? 0}";

    public string SubTitle => IsActive ? SizeText : "inactive, hors calcul";

    public bool IsCrafted => Laser != null && Math.Abs(CraftedPowerFactor - 1f) > 0.0001f;

    public string CraftToolTip => $"Tête craftée : puissance {MiningLabels.Factor(CraftedPowerFactor)}";

    public override string ChooserCaption => $"taille {Port?.Size ?? Laser?.Size ?? 0} · montables sur {_context().ShipName}";

    partial void OnIsActiveChanged(bool value)
    {
        if (!_applying)
        {
            _changed();
        }
    }

    /// <summary>
    /// Charge une tête trouvée par la recherche du meilleur loadout : tête, craft et module de chaque emplacement, ou tête inactive (null), qui garde
    /// sa tête. Ne prévient pas l'écran : l'appelant recalcule une fois toutes les têtes chargées.
    /// </summary>
    public void Apply(MiningSearchHead? head)
    {
        _applying = true;
        try
        {
            if (head == null)
            {
                IsActive = false;
                return;
            }
            IsActive = true;
            CraftedPowerFactor = head.CraftFactor;
            Laser = head.Laser;
            OnPropertyChanged(nameof(IsCrafted));
            OnPropertyChanged(nameof(CraftToolTip));
            RebuildSlots(head.Modules);
        }
        finally
        {
            _applying = false;
        }
    }

    /// <summary>Tête active avec ses modules, ou null si la tête est inactive ou inconnue du catalogue.</summary>
    public MiningHeadSetup? ToSetup(bool activeModulesOn) =>
        IsActive && Laser != null
            ? new MiningHeadSetup(Laser, Slots.Select(slot => slot.Module).OfType<MiningModifier>().ToList(), activeModulesOn, CraftedPowerFactor)
            : null;

    /// <summary>Met à jour la puissance et les facteurs de résistance et d'instabilité affichés.</summary>
    public void RefreshStats(bool activeModulesOn)
    {
        if (Laser == null)
        {
            PowerText = ResistanceText = InstabilityText = "—";
            IsPowerUp = IsResistanceUp = IsResistanceDown = IsInstabilityUp = IsInstabilityDown = false;
            return;
        }
        var setup = new MiningHeadSetup(Laser, Slots.Select(slot => slot.Module).OfType<MiningModifier>().ToList(), activeModulesOn, CraftedPowerFactor);
        var power = MiningCalculator.FracturePower(setup);
        var modifiers = Laser.Modifiers.Concat(MiningCalculator.EffectiveModules(setup).SelectMany(m => m.Modifiers)).ToList();
        var resistance = MiningLabels.FactorOf(modifiers, MiningStat.Resistance);
        var instability = MiningLabels.FactorOf(modifiers, MiningStat.Instability);
        PowerText = MiningLabels.Number(power);
        IsPowerUp = power > Laser.FracturePower + 0.5f;
        ResistanceText = MiningLabels.Factor(resistance);
        IsResistanceUp = resistance < 0.9999f;
        IsResistanceDown = resistance > 1.0001f;
        InstabilityText = MiningLabels.Factor(instability);
        IsInstabilityUp = instability < 0.9999f;
        IsInstabilityDown = instability > 1.0001f;
    }

    protected override IReadOnlyList<MiningChoiceItem> BuildChoices()
    {
        var context = _context();
        var items = new List<MiningChoiceItem>();
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool Fits(MiningLaser laser) => Port == null ? laser.Size == Laser?.Size : Port.Accepts(laser) || laser.Id == Port.DefaultLaserId;

        if (OriginLaser != null)
        {
            items.Add(new MiningChoiceGroup("Montée sur cette tête"));
            items.Add(Option(OriginLaser, OriginCraftFactor, null));
            listed.Add(OriginLaser.Id);
        }

        var owned = context.Player.Items
            .Where(item => item.Laser != null && Fits(item.Laser))
            .GroupBy(item => (item.Laser!.Id, Craft: MathF.Round(item.CraftedPowerFactor, 4)))
            .Select(group => (Laser: group.First().Laser!, Craft: group.First().CraftedPowerFactor, Count: group.Sum(item => item.Count),
                Location: group.First().Location?.Name))
            .OrderBy(entry => entry.Laser.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (owned.Count > 0)
        {
            items.Add(new MiningChoiceGroup("Possédées"));
            foreach (var entry in owned)
            {
                var detail = $"×{entry.Count}{(entry.Location != null ? " · " + entry.Location : string.Empty)}";
                items.Add(Option(entry.Laser, entry.Craft, detail));
                listed.Add(entry.Laser.Id);
            }
        }

        var others = context.Catalog.Lasers
            .Where(laser => Fits(laser) && !listed.Contains(laser.Id) && (MiningCatalogFilter.IsListed(laser) || laser.Id == Port?.DefaultLaserId))
            .OrderBy(laser => laser.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (others.Count > 0)
        {
            items.Add(new MiningChoiceGroup("Autres"));
            items.AddRange(others.Select(laser => Option(laser, 1f, null)));
        }
        return items;
    }

    protected override void OnChosen(object? payload)
    {
        if (payload is not MiningLaserChoice choice)
        {
            return;
        }
        var modules = Slots.Select(slot => slot.Module).ToList();
        CraftedPowerFactor = choice.CraftFactor;
        Laser = choice.Laser;
        OnPropertyChanged(nameof(IsCrafted));
        OnPropertyChanged(nameof(CraftToolTip));
        RebuildSlots(modules.OfType<MiningModifier>().ToList());
        _changed();
    }

    private MiningChoiceOption Option(MiningLaser laser, float craft, string? detail)
    {
        var resistance = MiningLabels.FactorOf(laser.Modifiers, MiningStat.Resistance);
        var stats = $"{MiningLabels.Number(laser.FracturePower * craft)} · {MiningLabels.Factor(resistance)}";
        var name = Math.Abs(craft - 1f) > 0.0001f ? $"{laser.Name} (craft {MiningLabels.Factor(craft)})" : laser.Name;
        var selected = Laser?.Id == laser.Id && Math.Abs(CraftedPowerFactor - craft) < 0.0001f;
        return new MiningChoiceOption(name, detail, stats, new MiningLaserChoice(laser, craft), selected);
    }

    /// <summary>Recrée les emplacements selon la tête choisie, en gardant les modules dans l'ordre tant qu'il y a de la place.</summary>
    private void RebuildSlots(IReadOnlyList<MiningModifier?> modules)
    {
        Slots.Clear();
        var count = Laser?.ModuleSlots ?? 0;
        for (var i = 0; i < count; i++)
        {
            var origin = i < OriginModules.Count && Laser?.Id == OriginLaser?.Id ? OriginModules[i] : null;
            Slots.Add(new MiningModuleSlotViewModel(i + 1, i < modules.Count ? modules[i] : null, origin, this, _context, _changed));
        }
    }
}
