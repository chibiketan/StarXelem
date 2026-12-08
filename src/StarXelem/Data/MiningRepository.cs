using Microsoft.EntityFrameworkCore;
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
            .ToDictionary(e => e.RecordId, e => new MiningElement(e.RecordId, e.Name, e.ResourceRef, e.ResourceName, e.Density, e.Resistance, e.Instability));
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

        return new MiningCatalog(rocks, lasers, modifiers.Where(m => !m.IsGadget).ToList(), modifiers.Where(m => m.IsGadget).ToList(), ports);
    }

    private static MiningStatModifier? ToModifier(MiningStatModifierEntity entity) =>
        Enum.TryParse<MiningStat>(entity.Stat, out var stat)
            ? new MiningStatModifier(stat, entity.Operation == "Multiply", entity.Value)
            : null;
}
