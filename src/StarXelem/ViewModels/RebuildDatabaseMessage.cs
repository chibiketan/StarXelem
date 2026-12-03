using CommunityToolkit.Mvvm.Messaging.Messages;

namespace StarXelem.ViewModels;

/// <summary>
/// Demande de reconstruction complète de la base locale (bouton des paramètres). La réponse vaut <c>true</c> si la base a été reconstruite
/// tout de suite, <c>false</c> si elle le sera au prochain chargement du Data.p4k (aucun fichier chargé pour l'instant).
/// </summary>
public sealed class RebuildDatabaseMessage : AsyncRequestMessage<bool>;
