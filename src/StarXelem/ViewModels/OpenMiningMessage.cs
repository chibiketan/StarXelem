namespace StarXelem.ViewModels;

/// <summary>
/// Demande d'ouverture de l'écran Minage sur une ressource : selfId du <c>ResourceType</c> raffiné que demande un blueprint (Savrilium, pas
/// Savrilium (Ore)).
/// </summary>
public sealed record OpenMiningMessage(string ResourceRef);
