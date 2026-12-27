namespace StarXelem.Services.Planet;

/// <summary>Confiance d'un amas : résiste-t-il à de petites erreurs sur le terrain ?</summary>
public enum PlanetRockConfidence
{
    /// <summary>Présent dans moins de 5 des 7 variantes d'affleurement, de sol et de pente.</summary>
    Weak,

    /// <summary>Présent dans au moins 5 des 7 variantes d'affleurement, de sol et de pente.</summary>
    Medium,

    /// <summary>Présent dans les 9 variantes, et tirage de la cellule à plus de 1,7 % sous son seuil.</summary>
    Strong,
}
