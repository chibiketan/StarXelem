using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;

namespace StarXelem.Data;

public class StarXelemDbContext : DbContext
{
    public StarXelemDbContext(DbContextOptions<StarXelemDbContext> options) : base(options) { }

    public DbSet<ShipEntity> Ships => Set<ShipEntity>();
    public DbSet<MissionEntity> Missions => Set<MissionEntity>();
    public DbSet<ManufacturerEntity> Manufacturers => Set<ManufacturerEntity>();
    public DbSet<MissionShipRequirementEntity> MissionShipRequirements => Set<MissionShipRequirementEntity>();
    public DbSet<MissionShipSpawnEntity> MissionShipSpawns => Set<MissionShipSpawnEntity>();
    public DbSet<MissionShipSpawnShipEntity> MissionShipSpawnShips => Set<MissionShipSpawnShipEntity>();
    public DbSet<MissionShipSpawnTagEntity> MissionShipSpawnTags => Set<MissionShipSpawnTagEntity>();
    public DbSet<TagEntity> Tags => Set<TagEntity>();
    public DbSet<ShipTagEntity> ShipTags => Set<ShipTagEntity>();
    public DbSet<ActorEntity> Actors => Set<ActorEntity>();
    public DbSet<MissionCategoryEntity> MissionCategories => Set<MissionCategoryEntity>();
    public DbSet<ContractGeneratorEntity> ContractGenerators => Set<ContractGeneratorEntity>();
    public DbSet<MissionRewardEntity> MissionRewards => Set<MissionRewardEntity>();
    public DbSet<MissionRequiredTagEntity> MissionRequiredTags => Set<MissionRequiredTagEntity>();
    public DbSet<MissionCompletionTagEntity> MissionCompletionTags => Set<MissionCompletionTagEntity>();
    public DbSet<MissionBlueprintPoolEntity> MissionBlueprintPools => Set<MissionBlueprintPoolEntity>();
    public DbSet<MissionBlueprintEntryEntity> MissionBlueprintEntries => Set<MissionBlueprintEntryEntity>();
    public DbSet<BlueprintEntity> Blueprints => Set<BlueprintEntity>();
    public DbSet<BlueprintRecipeCostEntity> BlueprintRecipeCosts => Set<BlueprintRecipeCostEntity>();

    public DbSet<BlueprintModifierEntity> BlueprintModifiers => Set<BlueprintModifierEntity>();

    public DbSet<ScItemEntity> ScItems => Set<ScItemEntity>();
    public DbSet<ScItemTagEntity> ScItemTags => Set<ScItemTagEntity>();
    public DbSet<FpsWeaponEntity> FpsWeapons => Set<FpsWeaponEntity>();
    public DbSet<LocationEntity> Locations => Set<LocationEntity>();
    public DbSet<LocaleEntry> LocaleEntries => Set<LocaleEntry>();
    public DbSet<ResourceEntity> Resources => Set<ResourceEntity>();
    public DbSet<ShipLoadoutEntryEntity> ShipLoadoutEntries => Set<ShipLoadoutEntryEntity>();
    public DbSet<MissionObjectiveEntity> MissionObjectives => Set<MissionObjectiveEntity>();
    public DbSet<MissionPrerequisiteEntity> MissionPrerequisites => Set<MissionPrerequisiteEntity>();
    public DbSet<MissionTokenEntity> MissionTokens => Set<MissionTokenEntity>();
    public DbSet<MineralSignatureEntity> MineralSignatures => Set<MineralSignatureEntity>();

