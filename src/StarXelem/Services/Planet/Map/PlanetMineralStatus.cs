namespace StarXelem.Services.Planet.Map;

/// <summary>État du calcul d'un minerai.</summary>
public enum PlanetMineralStatus
{
    /// <summary>Calculé et enregistré.</summary>
    Done = 0,

    /// <summary>Le calcul a échoué ; les amas d'une version précédente restent.</summary>
    Failed = 1,

    /// <summary>Passé par l'utilisateur après un échec.</summary>
    Skipped = 2,
}
