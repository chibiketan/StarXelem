using CommunityToolkit.Mvvm.ComponentModel;
using StarXelem.Services.Mining;

namespace StarXelem.ViewModels.Mining;

/// <summary>Valeur « Aucun module » d'une liste de choix.</summary>
public sealed class MiningNoModuleChoice
{
    public static MiningNoModuleChoice Instance { get; } = new();
}

/// <summary>Emplacement de module d'une tête (M1, M2…).</summary>
public sealed partial class MiningModuleSlotViewModel : MiningChooserHost
{
    private readonly MiningHeadViewModel _head;
    private readonly Func<MiningChoiceContext> _context;
    private readonly Action _changed;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Text), nameof(IsEmpty))] private MiningModifier? _module;

    public MiningModuleSlotViewModel(int index, MiningModifier? module, MiningModifier? origin, MiningHeadViewModel head, Func<MiningChoiceContext> context,
        Action changed)
    {
        Label = $"M{index}";
        _module = module;
        Origin = origin;
        _head = head;
        _context = context;
        _changed = changed;
    }

    public string Label { get; }

    /// <summary>Module monté (vaisseau possédé) ou d'origine (modèle) à cet emplacement.</summary>
    public MiningModifier? Origin { get; }

    public bool IsEmpty => Module == null;

    /// <summary>« Rieger-C3 Module · puissance ×1,25 », ou « Aucun module ».</summary>
    public string Text => Module == null ? "Aucun module" : $"{Module.Name} · {MiningLabels.ModifierSummary(Module.Modifiers)}";

    public override string ChooserCaption => $"{Label} de {_head.Name}";

    protected override IReadOnlyList<MiningChoiceItem> BuildChoices()
    {
        var context = _context();
        var size = _head.Laser?.ModuleSlotSize ?? 1;
        var items = new List<MiningChoiceItem> { new MiningChoiceOption("Aucun module", null, null, MiningNoModuleChoice.Instance, Module == null) };
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (Origin != null)
        {
            items.Add(new MiningChoiceGroup("Monté sur cette tête"));
            items.Add(Option(Origin, null));
            listed.Add(Origin.Id);
        }

        var owned = context.Player.Items
            .Where(item => item.Modifier is { IsGadget: false } modifier && modifier.Size == size)
            .GroupBy(item => item.Modifier!.Id)
            .Select(group => (Module: group.First().Modifier!, Count: group.Sum(item => item.Count), Location: group.First().Location?.Name))
            .OrderBy(entry => entry.Module.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (owned.Count > 0)
        {
            items.Add(new MiningChoiceGroup("Possédés"));
            foreach (var entry in owned)
            {
                items.Add(Option(entry.Module, $"×{entry.Count}{(entry.Location != null ? " · " + entry.Location : string.Empty)}"));
                listed.Add(entry.Module.Id);
            }
        }

        var others = context.Catalog.Modules
            .Where(module => module.Size == size && !listed.Contains(module.Id) && MiningCatalogFilter.IsListed(module))
            .OrderBy(module => module.IsActive)
            .ThenBy(module => module.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (others.Count > 0)
        {
            items.Add(new MiningChoiceGroup("Autres"));
            items.AddRange(others.Select(module => Option(module, module.IsActive ? "actif" : null)));
        }
        return items;
    }

    protected override void OnChosen(object? payload)
    {
        Module = payload as MiningModifier;
        _changed();
    }

    private MiningChoiceOption Option(MiningModifier module, string? detail) =>
        new(module.Name, detail, MiningLabels.ModifierSummary(module.Modifiers), module, Module?.Id == module.Id);
}
