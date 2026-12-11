using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StarBreaker.Common;
using StarBreaker.DataCoreGenerated;
using StarXelem.Data;
using StarXelem.Services.Mining;

namespace StarXelem.Services;

/*
 * PHASE 11 : MINAGE
 * Formules et chemins des données : Documents/2026-12-08-ecran-minage-etape0-donnees.md.
 */
public partial class LocalDatabaseService
{
    private static readonly Regex s_rockNameRegex = new(
        @"^MineableRock_(?<placement>Asteroid|Surface)?(?<rarity>Common|Uncommon|Rare|Epic|Legendary)?",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Nom court → GUID des têtes, modules et supports de tête : les entrées de loadout désignent souvent un objet par son nom de classe,
    // et _componentGuidMap ne couvre que quelques types de composants.
    private Dictionary<string, CigGuid> _miningEntityGuidMap = new(StringComparer.OrdinalIgnoreCase);

    private async Task PopulateMiningAsync(StarXelemDbContext db, CancellationToken cancellationToken)
    {
        var start = Stopwatch.StartNew();
        _miningEntityGuidMap = new Dictionary<string, CigGuid>(StringComparer.OrdinalIgnoreCase);

        // 1. Paramètres globaux
        var globals = new Dictionary<string, MiningGlobalParamsEntity>();
        foreach (var record in await _p4kService.GetAllRecordsOfTypeAsync<MiningGlobalParams>(2).ConfigureAwait(false))
        {
            if (record.Data is not MiningGlobalParams g)
            {
                continue;
            }
            globals[g.selfId.ToString()] = new MiningGlobalParamsEntity
            {
                RecordId = g.selfId.ToString(),
                Name = StripRecordPrefix(record.RecordName) ?? record.RecordName,
                PowerCapacityPerMass = g.powerCapacityPerMass,
                DecayPerMass = g.decayPerMass,
                ResistanceCurveFactor = g.resistanceCurveFactor,
                InstabilityCurveFactor = g.mineableInstabilityParams?.instabilityCurveFactor ?? 1f,
                DefaultVolume = g.mineableExplosionParams?.defaultVolume ?? 0f,
                CScuPerVolume = g.cSCUPerVolume,
                OptimalWindowSize = g.optimalWindowSize,
                OptimalWindowFactor = g.optimalWindowFactor,
                OptimalWindowThinnessCurveFactor = g.optimalWindowThinnessCurveFactor,
                OptimalWindowMaxSize = g.optimalWindowMaxSize,
                WasteResourceRef = g.wasteResourceType?.selfId.ToString(),
                WasteDensity = GetDensity(g.wasteResourceType),
            };
        }
        cancellationToken.ThrowIfCancellationRequested();

        // 2. Éléments
        var elements = new Dictionary<string, MiningElementEntity>();
        foreach (var record in await _p4kService.GetAllRecordsOfTypeAsync<MineableElement>(3).ConfigureAwait(false))
        {
            if (record.Data is not MineableElement e)
            {
                continue;
            }
            var resourceName = e.resourceType is { } rt ? await _p4kService.GetLocaleValue(rt.displayName).ConfigureAwait(false) : null;
            elements[e.selfId.ToString()] = new MiningElementEntity
            {
                RecordId = e.selfId.ToString(),
                Name = StripRecordPrefix(record.RecordName) ?? record.RecordName,
                ResourceRef = e.resourceType?.selfId.ToString(),
                RefinedResourceRef = e.resourceType?.refinedVersion?.selfId.ToString(),
                ResourceName = resourceName ?? StripRecordPrefix(record.RecordName) ?? string.Empty,
                Density = GetDensity(e.resourceType),
                Resistance = e.elementResistance,
                Instability = e.elementInstability,
                OptimalWindowMidpoint = e.elementOptimalWindowMidpoint,
                OptimalWindowMidpointRandomness = e.elementOptimalWindowMidpointRandomness,
                OptimalWindowThinness = e.elementOptimalWindowThinness,
                ExplosionMultiplier = e.elementExplosionMultiplier,
                ClusterFactor = e.elementClusterFactor,
            };
        }
        cancellationToken.ThrowIfCancellationRequested();

        // 3. Compositions
        var compositions = new Dictionary<string, MiningCompositionEntity>();
        foreach (var record in await _p4kService.GetAllRecordsOfTypeAsync<MineableComposition>(2).ConfigureAwait(false))
        {
            if (record.Data is not MineableComposition c)
            {
                continue;
            }
            var composition = new MiningCompositionEntity
            {
                RecordId = c.selfId.ToString(),
                Name = StripRecordPrefix(record.RecordName) ?? record.RecordName,
                DepositName = await _p4kService.GetLocaleValue(c.depositName).ConfigureAwait(false) ?? c.depositName ?? string.Empty,
                MinimumDistinctElements = c.minimumDistinctElements,
            };
            var order = 0;
            foreach (var part in c.compositionArray ?? [])
            {
                var elementId = part?.mineableElement?.selfId.ToString();
                if (elementId is null || !elements.ContainsKey(elementId))
                {
                    _logger.LogWarning("Composition {Composition} : élément introuvable au palier {Order}", composition.Name, order);
                    order++;
                    continue;
                }
                composition.Parts.Add(new MiningCompositionPartEntity
                {
                    CompositionId = composition.RecordId,
                    Order = order++,
                    ElementId = elementId,
                    MinPercentage = part!.minPercentage,
                    MaxPercentage = part.maxPercentage,
                    Probability = part.probability,
                    CurveExponent = part.curveExponent,
                    QualityScale = part.qualityScale,
                });
            }
            compositions[composition.RecordId] = composition;
        }
        cancellationToken.ThrowIfCancellationRequested();

        // 4. Rochers (entités portant un MineableParams)
        var rocks = new Dictionary<string, MiningRockEntity>();
        await foreach (var record in _p4kService.GetAllEntityClassDefinitionFiltered(1, 2,
                           ec => ec.Components.OfType<MineableParams>().Any()).ConfigureAwait(false))
        {
            if (record.Data is not EntityClassDefinition ec || ec.Components.OfType<MineableParams>().FirstOrDefault() is not { } mp)
            {
                continue;
            }
            var technicalName = StripRecordPrefix(record.RecordName) ?? record.RecordName;
            if (IsTestOrTemplate(technicalName))
            {
                continue;
            }
            var compositionId = mp.composition?.selfId.ToString();
            if (compositionId is null || !compositions.TryGetValue(compositionId, out var composition))
            {
                _logger.LogWarning("Rocher {Rock} : composition introuvable", technicalName);
                continue;
            }
            var globalId = mp.globalParams?.selfId.ToString();
            var globalName = globalId is not null && globals.TryGetValue(globalId, out var gp) ? gp.Name : string.Empty;
            var match = s_rockNameRegex.Match(technicalName);
            rocks[ec.selfId.ToString()] = new MiningRockEntity
            {
                RecordId = ec.selfId.ToString(),
                TechnicalName = technicalName,
                LocalizedName = composition.DepositName,
                CompositionId = compositionId,
                GlobalParamsId = globalId is not null && globals.ContainsKey(globalId) ? globalId : null,
                MiningKind = MiningKindOf(globalName),
                MainElementId = composition.Parts.OrderBy(p => p.Order).FirstOrDefault()?.ElementId,
                Placement = match.Groups["placement"].Value,
                Rarity = match.Groups["rarity"].Value,
                IsRcd = technicalName.Contains("_rcd", StringComparison.OrdinalIgnoreCase),
            };
        }
        cancellationToken.ThrowIfCancellationRequested();

        // 5. Têtes, modules et gadgets
        var lasers = new List<MiningLaserEntity>();
        var modifiers = new List<MiningModifierEntity>();
        var statModifiers = new List<MiningStatModifierEntity>();
        await foreach (var record in _p4kService.GetAllEntityClassDefinitionFiltered(1, 3, IsMiningItem).ConfigureAwait(false))
        {
            if (record.Data is not EntityClassDefinition ec)
            {
                continue;
            }
            var attachDef = ec.Components.OfType<SAttachableComponentParams>().FirstOrDefault()?.AttachDef;
            if (attachDef is null)
            {
                continue;
            }
            var recordId = ec.selfId.ToString();
            var technicalName = StripRecordPrefix(record.RecordName) ?? record.RecordName;
            _miningEntityGuidMap[technicalName] = record.RecordId;
            var localizedName = await _p4kService.GetEntityClassName(ec).ConfigureAwait(false) ?? technicalName;

            if (attachDef.Type == EItemType.WeaponMining)
            {
                var laser = BuildLaser(ec, attachDef, recordId, technicalName, localizedName, statModifiers);
                if (laser is not null)
                {
                    lasers.Add(laser);
                }
                continue;
            }

            var attachable = ec.Components.OfType<EntityComponentAttachableModifierParams>().FirstOrDefault();
            if (attachable is null)
            {
                continue;
            }
            var isGadget = attachable.modifiers?.Any(m => m is ItemMineableRockModifierParams) == true;
            if (attachDef.Type == EItemType.Gadget && !isGadget)
            {
                // Gadget sans effet sur un rocher (outil FPS…)
                continue;
            }
            var modifier = new MiningModifierEntity
            {
                RecordId = recordId,
                TechnicalName = technicalName,
                LocalizedName = localizedName,
                Kind = isGadget ? "Gadget" : "Module",
                Size = attachDef.Size,
                IsActive = attachable.activationMethod == ActivationMethod.ActivateOnDemand,
                Charges = attachable.charges,
            };
            var statCountBefore = statModifiers.Count;
            foreach (var m in attachable.modifiers ?? [])
            {
                switch (m)
                {
                    // ItemMineableRockModifierParams dérive d'ItemMiningModifierParams : même lecture
                    case ItemMiningModifierParams mining:
                        AddLaserModifiers(recordId, mining.MiningLaserModifier, statModifiers);
                        modifier.Duration = MaxLifetime(modifier.Duration, mining.modifierLifetime);
                        break;
                    case ItemWeaponModifiersParams weapon:
                        var multiplier = weapon.weaponModifier?.weaponStats?.damageMultiplier ?? 1f;
                        if (multiplier != 1f && multiplier != 0f)
                        {
                            statModifiers.Add(new MiningStatModifierEntity
                            {
                                OwnerRecordId = recordId,
                                Stat = weapon.fireActionIndex == 1 ? "ExtractionPower" : "FracturePower",
                                Operation = "Multiply",
                                Value = multiplier,
                            });
                        }
                        modifier.Duration = MaxLifetime(modifier.Duration, weapon.modifierLifetime);
                        break;
                    case MiningFilterItemModifierParams filter:
                        AddStatModifier(recordId, "InertFilter", filter.filterParams?.filterModifier, statModifiers);
                        modifier.Duration = MaxLifetime(modifier.Duration, filter.modifierLifetime);
                        break;
                }
            }
            if (statModifiers.Count == statCountBefore)
            {
                // Sans aucun modificateur de minage (modèles, consommables, objets de test) : sans effet sur le calcul
                continue;
            }
            if (!modifier.IsActive)
            {
                modifier.Duration = null;
            }
            modifiers.Add(modifier);
        }
        cancellationToken.ThrowIfCancellationRequested();

        // 6. Ports de tête des vaisseaux, à partir du loadout par défaut. Les supports (tourelle, bras, nacelle) sont les objets qui offrent
        //    un port de tête.
        await foreach (var record in _p4kService.GetAllEntityClassDefinitionFiltered(1, 2, HasMiningHeadPort).ConfigureAwait(false))
        {
            _miningEntityGuidMap[StripRecordPrefix(record.RecordName) ?? record.RecordName] = record.RecordId;
        }
        var shipPorts = await BuildMiningShipPortsAsync(db, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        // 7. Presets de fournisseurs qui contiennent des rochers
        var presets = new Dictionary<string, MiningPresetEntity>();
        foreach (var record in await _p4kService.GetAllRecordsOfTypeAsync<HarvestableProviderPreset>(3).ConfigureAwait(false))
        {
            if (record.Data is not HarvestableProviderPreset hpp)
            {
                continue;
            }
            var preset = new MiningPresetEntity
            {
                RecordId = hpp.selfId.ToString(),
                Name = StripRecordPrefix(record.RecordName) ?? record.RecordName,
                TotalGroupProbability = hpp.harvestableGroups?.Sum(g => g?.groupProbability ?? 0f) ?? 0f,
            };
            foreach (var group in hpp.harvestableGroups ?? [])
            {
                if (group?.harvestables is not { Length: > 0 } harvestables)
                {
                    continue;
                }
                var groupTotal = harvestables.Sum(h => h?.relativeProbability ?? 0f);
                foreach (var h in harvestables)
                {
                    var entityId = (h?.harvestable?.entityClass ?? h?.harvestableEntityClass)?.selfId.ToString();
                    if (entityId is null || !rocks.ContainsKey(entityId))
                    {
                        continue;
                    }
                    var shareInGroup = groupTotal > 0 ? h!.relativeProbability / groupTotal : 0f;
                    preset.Rocks.Add(new MiningPresetRockEntity
                    {
                        PresetId = preset.RecordId,
                        RockId = entityId,
                        GroupName = group.groupName ?? string.Empty,
                        GroupProbability = group.groupProbability,
                        RelativeProbability = h!.relativeProbability,
                        ShareInGroup = shareInGroup,
                        GlobalShare = preset.TotalGroupProbability > 0 ? group.groupProbability / preset.TotalGroupProbability * shareInGroup : 0f,
                    });
                }
            }
            if (preset.Rocks.Count > 0)
            {
                presets[preset.RecordId] = preset;
            }
        }
        cancellationToken.ThrowIfCancellationRequested();

        // 8. Lieux : fournisseurs placés dans les conteneurs d'objets du p4k
        var scan = Stopwatch.StartNew();
        var (providers, stats) = HarvestableProviderScanner.Scan(_p4kService.RawP4kFile, cancellationToken: cancellationToken);
        var locations = new List<MiningLocationEntity>();
        foreach (var p in providers)
        {
            var presetId = NormalizeGuid(p.PresetId);
            if (presetId is null || !presets.ContainsKey(presetId))
            {
                continue;
            }
            locations.Add(new MiningLocationEntity
            {
                System = p.System,
                StarMapObjectId = NormalizeGuid(p.StarMapRecordId),
                StarMapChain = string.Join('/', p.StarMapChain.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(NormalizeGuid).OfType<string>()),
                ContainerPath = p.ContainerPath,
                EntityName = p.EntityName,
                PresetId = presetId,
                X = p.X,
                Y = p.Y,
                Z = p.Z,
            });
        }
        _logger.LogInformation("Conteneurs d'objets : {Providers} fournisseurs, {Kept} retenus ; {Opened}/{Indexed} socpak ouverts en {Elapsed} ms",
            providers.Count, locations.Count, stats.SocpakOpened, stats.SocpakIndexed, scan.ElapsedMilliseconds);

        db.ChangeTracker.AutoDetectChangesEnabled = false;
        db.MiningGlobalParams.AddRange(globals.Values);
        db.MiningElements.AddRange(elements.Values);
        db.MiningCompositions.AddRange(compositions.Values);
        db.MiningRocks.AddRange(rocks.Values);
        db.MiningLasers.AddRange(lasers);
        db.MiningModifiers.AddRange(modifiers);
        db.MiningStatModifiers.AddRange(statModifiers);
        db.MiningShipPorts.AddRange(shipPorts);
        db.MiningPresets.AddRange(presets.Values);
        db.MiningLocations.AddRange(locations);
        db.ChangeTracker.AutoDetectChangesEnabled = true;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        db.ChangeTracker.Clear();

        _logger.LogInformation(
            "Minage : {Elements} éléments, {Compositions} compositions, {Rocks} rochers, {Lasers} têtes, {Modifiers} modules et gadgets, "
            + "{Ports} ports de vaisseau, {Presets} presets, {Locations} lieux en {Elapsed} ms",
            elements.Count, compositions.Count, rocks.Count, lasers.Count, modifiers.Count, shipPorts.Count, presets.Count, locations.Count,
            start.ElapsedMilliseconds);
        _miningEntityGuidMap = new Dictionary<string, CigGuid>(StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<SItemPortDef> MiningHeadPorts(EntityClassDefinition? ec) =>
        ec?.Components.OfType<SItemPortContainerComponentParams>().FirstOrDefault()?.Ports?
            .Where(p => p is not null && p.MaxSize >= 1 && p.Types?.Any(t => t?.Type == EItemType.WeaponMining) == true)
        ?? [];

    private static bool HasMiningHeadPort(EntityClassDefinition? ec) => MiningHeadPorts(ec).Any();

    private static bool IsMiningItem(EntityClassDefinition ec)
    {
        var type = ec.Components.OfType<SAttachableComponentParams>().FirstOrDefault()?.AttachDef?.Type;
        return type is EItemType.WeaponMining or EItemType.MiningModifier or EItemType.Gadget;
    }

    private static bool IsTestOrTemplate(string name) =>
        name.Contains("test", StringComparison.OrdinalIgnoreCase) || name.Contains("template", StringComparison.OrdinalIgnoreCase);

    private static string MiningKindOf(string globalParamsName) => globalParamsName switch
    {
        _ when globalParamsName.EndsWith("Ship", StringComparison.OrdinalIgnoreCase) => "Ship",
        _ when globalParamsName.Contains("GroundVehicle", StringComparison.OrdinalIgnoreCase) => "GroundVehicle",
        _ when globalParamsName.Contains("Fps", StringComparison.OrdinalIgnoreCase) => "Fps",
        _ => "Other",
    };

    private static string? NormalizeGuid(string? guid)
    {
        if (string.IsNullOrEmpty(guid))
        {
            return null;
        }
        try
        {
            return new CigGuid(guid).ToString();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Densité d'une ressource en g/cm³, 0 si elle n'est pas exprimée dans cette unité.</summary>
    private static float GetDensity(ResourceType? resource) =>
        (resource?.densityType as ResourceTypeDensity)?.densityUnit is GramsPerCubicCentimeter g ? g.gramsPerCubicCentimeter : 0f;

    private static float? MaxLifetime(float? current, ItemModifierLifetime? lifetime) =>
        lifetime is ItemModifierTimedLife timed && timed.lifetime > 0 ? Math.Max(current ?? 0f, timed.lifetime) : current;

    private static void AddLaserModifiers(string ownerId, MiningLaserModifiers? m, List<MiningStatModifierEntity> target)
    {
        if (m is null)
        {
            return;
        }
        AddStatModifier(ownerId, "Resistance", m.resistanceModifier, target);
        AddStatModifier(ownerId, "Instability", m.laserInstability, target);
        AddStatModifier(ownerId, "OptimalWindowSize", m.optimalChargeWindowSizeModifier, target);
        AddStatModifier(ownerId, "OptimalChargeRate", m.optimalChargeWindowRateModifier, target);
        AddStatModifier(ownerId, "OverchargeRate", m.catastrophicChargeWindowRateModifier, target);
        AddStatModifier(ownerId, "ShatterDamage", m.shatterdamageModifier, target);
        AddStatModifier(ownerId, "ClusterFactor", m.clusterFactorModifier, target);
    }

    /// <summary>
    /// Ajoute un modificateur s'il a un effet : un <c>FloatModifierMultiplicative</c> de valeur v devient le facteur 1 + v/100,
    /// un <c>FloatModifierAdditive</c> garde sa valeur.
    /// </summary>
    private static void AddStatModifier(string ownerId, string stat, FloatModifier? modifier, List<MiningStatModifierEntity> target)
    {
        switch (modifier)
        {
            case FloatModifierMultiplicative mul when mul.value != 0f:
                target.Add(new MiningStatModifierEntity { OwnerRecordId = ownerId, Stat = stat, Operation = "Multiply", Value = 1f + mul.value / 100f });
                break;
            case FloatModifierAdditive add when add.value != 0f:
                target.Add(new MiningStatModifierEntity { OwnerRecordId = ownerId, Stat = stat, Operation = "Add", Value = add.value });
                break;
        }
    }

    private MiningLaserEntity? BuildLaser(EntityClassDefinition ec, SItemDefinition attachDef, string recordId, string technicalName,
        string localizedName, List<MiningStatModifierEntity> statModifiers)
    {
        var weapon = ec.Components.OfType<SCItemWeaponComponentParams>().FirstOrDefault();
        var beams = weapon?.fireActions?.OfType<SWeaponActionFireBeamParams>().ToList() ?? [];
        var fracture = beams.FirstOrDefault(b => b.beamGroup?.tractorBeam != true);
        var extraction = beams.FirstOrDefault(b => b.beamGroup?.tractorBeam == true);
        if (fracture is null)
        {
            _logger.LogWarning("Tête {Laser} : aucun faisceau de fracture", technicalName);
            return null;
        }

        var miningParams = ec.Components.OfType<SEntityComponentMiningLaserParams>().FirstOrDefault();
        AddLaserModifiers(recordId, miningParams?.miningLaserModifiers, statModifiers);
        AddStatModifier(recordId, "InertFilter", miningParams?.filterParams?.filterModifier, statModifiers);

        var modulePorts = ec.Components.OfType<SItemPortContainerComponentParams>().FirstOrDefault()?.Ports?
            .Where(p => p?.Types?.Any(t => t?.Type == EItemType.MiningModifier) == true)
            .ToList() ?? [];

        return new MiningLaserEntity
        {
            RecordId = recordId,
            TechnicalName = technicalName,
            LocalizedName = localizedName,
            Size = attachDef.Size,
            Grade = attachDef.Grade,
            RequiredTags = attachDef.RequiredTags ?? string.Empty,
            FracturePower = (fracture.damagePerSecond as DamageInfo)?.DamageEnergy ?? 0f,
            FractureOptimalRange = fracture.fullDamageRange,
            FractureMaxRange = fracture.zeroDamageRange,
            ExtractionPower = (extraction?.damagePerSecond as DamageInfo)?.DamageEnergy ?? 0f,
            ExtractionOptimalRange = extraction?.fullDamageRange ?? 0f,
            ExtractionMaxRange = extraction?.zeroDamageRange ?? 0f,
            ThrottleMinimum = miningParams?.throttleMinimum ?? 0f,
            ModuleSlots = modulePorts.Count,
            ModuleSlotSize = modulePorts.Count > 0 ? modulePorts.Max(p => p.MaxSize) : 0,
        };
    }

    /// <summary>
    /// Repère, dans le loadout par défaut des vaisseaux qui portent une tête de minage, l'objet (tourelle, nacelle) qui offre le port de tête :
    /// taille, tags, tête et modules d'origine.
    /// </summary>
    private async Task<List<MiningShipPortEntity>> BuildMiningShipPortsAsync(StarXelemDbContext db, CancellationToken cancellationToken)
    {
        var result = new List<MiningShipPortEntity>();
        var shipGuids = await db.ShipLoadoutEntries.AsNoTracking()
            .Where(e => e.ComponentType == "WeaponMining")
            .Select(e => e.ShipGuid)
            .Distinct()
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        foreach (var shipGuid in shipGuids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var guid = new CigGuid(shipGuid);
                var record = await _p4kService.GetEntityType(Crc32c.FromSpan(MemoryMarshal.Cast<CigGuid, byte>([guid]))).ConfigureAwait(false);
                if (record?.Data is not EntityClassDefinition)
                {
                    continue;
                }
                record = (await _p4kService.EnsureRecordsDepthAsync([record], 3).ConfigureAwait(false)).First();
                var ship = (EntityClassDefinition)record.Data;
                var loadout = ship.Components.OfType<SEntityComponentDefaultLoadoutParams>().FirstOrDefault()?.loadout;
                await VisitMiningMountsAsync(shipGuid, loadout, "", result).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Ports de minage du vaisseau {ShipGuid} illisibles", shipGuid);
            }
        }
        return result;
    }

    private async Task VisitMiningMountsAsync(string shipGuid, SItemPortLoadoutBaseParams? loadout, string path, List<MiningShipPortEntity> result)
    {
        if (loadout is not SItemPortLoadoutManualParams manual)
        {
            return;
        }
        foreach (var entry in manual.entries ?? [])
        {
            if (entry is null)
            {
                continue;
            }
            var entryPath = path.Length == 0 ? entry.itemPortName : path + "/" + entry.itemPortName;
            var (mount, mountId, mountName) = await ResolveLoadoutEntityAsync(entry).ConfigureAwait(false);

            foreach (var port in MiningHeadPorts(mount))
            {
                var laserEntry = (entry.loadout as SItemPortLoadoutManualParams)?.entries?
                    .FirstOrDefault(e => string.Equals(e?.itemPortName, port.Name, StringComparison.OrdinalIgnoreCase));
                string? laserId = null;
                var moduleIds = new List<string>();
                if (laserEntry is not null)
                {
                    EntityClassDefinition? child;
                    (child, laserId, _) = await ResolveLoadoutEntityAsync(laserEntry).ConfigureAwait(false);
                    if (HasMiningHeadPort(child))
                    {
                        // Le port reçoit un autre support (bras du Golem → nacelle) : c'est le port de ce support qui compte
                        continue;
                    }
                    foreach (var moduleEntry in (laserEntry.loadout as SItemPortLoadoutManualParams)?.entries ?? [])
                    {
                        if (moduleEntry is not null && (await ResolveLoadoutEntityAsync(moduleEntry).ConfigureAwait(false)).RecordId is { } moduleId)
                        {
                            moduleIds.Add(moduleId);
                        }
                    }
                }
                result.Add(new MiningShipPortEntity
                {
                    ShipGuid = shipGuid,
                    MountPortPath = entryPath,
                    MountRecordId = mountId,
                    MountName = (mount is null ? null : await _p4kService.GetEntityClassName(mount).ConfigureAwait(false)) is { Length: > 0 } displayName
                        ? displayName
                        : mountName ?? string.Empty,
                    PortName = port.Name ?? string.Empty,
                    Size = port.MaxSize,
                    PortTags = port.PortTags ?? string.Empty,
                    DefaultLaserId = laserId,
                    DefaultModuleIds = string.Join(",", moduleIds),
                });
            }

            await VisitMiningMountsAsync(shipGuid, entry.loadout, entryPath, result).ConfigureAwait(false);
        }
    }

    /// <summary>Entité d'une entrée de loadout (par nom de classe ou par référence), son RecordId et son nom technique.</summary>
    private async Task<(EntityClassDefinition? Entity, string? RecordId, string? TechnicalName)> ResolveLoadoutEntityAsync(SItemPortLoadoutEntryParams entry)
    {
        CigGuid guid = default;
        if (string.IsNullOrEmpty(entry.entityClassName)
            || (!_miningEntityGuidMap.TryGetValue(entry.entityClassName, out guid) && !_componentGuidMap.TryGetValue(entry.entityClassName, out guid)))
        {
            guid = entry.entityClassReference?.selfId ?? default;
        }
        if (guid == default)
        {
            return (null, null, entry.entityClassName);
        }
        var record = await _p4kService.GetEntityType(Crc32c.FromSpan(MemoryMarshal.Cast<CigGuid, byte>([guid])), 2).ConfigureAwait(false);
        return (record?.Data as EntityClassDefinition ?? entry.entityClassReference, guid.ToString(),
            StripRecordPrefix(record?.RecordName) ?? entry.entityClassName);
    }
}
