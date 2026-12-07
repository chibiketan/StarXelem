using System.Globalization;

namespace StarXelem.Models;

/// <summary>Une entrée de contenu lue dans un snapshot d'entité (« rsrccntr.map » ou « miningCargoData »).</summary>
/// <param name="ResourceKey">CRC32C des 16 octets du GUID du <c>ResourceType</c> (clé de la table <c>Resources</c>).</param>
/// <param name="Quality">Qualité, de 0 à 1000.</param>
/// <param name="MicroScu">Quantité en µSCU (1 SCU = 1 000 000 µSCU).</param>
public sealed record ResourceContentEntry(uint ResourceKey, ushort Quality, long MicroScu);

/// <summary>Soute minière d'un vaisseau (« miningCargoData ») : somme des sacs montés.</summary>
/// <param name="CapacityMicroScu">Capacité totale des sacs montés, en µSCU.</param>
/// <param name="TotalMicroScu">Quantité totale contenue, en µSCU.</param>
/// <param name="Entries">Contenu par ressource et par qualité.</param>
public sealed record MiningCargoContent(long CapacityMicroScu, long TotalMicroScu, IReadOnlyList<ResourceContentEntry> Entries);

/// <summary>Ligne du contenu affichée dans le détail de l'écran Objets.</summary>
/// <param name="Name">Nom localisé de la ressource.</param>
/// <param name="Quality">Qualité, de 0 à 1000.</param>
/// <param name="MicroScu">Quantité en µSCU.</param>
public sealed record ResourceContentLine(string Name, ushort Quality, long MicroScu);

/// <summary>
/// Contenu d'un conteneur de ressources ou d'une soute minière, prêt à afficher : une ligne par entrée, car une même ressource peut être
/// présente en plusieurs qualités ; taux de remplissage quand la capacité est connue.
/// </summary>
public sealed class ResourceContentDisplay
{
    /// <summary>Construit le contenu affiché.</summary>
    /// <param name="caption">Titre de la section (« Contenu », « Soute minière »).</param>
    /// <param name="lines">Lignes du contenu.</param>
    /// <param name="totalMicroScu">Quantité totale contenue, en µSCU.</param>
    /// <param name="capacityMicroScu">Capacité en µSCU, ou <c>null</c> si elle est inconnue.</param>
    public ResourceContentDisplay(string caption, IReadOnlyList<ResourceContentLine> lines, long totalMicroScu, long? capacityMicroScu)
    {
        Caption = caption;
        Lines = lines;
        TotalMicroScu = totalMicroScu;
        CapacityMicroScu = capacityMicroScu is > 0 ? capacityMicroScu : null;
    }

    /// <summary>Titre de la section.</summary>
    public string Caption { get; }

    /// <summary>Lignes du contenu, regroupées par ressource.</summary>
    public IReadOnlyList<ResourceContentLine> Lines { get; }

    /// <summary>Vrai si le conteneur est vide.</summary>
    public bool IsEmpty => Lines.Count == 0;

    /// <summary>Quantité totale contenue, en µSCU.</summary>
    public long TotalMicroScu { get; }

    /// <summary>Capacité en µSCU, ou <c>null</c> si elle est inconnue.</summary>
    public long? CapacityMicroScu { get; }

    /// <summary>Vrai si la capacité est connue : le taux de remplissage est alors affiché.</summary>
    public bool HasCapacity => CapacityMicroScu != null;

    /// <summary>Taux de remplissage, de 0 à 1 (0 si la capacité est inconnue).</summary>
    public double FillRatio => CapacityMicroScu is { } capacity ? Math.Clamp((double)TotalMicroScu / capacity, 0d, 1d) : 0d;

    /// <summary>Taux de remplissage en pourcentage (« 25 % »).</summary>
    public string FillLabel => FillRatio.ToString("P0", CultureInfo.CurrentCulture);
}
