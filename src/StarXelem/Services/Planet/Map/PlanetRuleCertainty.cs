namespace StarXelem.Services.Planet.Map;

/// <summary>Certitude de la règle de la roche nue pour un amas (choix du 2026-12-21).</summary>
public enum PlanetRuleCertainty
{
    /// <summary>L'amas est dans les deux listes, avec et sans la règle.</summary>
    Sure,

    /// <summary>L'amas n'est que dans une des deux listes : la règle le crée ou le supprime.</summary>
    Uncertain,
}
