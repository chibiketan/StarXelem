using System.Globalization;
using Microsoft.EntityFrameworkCore;
using StarBreaker.Common;
using StarXelem.Services.Mining;

namespace StarXelem.Data;

public class MiningRepository : IMiningRepository
{
    private readonly IDbContextFactory _factory;

    public MiningRepository(IDbContextFactory factory)
    {
        _factory = factory;
    }

    public async Task<MiningCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_factory.DbPath))
        {
            return MiningCatalog.Empty;
        }
        await using var db = await _factory.CreateDbContextAsync();

        var globals = (await db.MiningGlobalParams.AsNoTracking().ToListAsync(cancellationToken))
            .ToDictionary(g => g.RecordId, g => new MiningGlobals(g.Name, g.PowerCapacityPerMass, g.DecayPerMass, g.ResistanceCurveFactor,
                g.InstabilityCurveFactor, g.DefaultVolume, g.CScuPerVolume, g.WasteDensity));
        var elements = (await db.MiningElements.AsNoTracking().ToListAsync(cancellationToken))
            .ToDictionary(e => e.RecordId, e => new MiningElement(e.RecordId, e.Name, e.ResourceRef, e.ResourceName, e.Density, e.Resistance, e.Instability, e.RefinedResourceRef));
        var compositions = await db.MiningCompositions.AsNoTracking().Include(c => c.Parts).ToDictionaryAsync(c => c.RecordId, cancellationToken);
        var statModifiers = (await db.MiningStatModifiers.AsNoTracking().ToListAsync(cancellationToken))
            .Select(m => (m.OwnerRecordId, Modifier: ToModifier(m)))
            .Where(m => m.Modifier is not null)
            .ToLookup(m => m.OwnerRecordId, m => m.Modifier!);

        var rocks = new List<MiningRock>();
        foreach (var rock in await db.MiningRocks.AsNoTracking().ToListAsync(cancellationToken))
        {
            // Sans paramètres globaux ni composition, aucun calcul n'est possible
            if (rock.GlobalParamsId is null || !globals.TryGetValue(rock.GlobalParamsId, out var rockGlobals)
                || !compositions.TryGetValue(rock.CompositionId, out var composition))
            {
                continue;
            }
            var parts = composition.Parts
                .OrderBy(p => p.Order)
                .Where(p => elements.ContainsKey(p.ElementId))
                .Select(p => new MiningCompositionPart(p.Order, elements[p.ElementId], p.MinPercentage, p.MaxPercentage, p.Probability, p.QualityScale))
                .ToList();
            rocks.Add(new MiningRock(rock.RecordId, rock.TechnicalName, rock.LocalizedName, rock.MiningKind, rock.Placement, rock.Rarity, rock.IsRcd,
                composition.Name, composition.MinimumDistinctElements, parts, rockGlobals));
        }

        var lasers = (await db.MiningLasers.AsNoTracking().ToListAsync(cancellationToken))
            .Select(l => new MiningLaser(l.RecordId, l.TechnicalName, l.LocalizedName, l.Size, l.RequiredTags, l.FracturePower, l.ExtractionPower,
                l.FractureOptimalRange, l.FractureMaxRange, l.ThrottleMinimum, l.ModuleSlots, l.ModuleSlotSize, statModifiers[l.RecordId].ToList()))
            .ToList();

        var modifiers = (await db.MiningModifiers.AsNoTracking().ToListAsync(cancellationToken))
            .Select(m => new MiningModifier(m.RecordId, m.TechnicalName, m.LocalizedName, m.Kind == "Gadget", m.Size, m.IsActive, m.Charges, m.Duration,
                statModifiers[m.RecordId].ToList()))
            .ToList();

        var ports = (await db.MiningShipPorts.AsNoTracking().ToListAsync(cancellationToken))
            .Select(p => new MiningShipPort(p.ShipGuid, p.MountPortPath, p.MountName, p.PortName, p.Size, p.PortTags, p.DefaultLaserId,
                p.DefaultModuleIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
            .ToList();

        // Presets de minage en vaisseau, et zones où ils sont placés
        var presetRocks = await db.MiningPresetRocks.AsNoTracking()
            .Where(p => p.GroupName == ShipMineablesGroup)
            .Select(p => new MiningPresetRock(p.PresetId, p.RockId, p.ShareInGroup, p.GlobalShare))
            .ToListAsync(cancellationToken);
        var areas = await LoadAreasAsync(db, presetRocks.Select(p => p.PresetId).ToHashSet(), cancellationToken);

        // Nom des vaisseaux visibles qui portent une tête (la liste « Tous les vaisseaux de minage »)
        var shipGuids = ports.Select(p => NormalizeGuid(p.ShipGuid)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var visibleShips = (await db.Ships.AsNoTracking().Where(s => s.IsVisible).Select(s => new { s.EntityClassGuid, s.LocalizedName, s.TechnicalName })
                .ToListAsync(cancellationToken))
            .Where(s => shipGuids.Contains(NormalizeGuid(s.EntityClassGuid)))
            .GroupBy(s => NormalizeGuid(s.EntityClassGuid), StringComparer.OrdinalIgnoreCase)
            .ToList();
        var shipNames = visibleShips.ToDictionary(g => g.Key, g => g.First().LocalizedName, StringComparer.OrdinalIgnoreCase);
        // Nom technique : regroupe les variantes d'un même modèle (meilleur loadout)
        var shipTechnicalNames = visibleShips.ToDictionary(g => g.Key, g => g.First().TechnicalName, StringComparer.OrdinalIgnoreCase);

        return new MiningCatalog(rocks, lasers, modifiers.Where(m => !m.IsGadget).ToList(), modifiers.Where(m => m.IsGadget).ToList(), ports,
            presetRocks, areas, shipNames, shipTechnicalNames);
    }

    /// <summary>Groupe des rochers à miner en vaisseau dans un preset.</summary>
    private const string ShipMineablesGroup = "SpaceShip_Mineables";

    /// <summary>
    /// Regroupe les fournisseurs de chaque preset par zone. La carte stellaire donne souvent l'étoile comme parent d'un lieu de minage (bases de minage,
    /// astéroïdes privés) : la zone est donc lue dans la chaîne des lieux portés par les conteneurs d'objets.
    /// </summary>
    private static async Task<List<MiningArea>> LoadAreasAsync(StarXelemDbContext db, HashSet<string> presetIds, CancellationToken cancellationToken)
    {
        var places = (await db.Locations.AsNoTracking().Select(l => new { l.CigGuid, l.NameLocalized, l.Type }).ToListAsync(cancellationToken))
            .GroupBy(l => NormalizeGuid(l.CigGuid), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (Name: g.First().NameLocalized, g.First().Type), StringComparer.OrdinalIgnoreCase);
        var presetNames = await db.MiningPresets.AsNoTracking()
            .Where(p => presetIds.Contains(p.RecordId))
            .ToDictionaryAsync(p => p.RecordId, p => p.Name, cancellationToken);
        var locations = await db.MiningLocations.AsNoTracking()
            .Where(l => presetIds.Contains(l.PresetId))
            .Select(l => new { l.PresetId, l.System, l.StarMapChain })
            .ToListAsync(cancellationToken);

        return locations
            .Select(l =>
            {
                var chain = l.StarMapChain.Split('/', StringSplitOptions.RemoveEmptyEntries)
                    .Select(id => places.TryGetValue(id, out var place)
                        ? (Id: (string?)id, Name: (string?)place.Name, Type: (string?)place.Type)
                        : (Id: id, Name: null, Type: null))
                    .Where(p => p.Name != null)
                    .ToList();
                var star = chain.FirstOrDefault(p => p.Type == "Star");
                var area = chain.LastOrDefault(p => p.Type is "Planet" or "Moon");
                if (area.Name == null)
                {
                    area = chain.FirstOrDefault(p => p.Type != "Star" && p.Type != "SolarSystem");
                }
                if (area.Name == null)
                {
                    area = star;
                }
                var systemName = star.Name ?? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(l.System);
                return (l.PresetId, l.System, SystemName: systemName, AreaId: area.Id, AreaName: area.Name ?? systemName, Kind: area.Type ?? string.Empty);
            })
            .GroupBy(l => (l.PresetId, l.System, l.AreaId))
            .Select(g =>
            {
                var first = g.First();
                return new MiningArea(first.PresetId, presetNames.GetValueOrDefault(first.PresetId) ?? first.PresetId, first.System, first.SystemName, first.AreaId, first.AreaName, first.Kind, g.Count());
            })
            .ToList();
    }

    private static string NormalizeGuid(string value)
    {
        try
        {
            return new CigGuid(value.Trim()).ToString();
        }
        catch (Exception)
        {
            return value.Trim();
        }
    }

    private static MiningStatModifier? ToModifier(MiningStatModifierEntity entity) =>
        Enum.TryParse<MiningStat>(entity.Stat, out var stat)
            ? new MiningStatModifier(stat, entity.Operation == "Multiply", entity.Value)
            : null;
}
