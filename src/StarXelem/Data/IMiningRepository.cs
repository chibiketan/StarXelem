using StarXelem.Services.Mining;

namespace StarXelem.Data;

public interface IMiningRepository
{
    /// <summary>Charge les rochers, têtes, modules, gadgets et ports de vaisseau ; catalogue vide si la base n'existe pas.</summary>
    Task<MiningCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default);
}
