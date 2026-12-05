namespace StarXelem.ViewModels.Overlay;

/// <summary>Nature du contenu de la popup de scan : elle fixe la couleur de l'onglet.</summary>
public enum SignatureOverlayKind
{
    /// <summary>Signature trouvée en base : onglet or.</summary>
    Known,

    /// <summary>Signature lue mais absente de la base : onglet Attention, voisins proposés.</summary>
    Unknown,

    /// <summary>Rien à afficher de lu (scan indisponible, aucun badge) : onglet Neutre et message.</summary>
    Message,
}

/// <summary>Un minéral du bandeau : taille de cluster, nom et, pour un voisin, sa signature.</summary>
public sealed record SignatureOverlayItem(string Count, string Name, string? Detail = null);

/// <summary>
/// Popup du scan de signature (proposition B, « bandeau ») : un onglet plein portant la valeur lue, puis les minéraux
/// côte à côte, avec une légende au-dessus (signature inconnue) ou au-dessous (signature commune à une catégorie).
/// </summary>
public class SignatureOverlayViewModel : ViewModelBase
{
    private SignatureOverlayViewModel(SignatureOverlayKind kind, string signature, IReadOnlyList<SignatureOverlayItem> items,
        string? header, string? footer, string? message)
    {
        Kind = kind;
        Signature = signature;
        Items = items;
        Header = header;
        Footer = footer;
        Message = message;
    }

    public SignatureOverlayKind Kind { get; }

    public bool IsUnknown => Kind == SignatureOverlayKind.Unknown;

    public bool IsMessage => Kind == SignatureOverlayKind.Message;

    /// <summary>Texte de l'onglet : la valeur lue, au format du HUD, pour la comparer d'un coup d'œil au badge du jeu.</summary>
    public string Signature { get; }

    public IReadOnlyList<SignatureOverlayItem> Items { get; }

    /// <summary>Légende au-dessus des minéraux (signature inconnue).</summary>
    public string? Header { get; }

    /// <summary>Légende au-dessous des minéraux (signature commune à toute une catégorie).</summary>
    public string? Footer { get; }

    /// <summary>Message seul, sans minéral (scan indisponible, aucun badge lisible).</summary>
    public string? Message { get; }

    /// <summary>Signature trouvée en base.</summary>
    public static SignatureOverlayViewModel ForMatch(string signature, IReadOnlyList<SignatureOverlayItem> items, string? footer)
        => new(SignatureOverlayKind.Known, signature, items, null, footer, null);

    /// <summary>Signature absente de la base, avec les signatures connues les plus proches.</summary>
    public static SignatureOverlayViewModel ForUnknown(string signature, IReadOnlyList<SignatureOverlayItem> neighbours)
        => new(SignatureOverlayKind.Unknown, signature, neighbours, "Inconnue en base — proches :", null, null);

    /// <summary>Message seul.</summary>
    public static SignatureOverlayViewModel ForMessage(string message)
        => new(SignatureOverlayKind.Message, "—", [], null, null, message);
}
