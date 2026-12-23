namespace StarXelem.ViewModels;

/// <summary>Demande d'ouverture de la carte de Nyx I sur un minerai : clé de la carte (<c>savrilium</c>, <c>gold</c>…).</summary>
public sealed record OpenPlanetMapMessage(string MineralKey);