    // Minage
    public DbSet<MiningGlobalParamsEntity> MiningGlobalParams => Set<MiningGlobalParamsEntity>();
    public DbSet<MiningElementEntity> MiningElements => Set<MiningElementEntity>();
    public DbSet<MiningCompositionEntity> MiningCompositions => Set<MiningCompositionEntity>();
    public DbSet<MiningCompositionPartEntity> MiningCompositionParts => Set<MiningCompositionPartEntity>();
    public DbSet<MiningRockEntity> MiningRocks => Set<MiningRockEntity>();
    public DbSet<MiningLaserEntity> MiningLasers => Set<MiningLaserEntity>();
    public DbSet<MiningModifierEntity> MiningModifiers => Set<MiningModifierEntity>();
    public DbSet<MiningStatModifierEntity> MiningStatModifiers => Set<MiningStatModifierEntity>();
    public DbSet<MiningShipPortEntity> MiningShipPorts => Set<MiningShipPortEntity>();
    public DbSet<MiningPresetEntity> MiningPresets => Set<MiningPresetEntity>();
    public DbSet<MiningPresetRockEntity> MiningPresetRocks => Set<MiningPresetRockEntity>();
    public DbSet<MiningLocationEntity> MiningLocations => Set<MiningLocationEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ShipEntity>().HasIndex(s => s.Crc32);
        modelBuilder.Entity<ScItemEntity>().HasIndex(s => s.Crc32);
        modelBuilder.Entity<BlueprintEntity>().HasIndex(b => b.Crc32);
        modelBuilder.Entity<ResourceEntity>().HasIndex(r => r.Crc32);

        modelBuilder.Entity<LocaleEntry>()
            .HasIndex(l => l.Key)
            .IsUnique();
        
        modelBuilder.Entity<MissionShipRequirementEntity>()
            .HasOne(msr => msr.Mission)
            .WithMany(m => m.ShipRequirements)
            .HasForeignKey(msr => msr.MissionId)
            .OnDelete(DeleteBehavior.Cascade);
        
        modelBuilder.Entity<MissionShipRequirementEntity>()
            .HasOne(msr => msr.Ship)
            .WithMany(s => s.MissionRequirements)
            .HasForeignKey(msr => msr.ShipGuid)
            .OnDelete(DeleteBehavior.Cascade);
        
        modelBuilder.Entity<MissionShipSpawnEntity>()
            .HasOne(mss => mss.Mission)
            .WithMany(m => m.ShipSpawns)
            .HasForeignKey(mss => mss.MissionId)
            .OnDelete(DeleteBehavior.Cascade);
        
        modelBuilder.Entity<MissionShipSpawnShipEntity>()
            .HasOne(msss => msss.SpawnRule)
            .WithMany()
            .HasForeignKey(msss => msss.MissionShipSpawnId)
            .OnDelete(DeleteBehavior.Cascade);
        
        modelBuilder.Entity<MissionShipSpawnShipEntity>()
            .HasOne(msss => msss.Ship)
            .WithMany()
            .HasForeignKey(msss => msss.ShipGuid)
            .OnDelete(DeleteBehavior.Cascade);
        
        modelBuilder.Entity<ShipEntity>()
            .HasOne(s => s.Manufacturer)
            .WithMany(m => m.Ships)
            .HasForeignKey(s => s.ManufacturerId)
            .OnDelete(DeleteBehavior.Restrict);
        
        modelBuilder.Entity<ShipTagEntity>()
            .HasKey(st => new { st.ShipGuid, st.TagSelfId });
        
        modelBuilder.Entity<ShipTagEntity>()
            .HasOne(st => st.Ship)
            .WithMany(s => s.ShipTags)
            .HasForeignKey(st => st.ShipGuid)
            .OnDelete(DeleteBehavior.Cascade);
        
