using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace StarXelem.ViewModels.Mining;

/// <summary>Ligne d'une liste de choix groupée (tête ou module) : titre de groupe ou option.</summary>
public abstract class MiningChoiceItem;

/// <summary>Titre de groupe : « Montée sur cette tête », « Possédées », « Autres ».</summary>
public sealed class MiningChoiceGroup(string title) : MiningChoiceItem
{
    public string Title { get; } = title;
}

/// <summary>Option d'une liste de choix.</summary>
/// <param name="name">Nom affiché.</param>
/// <param name="detail">Précision sous le nom (emplacement, nombre possédé…), ou null.</param>
/// <param name="stats">Valeurs à droite (puissance, résistance…), ou null.</param>
/// <param name="payload">Valeur choisie.</param>
/// <param name="isSelected">Vrai pour la valeur actuelle.</param>
public sealed class MiningChoiceOption(string name, string? detail, string? stats, object? payload, bool isSelected) : MiningChoiceItem
{
    public string Name { get; } = name;
    public string? Detail { get; } = detail;
    public bool HasDetail => !string.IsNullOrEmpty(Detail);
    /// <summary>Modificateurs, coupés dans la liste et complets dans l'infobulle (nul s'il n'y en a pas, pour ne pas afficher d'infobulle vide).</summary>
    public string? Stats { get; } = string.IsNullOrEmpty(stats) ? null : stats;
    public object? Payload { get; } = payload;
    public bool IsSelected { get; } = isSelected;

    /// <summary>Commande de sélection, posée par la liste qui contient l'option.</summary>
    public IRelayCommand? SelectCommand { get; internal set; }
}

/// <summary>
/// Élément qui ouvre une liste de choix groupée, avec une recherche (tête, emplacement de module). La liste est construite à l'ouverture,
/// à partir des données du moment (catalogue, objets possédés).
/// </summary>
public abstract partial class MiningChooserHost : ObservableObject
{
    private IReadOnlyList<MiningChoiceItem> _allChoices = [];

    [ObservableProperty] private bool _isChooserOpen;
    [ObservableProperty] private string _chooserSearch = string.Empty;

    /// <summary>Lignes affichées, après la recherche.</summary>
    public ObservableCollection<MiningChoiceItem> ChooserItems { get; } = [];

    /// <summary>Précision sous la recherche : « taille 2 · montables sur Argo MOLE ».</summary>
    public abstract string ChooserCaption { get; }

    [RelayCommand]
    private void OpenChooser()
    {
        _allChoices = BuildChoices();
        foreach (var option in _allChoices.OfType<MiningChoiceOption>())
        {
            option.SelectCommand = new RelayCommand(() => Choose(option));
        }
        ChooserSearch = string.Empty;
        ApplySearch();
        IsChooserOpen = true;
    }

    /// <summary>Construit les groupes et les options de la liste.</summary>
    protected abstract IReadOnlyList<MiningChoiceItem> BuildChoices();

    /// <summary>Applique la valeur choisie.</summary>
    protected abstract void OnChosen(object? payload);

    partial void OnChooserSearchChanged(string value) => ApplySearch();

    private void Choose(MiningChoiceOption option)
    {
        IsChooserOpen = false;
        OnChosen(option.Payload);
    }

    /// <summary>Filtre les options par nom ; un groupe sans option restante disparaît. La liste compte quelques dizaines de lignes.</summary>
    private void ApplySearch()
    {
        var needle = ChooserSearch.Trim();
        ChooserItems.Clear();
        MiningChoiceGroup? pendingGroup = null;
        foreach (var item in _allChoices)
        {
            if (item is MiningChoiceGroup group)
            {
                pendingGroup = group;
                continue;
            }
            if (item is MiningChoiceOption option && needle.Length > 0 && !option.Name.Contains(needle, StringComparison.CurrentCultureIgnoreCase))
            {
                continue;
            }
            if (pendingGroup != null)
            {
                ChooserItems.Add(pendingGroup);
                pendingGroup = null;
            }
            ChooserItems.Add(item);
        }
    }
}
