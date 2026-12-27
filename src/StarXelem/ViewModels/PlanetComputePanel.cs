namespace StarXelem.ViewModels;

/// <summary>État du panneau de calcul des rochers (maquette, section 6).</summary>
public enum PlanetComputePanel
{
    /// <summary>Tout est calculé pour la version chargée : pas de panneau.</summary>
    None,

    /// <summary>A : jamais calculé.</summary>
    ToCompute,

    /// <summary>B : calcul en cours, barre compacte en bas de la carte.</summary>
    Running,

    /// <summary>C : arrêté, une partie des minerais est finie.</summary>
    Stopped,

    /// <summary>D : les amas viennent d'une autre version du jeu.</summary>
    NewVersion,

    /// <summary>E : échec sur un minerai.</summary>
    Failed,

    /// <summary>F : aucun Data.p4k chargé.</summary>
    NoP4k,
}
