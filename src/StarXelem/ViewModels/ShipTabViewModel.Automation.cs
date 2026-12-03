using System.IO;
using System.Text.Json;

using Avalonia.Threading;

namespace StarXelem.ViewModels;

public partial class ShipTabViewModel
{
    private static readonly TimeSpan AutomationConnectionTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Lance un chargement complet de la flotte sans intervention (option <c>--load-ships</c>).
    /// À appeler depuis le thread d'UI.
    /// </summary>
    /// <param name="reportPath">Fichier JSON où écrire le détail des vaisseaux, ou <c>null</c> pour ne rien écrire.</param>
    /// <returns><c>true</c> si le chargement a eu lieu, <c>false</c> si la connexion au jeu n'est pas disponible.</returns>
    public async Task<bool> RunAutomatedLoadAsync(string? reportPath)
    {
        Dispatcher.UIThread.VerifyAccess();

        var deadline = DateTime.UtcNow + AutomationConnectionTimeout;
        while (!LoadShipListCommand.CanExecute(null))
        {
            if (DateTime.UtcNow > deadline)
            {
                return false;
            }

            await Task.Delay(500);
        }

        await LoadShipListCommand.ExecuteAsync(null);

        if (reportPath != null && Spaceships != null)
        {
            await WriteShipsReportAsync(await Spaceships, reportPath);
        }

        return true;
    }

    /// <summary>
    /// Ouvre la fiche loadout du premier vaisseau dont le nom ou le modèle contient <paramref name="shipName"/> (option <c>--open-loadout</c>)
    /// et attend la fin du chargement de son loadout. À appeler depuis le thread d'UI, après <see cref="RunAutomatedLoadAsync"/>.
    /// </summary>
    /// <returns><c>true</c> si un vaisseau correspond.</returns>
    public async Task<bool> RunAutomatedOpenLoadoutAsync(string shipName)
    {
        Dispatcher.UIThread.VerifyAccess();

        // Le tableau se remplit par paquets de 20 et la liste de gauche de la fiche en est une copie : ouverte trop tôt, elle ne
        // montrerait qu'une partie de la flotte (20 ou 40 vaisseaux sur 62).
        var displayDeadline = DateTime.UtcNow + AutomationConnectionTimeout;
        while ((IsFiltering || DisplayedShips.Count != FilteredCount) && DateTime.UtcNow < displayDeadline)
        {
            await Task.Delay(100);
        }

        // Un nom de modèle exact l'emporte : sinon « RSI Aurora Mk II » ouvrait le premier vaisseau dont le nom personnalisé le contenait.
        var ship = _allShips.FirstOrDefault(s => s.Shipname.Equals(shipName, StringComparison.CurrentCultureIgnoreCase))
                   ?? _allShips.FirstOrDefault(s => s.Name.Contains(shipName, StringComparison.CurrentCultureIgnoreCase)
                                                    || s.Shipname.Contains(shipName, StringComparison.CurrentCultureIgnoreCase));
        if (ship == null)
        {
            return false;
        }

        OpenLoadout(ship);
        var deadline = DateTime.UtcNow + AutomationConnectionTimeout;
        while (LoadoutDetail is { IsLoadingLoadout: true } && DateTime.UtcNow < deadline)
        {
            await Task.Delay(200);
        }

        return true;
    }

    private static async Task WriteShipsReportAsync(IEnumerable<Models.SpaceshipModel> ships, string path)
    {
        var rows = ships.Select(ship => new
        {
            ship.Shipname,
            State = ship.State.ToString(),
            Raw = ship.Location,
            Kind = ship.ResolvedLocation?.Kind.ToString(),
            ship.ResolvedLocation?.Id,
            ship.ResolvedLocation?.Name,
            ship.IsPorte,
            ship.IsLocationTypeLocation,
            ship.IsLocationTypeHangar,
            ship.IsLocationTypeId,
            ship.IsLocationTypeOther,
            ship.IsEmptyLocation
        }).ToList();

        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, rows);
    }
}