        modelBuilder.Entity<ShipTagEntity>()
            .HasOne(st => st.Tag)
            .WithMany(t => t.ShipTags)
            .HasForeignKey(st => st.TagSelfId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MissionShipSpawnTagEntity>()
            .HasOne(mst => mst.SpawnRule)
            .WithMany(s => s.Tags)
            .HasForeignKey(mst => mst.MissionShipSpawnId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MissionShipSpawnTagEntity>()
            .HasOne(mst => mst.Tag)
            .WithMany()
            .HasForeignKey(mst => mst.TagSelfId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MissionEntity>()
            .HasOne(m => m.Generator)
            .WithMany(cg => cg.Missions)
            .HasForeignKey(m => m.GeneratorId)
            .OnDelete(DeleteBehavior.Cascade);

        // Rewards
        modelBuilder.Entity<MissionRewardEntity>()
            .HasOne(r => r.Mission)
            .WithMany(m => m.Rewards)
            .HasForeignKey(r => r.MissionId)
            .OnDelete(DeleteBehavior.Cascade);

        // Blueprint pools
        modelBuilder.Entity<MissionBlueprintPoolEntity>()
            .HasOne(p => p.Mission)
            .WithMany(m => m.BlueprintPools)
            .HasForeignKey(p => p.MissionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MissionBlueprintEntryEntity>()
            .HasOne(e => e.Pool)
            .WithMany(p => p.Entries)
            .HasForeignKey(e => e.PoolId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MissionBlueprintEntryEntity>()
            .HasOne(e => e.Blueprint)
            .WithMany()
            .HasForeignKey(e => e.BlueprintId)
            .OnDelete(DeleteBehavior.Restrict);

        // Blueprint costs
        modelBuilder.Entity<BlueprintRecipeCostEntity>()
            .HasOne(c => c.Blueprint)
            .WithMany(b => b.Costs)
            .HasForeignKey(c => c.BlueprintId)
            .OnDelete(DeleteBehavior.Cascade);

        // Blueprint modifiers
        modelBuilder.Entity<BlueprintModifierEntity>()
            .HasOne(m => m.Cost)
            .WithMany(c => c.Modifiers)
            .HasForeignKey(m => m.CostId)
            .OnDelete(DeleteBehavior.Cascade);

        // Mission <-> Contractor
        modelBuilder.Entity<MissionEntity>()
            .HasOne(m => m.Contractor)
            .WithMany(a => a.Missions)
            .HasForeignKey(m => m.ContractorId)
            .OnDelete(DeleteBehavior.Restrict);

        // Mission <-> Category
        modelBuilder.Entity<MissionEntity>()
            .HasOne(m => m.Category)
            .WithMany(c => c.Missions)
            .HasForeignKey(m => m.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        // Mission -> RequiredTags
        modelBuilder.Entity<MissionRequiredTagEntity>()
            .HasOne(rt => rt.Mission)
            .WithMany(m => m.RequiredTags)
            .HasForeignKey(rt => rt.MissionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MissionRequiredTagEntity>()
            .HasOne(rt => rt.Tag)
            .WithMany()
            .HasForeignKey(rt => rt.TagSelfId)
            .OnDelete(DeleteBehavior.Cascade);

        // Mission -> CompletionTags
        modelBuilder.Entity<MissionCompletionTagEntity>()
            .HasOne(ct => ct.Mission)
            .WithMany(m => m.CompletionTags)
            .HasForeignKey(ct => ct.MissionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MissionCompletionTagEntity>()
            .HasOne(ct => ct.Tag)
            .WithMany()
            .HasForeignKey(ct => ct.TagSelfId)
            .OnDelete(DeleteBehavior.Cascade);

        // ScItem -> Manufacturer
        modelBuilder.Entity<ScItemEntity>()
            .HasOne(si => si.Manufacturer)
            .WithMany(m => m.ScItems)
            .HasForeignKey(si => si.ManufacturerId)
            .OnDelete(DeleteBehavior.Restrict);

        // FpsWeapon -> Manufacturer
        modelBuilder.Entity<FpsWeaponEntity>()
            .HasOne(fw => fw.Manufacturer)
            .WithMany()
            .HasForeignKey(fw => fw.ManufacturerId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<FpsWeaponEntity>().HasIndex(fw => fw.WeaponClass);

        // ScItemTag junction
        modelBuilder.Entity<ScItemTagEntity>()
            .HasKey(st => new { st.ScItemRecordId, st.TagSelfId });

        modelBuilder.Entity<ScItemTagEntity>()
            .HasOne(st => st.ScItem)
            .WithMany(si => si.ScItemTags)
            .HasForeignKey(st => st.ScItemRecordId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ScItemTagEntity>()
            .HasOne(st => st.Tag)
            .WithMany()
            .HasForeignKey(st => st.TagSelfId)
            .OnDelete(DeleteBehavior.Cascade);

        // Blueprint -> Output ScItem
        modelBuilder.Entity<BlueprintEntity>()
            .HasOne(b => b.OutputItem)
            .WithMany()
            .HasForeignKey(b => b.OutputEntityClassRef)
            .OnDelete(DeleteBehavior.Restrict);

        // BlueprintRecipeCost -> ScItem
        modelBuilder.Entity<BlueprintRecipeCostEntity>()
            .HasOne(c => c.Item)
            .WithMany(si => si.BlueprintCosts)
            .HasForeignKey(c => c.ItemEntityClassRef)
            .OnDelete(DeleteBehavior.Restrict);

        // Many-to-many: Blueprint <-> ScItem for required items
        modelBuilder.Entity<BlueprintEntity>()
            .HasMany(b => b.RequiredItems)
            .WithMany()
            .UsingEntity(j => j.ToTable("BlueprintScItems"));

        // ShipLoadoutEntry
        modelBuilder.Entity<ShipLoadoutEntryEntity>()
            .HasOne(sle => sle.Ship)
            .WithMany(s => s.LoadoutEntries)
            .HasForeignKey(sle => sle.ShipGuid)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ShipLoadoutEntryEntity>()
            .HasIndex(sle => sle.ShipGuid);

        // Minage
        modelBuilder.Entity<MiningCompositionPartEntity>()
            .HasOne(p => p.Composition)
            .WithMany(c => c.Parts)
            .HasForeignKey(p => p.CompositionId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<MiningCompositionPartEntity>().HasIndex(p => new { p.CompositionId, p.Order });
        modelBuilder.Entity<MiningStatModifierEntity>().HasIndex(m => m.OwnerRecordId);
        modelBuilder.Entity<MiningShipPortEntity>().HasIndex(p => p.ShipGuid);
        modelBuilder.Entity<MiningPresetRockEntity>()
            .HasOne(r => r.Preset)
            .WithMany(p => p.Rocks)
            .HasForeignKey(r => r.PresetId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<MiningPresetRockEntity>().HasIndex(r => r.RockId);
        modelBuilder.Entity<MiningLocationEntity>().HasIndex(l => l.PresetId);
        modelBuilder.Entity<MiningLocationEntity>().HasIndex(l => l.StarMapObjectId);

        // Location
        modelBuilder.Entity<LocationEntity>()
            .HasIndex(l => l.Crc)
            .IsUnique();

        modelBuilder.Entity<LocationEntity>()
            .HasOne(l => l.Parent)
            .WithMany(p => p.Children)
            .HasForeignKey(l => l.ParentCigGuid)
            .OnDelete(DeleteBehavior.Restrict);

        // MissionObjectiveEntity - self-referencing hierarchy
        modelBuilder.Entity<MissionObjectiveEntity>()
            .HasOne(mo => mo.Mission)
            .WithMany(m => m.Objectives)
            .HasForeignKey(mo => mo.MissionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MissionObjectiveEntity>()
            .HasOne(mo => mo.Parent)
            .WithMany(mo => mo.Children)
            .HasForeignKey(mo => mo.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        // MissionPrerequisiteEntity
        modelBuilder.Entity<MissionPrerequisiteEntity>()
            .HasOne(mp => mp.Mission)
            .WithMany(m => m.Prerequisites)
            .HasForeignKey(mp => mp.MissionId)
            .OnDelete(DeleteBehavior.Cascade);

        // MissionTokenEntity
        modelBuilder.Entity<MissionTokenEntity>()
            .HasOne(mt => mt.Mission)
            .WithMany(m => m.Tokens)
            .HasForeignKey(mt => mt.MissionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MissionTokenEntity>()
            .HasOne(mt => mt.Objective)
            .WithMany(mo => mo.Tokens)
            .HasForeignKey(mt => mt.ObjectiveId)
            .OnDelete(DeleteBehavior.Cascade);

        // Composite indexes for query performance
        modelBuilder.Entity<MissionObjectiveEntity>()
            .HasIndex(mo => new { mo.MissionId, mo.Order });

        modelBuilder.Entity<MissionPrerequisiteEntity>()
            .HasIndex(mp => new { mp.MissionId, mp.OrderIndex });

        modelBuilder.Entity<MissionTokenEntity>()
            .HasIndex(mt => new { mt.MissionId, mt.Order });

        modelBuilder.Entity<MissionTokenEntity>()
            .HasIndex(mt => new { mt.ObjectiveId, mt.Order });

        // MineralSignatureEntity
        modelBuilder.Entity<MineralSignatureEntity>()
            .HasIndex(m => m.Signature);

        // Un même minéral peut apparaître sous plusieurs contextes de minage (ex. Carinite en FPS et en
        // GroundVehicle), ou avoir une autre signature sur Nyx I : la clé unique inclut donc MiningType et Planet.
        modelBuilder.Entity<MineralSignatureEntity>()
            .HasIndex(m => new { m.MineralKey, m.MiningType, m.Planet, m.ClusterSize })
            .IsUnique();
    }
}
