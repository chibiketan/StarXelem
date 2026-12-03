using System.Globalization;
using System.IO;
using System.Text.Json;

using Avalonia.Threading;
using Microsoft.Extensions.Logging;

using StarXelem.Models;

namespace StarXelem.ViewModels;

public partial class ItemsTabViewModel
{
    private static readonly TimeSpan AutomationConnectionTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Lance un chargement complet sans intervention (option <c>--load-items</c>) et attend la fin de la résolution
    /// des emplacements. À appeler depuis le thread d'UI.
    /// </summary>
    /// <param name="reportPath">Fichier JSON où écrire le détail des objets, ou <c>null</c> pour ne rien écrire.</param>
    public async Task RunAutomatedLoadAsync(string? reportPath)
    {
        Dispatcher.UIThread.VerifyAccess();

        var deadline = DateTime.UtcNow + AutomationConnectionTimeout;
        while (!CanLoadItemList())
        {
            if (DateTime.UtcNow > deadline)
            {
                _logger.LogWarning("Chargement automatique abandonné : pas de connexion au jeu après {Timeout}", AutomationConnectionTimeout);
                return;
            }

            await Task.Delay(500);
        }

        if (LocationList == null || await LocationList is not { Count: > 0 })
        {
            ReloadLocationList();
            await LocationList!;
        }

        await LoadItemListCommand.ExecuteAsync(null);

        if (_locationResolutionTask != null)
        {
            await _locationResolutionTask;
        }

        _logger.LogInformation("Chargement automatique terminé : {Summary}", ResultSummary);

        if (reportPath != null && _unfilteredItemList != null)
        {
            await WriteItemsReportAsync(await _unfilteredItemList, reportPath);
        }
    }

    /// <summary>
    /// Sélectionne le premier objet affiché dont le nom technique contient <paramref name="technicalName"/> (option <c>--select-item</c>),
    /// en attendant que le tableau soit rempli. À appeler depuis le thread d'UI, après <see cref="RunAutomatedLoadAsync"/>.
    /// </summary>
    /// <returns><c>true</c> si un objet correspond.</returns>
    public async Task<bool> RunAutomatedSelectItemAsync(string technicalName)
    {
        Dispatcher.UIThread.VerifyAccess();

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            // Résultat filtré complet : le tableau se remplit par paquets et n'a pas encore toutes les lignes.
            var candidates = ItemList is { IsCompletedSuccessfully: true } list ? list.Result : [];

            // Un identifiant (geid) désigne un exemplaire précis, par exemple l'arme craftée parmi plusieurs du même modèle.
            var item = candidates.FirstOrDefault(candidate => candidate.Id.ToString(CultureInfo.InvariantCulture) == technicalName)
                       ?? candidates.FirstOrDefault(candidate =>
                           candidate.LocalTypeName?.Contains(technicalName, StringComparison.OrdinalIgnoreCase) == true);
            if (item != null)
            {
                SelectedItem = item;
                // Laisse aux valeurs lues à la demande (catégorie, données de craft) le temps d'arriver avant la capture.
                await item.EquipmentClass;
                return true;
            }

            await Task.Delay(200);
        }

        _logger.LogWarning("Aucun objet affiché ne correspond à {TechnicalName} ({Count} objets après filtres, liste {Status})", technicalName,
            ItemList is { IsCompletedSuccessfully: true } shown ? shown.Result.Count : -1, ItemList?.Status);
        return false;
    }

    private async Task WriteItemsReportAsync(IList<ItemViewModel> items, string path)
    {
        var itemsById = items.GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First());
        var rows = new List<object>(items.Count);

        foreach (var item in items)
        {
            var parentId = item.Edge?.End.HasEntityId == true ? item.Edge.End.EntityId : (ulong?)null;
            var parent = parentId is { } id ? itemsById.GetValueOrDefault(id) : null;

            var location = await GetLocationAsync(item);
            rows.Add(new
            {
                item.Id,
                Name = await GetNameAsync(item),
                Type = item.ItemType.ToString(),
                SubType = item.ItemSubType.ToString(),
                TechnicalName = item.LocalTypeName,
                item.ClassGuidCrc,
                Location = location.Name,
                LocationKind = location.Kind.ToString(),
                LocationId = location.Id,
                LocationCategory = item.LocationDisplay?.Category.ToString(),
                LocationDetail = item.LocationDisplay?.Detail,
                EdgeType = item.EdgeType?.ToString(),
                item.EdgeLocation,
                ParentId = parentId,
                ParentLoaded = parent != null,
                ParentClassGuidCrc = parent?.ClassGuidCrc,
                ParentTechnicalName = parent?.LocalTypeName,
                ParentType = parent?.ItemType.ToString(),
                OwnershipStatus = item.OwnershipStatus.ToString(),
                OwnershipTimestamp = item.OwnershipTimestamp
            });
        }

        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, rows, new JsonSerializerOptions { WriteIndented = false });
        _logger.LogInformation("Rapport des objets écrit : {Path}", path);
    }
}
