using System.Text.RegularExpressions;
using StarBreaker.DataCoreGenerated;
using StarXelem.Models;

namespace StarXelem.Services.ShipLoadout;

/// <summary>
/// Décrit un objet montable d'après sa définition du Data.p4k : nom, classe, taille, grade et, pour une arme ou un missile,
/// type, dégâts par tir et guidage. Partagé par la reconstruction de la base (loadouts d'origine) et la fiche d'un vaisseau possédé.
/// </summary>
public sealed partial class ShipComponentDescriber
{
    private readonly IP4kService _p4kService;

    public ShipComponentDescriber(IP4kService p4kService)
    {
        _p4kService = p4kService;
    }

    /// <summary>
    /// Décrit l'objet, ou renvoie <c>null</c> s'il n'est pas montable (pas de définition d'attache). Les dégâts d'une arme ne sont
    /// connus que si la définition a été chargée avec une profondeur d'au moins 3.
    /// </summary>
    /// <param name="entityClass">Définition de l'objet.</param>
    /// <param name="technicalName">Nom technique, utilisé pour déduire le type d'arme quand les munitions ne le donnent pas.</param>
    /// <param name="fallbackName">Nom affiché si la localisation n'en fournit aucun.</param>
    public async Task<ShipComponentDescription?> DescribeAsync(EntityClassDefinition entityClass, string? technicalName, string? fallbackName)
    {
        var attachDef = entityClass.Components.OfType<SAttachableComponentParams>().FirstOrDefault()?.AttachDef;
        if (attachDef == null)
        {
            return null;
        }

        var displayName = await _p4kService.GetLocaleValue(attachDef.Localization.Name).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(displayName) || displayName.StartsWith('@'))
        {
            displayName = fallbackName ?? ShortName(technicalName) ?? "Inconnu";
        }

        var componentClass = ComponentClass.Unknown;
        var description = await _p4kService.GetLocaleValue(attachDef.Localization.Description).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(description))
        {
            var match = ClassRegex().Match(description);
            if (match.Success && Enum.TryParse<ComponentClass>(match.Groups[1].Value, out var parsedClass))
            {
                componentClass = parsedClass;
            }
        }

        var grade = attachDef.Grade > 0 ? new string((char)(attachDef.Grade - 1 + 'A'), 1) : string.Empty;
        string? weaponType = null;
        WeaponDamageStats? damage = null;
        string? guidanceType = null;

        if (attachDef.Type == EItemType.WeaponGun)
        {
            (weaponType, damage) = DescribeWeapon(entityClass, technicalName, displayName);
        }
        else if (attachDef.Type == EItemType.Missile)
        {
            guidanceType = DescribeGuidance(entityClass);
        }

        var recordId = entityClass.selfId != default ? entityClass.selfId.ToString() : null;

        return new ShipComponentDescription(attachDef.Type, displayName, componentClass, attachDef.Size, grade, weaponType, guidanceType, damage,
            technicalName, recordId);
    }

    /// <summary>
    /// Dégâts d'une arme de vaisseau (définition chargée avec une profondeur d'au moins 3), ou <c>null</c> si ce n'est pas une arme ou si ses
    /// dégâts sont inconnus.
    /// </summary>
    public static WeaponDamageStats? DescribeWeaponDamage(EntityClassDefinition entityClass)
    {
        var ammoParams = entityClass.Components.OfType<SAmmoContainerComponentParams>().FirstOrDefault()?.ammoParamsRecord;
        var fireActions = entityClass.Components.OfType<SCItemWeaponComponentParams>().FirstOrDefault()?.fireActions ?? [];

        if (ammoParams != null)
        {
            var projectile = ammoParams.projectileParams switch
            {
                BulletProjectileParams bullet => bullet.damage as DamageInfo,
                TachyonProjectileParams tachyon => tachyon.damage as DamageInfo,
                _ => null
            };

            // Munitions explosives (Jericho, Suckerpunch) : dégâts de détonation.
            if ((projectile == null || Sum(projectile) <= 1) && ammoParams.projectileParams?.detonationParams?.explosionParams?.damage is DamageInfo detonation)
            {
                projectile = detonation;
            }

            if (projectile != null && Sum(projectile) > 0)
            {
                // Mode de tir principal : le premier de la liste.
                var (fireRate, launcher) = ResolveFireRate(fireActions.FirstOrDefault(), 0);
                var pellets = launcher?.pelletCount is > 0 ? launcher.pelletCount : 1;
                var multiplier = launcher?.damageMultiplier is > 0 ? launcher.damageMultiplier : 1f;
                return Scale(projectile, pellets * multiplier, fireRate, false);
            }
        }

        // Rayon (Supremacy-10T) : dégâts par seconde.
        var beam = fireActions.OfType<SWeaponActionFireBeamParams>().FirstOrDefault(action => action.damagePerSecond is DamageInfo);
        return beam?.damagePerSecond is DamageInfo beamDamage && Sum(beamDamage) > 0 ? Scale(beamDamage, 1f, null, true) : null;
    }

    private static WeaponDamageStats Scale(DamageInfo damage, float factor, float? fireRate, bool isBeam) => new(
        damage.DamagePhysical * factor, damage.DamageEnergy * factor, damage.DamageDistortion * factor, damage.DamageThermal * factor,
        damage.DamageBiochemical * factor, damage.DamageStun * factor, fireRate, isBeam);

    /// <summary>
    /// Cadence soutenue d'un mode de tir, en tirs par minute, et lanceur (nombre de plombs). Une rafale compte son temps de recharge, un tir chargé
    /// son temps de charge ; une séquence (canons alternés) prend la cadence de sa première étape.
    /// </summary>
    private static (float? FireRate, SProjectileLauncher? Launcher) ResolveFireRate(SWeaponActionParams? action, int depth)
    {
        if (depth > 4)
        {
            return (null, null);
        }

        switch (action)
        {
            case SWeaponActionFireSingleParams single:
                return (single.fireRate > 0 ? single.fireRate : null, single.launchParams as SProjectileLauncher);
            case SWeaponActionFireRapidParams rapid:
                return (rapid.fireRate > 0 ? rapid.fireRate : null, rapid.launchParams as SProjectileLauncher);
            case SWeaponActionFireBurstParams burst:
            {
                if (burst.fireRate <= 0)
                {
                    return (null, burst.launchParams as SProjectileLauncher);
                }

                var shots = Math.Max((int)burst.shotCount, 1);
                var burstSeconds = shots * 60f / burst.fireRate + Math.Max(burst.cooldownTime, 0f);
                return (shots * 60f / burstSeconds, burst.launchParams as SProjectileLauncher);
            }
            case SWeaponActionFireChargedParams charged:
            {
                var (innerRate, launcher) = ResolveFireRate(charged.weaponAction, depth + 1);
                if (innerRate is not > 0)
                {
                    return (null, launcher);
                }

                var cycleSeconds = 60f / innerRate.Value + Math.Max(charged.chargeTime, 0f) + Math.Max(charged.cooldownTime, 0f);
                return (60f / cycleSeconds, launcher);
            }
            case SWeaponActionSequenceParams sequence:
                return ResolveFireRate(sequence.sequenceEntries?.FirstOrDefault()?.weaponAction, depth + 1);
            default:
                return (null, null);
        }
    }

    private static (string? WeaponType, WeaponDamageStats? Damage) DescribeWeapon(EntityClassDefinition entityClass, string? technicalName, string displayName)
    {
        string? weaponType = null;
        var damage = DescribeWeaponDamage(entityClass);

        // Type de munition : lu dans SAmmoContainerComponentParams (profondeur de chargement >= 3).
        var ammoParams = entityClass.Components.OfType<SAmmoContainerComponentParams>().FirstOrDefault()?.ammoParamsRecord;
        if (ammoParams != null)
        {
            var ammoTypeName = ammoParams.ammoCategory switch
            {
                AmmoCategory._5mm or AmmoCategory._7mm or AmmoCategory._10mm or AmmoCategory._50cal or AmmoCategory._50cal_pistol
                    or AmmoCategory._12g or AmmoCategory.Coil => "Ballistic",
                AmmoCategory.Laser => "Laser",
                AmmoCategory.Plasma => "Plasma",
                AmmoCategory.Electron => "Electron",
                _ => null
            };

            if (ammoTypeName != null)
            {
                var subtype = InferWeaponSubtypeFromName(technicalName, displayName);
                weaponType = string.IsNullOrEmpty(subtype) ? ammoTypeName : $"{ammoTypeName} {subtype}";
            }
        }

        if (weaponType == null)
        {
            var baseType = InferWeaponTypeFromName(technicalName, displayName);
            var subtype = InferWeaponSubtypeFromName(technicalName, displayName);
            weaponType = !string.IsNullOrEmpty(baseType)
                ? (!string.IsNullOrEmpty(subtype) ? $"{baseType} {subtype}" : baseType)
                : subtype;
        }

        return (weaponType, damage);
    }

    private static string? DescribeGuidance(EntityClassDefinition entityClass)
    {
        var targeting = entityClass.Components.OfType<SCItemMissileParams>().FirstOrDefault()?.targetingParams;
        return targeting?.trackingSignalType switch
        {
            ESignatureType.Infrared => "IR",
            ESignatureType.Electromagnetic => "EM",
            ESignatureType.CrossSection => "CrossSection",
            ESignatureType.Decibel => "Decibel",
            ESignatureType.Resource => "Resource",
            ESignatureType.Identity => "Identity",
            ESignatureType.CommsSignal => "CommsSignal",
            ESignatureType.Interactable => "Interactable",
            _ => null
        };
    }

    private static float Sum(DamageInfo damage) =>
        damage.DamagePhysical + damage.DamageEnergy + damage.DamageDistortion + damage.DamageThermal + damage.DamageBiochemical + damage.DamageStun;

    /// <summary>Nom court d'un enregistrement (« Type.NomCourt » → « NomCourt »).</summary>
    public static string? ShortName(string? recordName) =>
        string.IsNullOrEmpty(recordName) ? recordName : recordName[(recordName.IndexOf('.') + 1)..];

    /// <summary>Déduit le type d'arme (Laser, Ballistic…) du nom technique ou du nom affiché.</summary>
    public static string? InferWeaponTypeFromName(string? technicalName, string displayName)
    {
        if (!string.IsNullOrEmpty(technicalName))
        {
            var tech = technicalName.ToLowerInvariant();
            if (tech.Contains("laser")) return "Laser";
            if (tech.Contains("ballistic")) return "Ballistic";
            if (tech.Contains("plasma")) return "Plasma";
            if (tech.Contains("distortion")) return "Distortion";
            if (tech.Contains("massdriver")) return "Ballistic";
            if (tech.Contains("neutron")) return "Electron";
            if (tech.Contains("tachyon")) return "Distortion";
            if (tech.Contains("rpod")) return "Ballistic";
        }

        var name = displayName.ToLowerInvariant();
        if (name.Contains("laser") || name.Contains("jericho")) return "Laser";
        if (name.Contains("plasma") || name.Contains("tigerstrike")) return "Plasma";
        if (name.Contains("electron")) return "Electron";
        if (name.Contains("distortion") || name.Contains("tachyon")) return "Distortion";
        if (name.Contains("gatling") || name.Contains("repeater") || name.Contains("cannon") || name.Contains("railgun") || name.Contains("coilgun")
            || name.Contains("scattergun") || name.Contains("mass driver")) return "Ballistic";
        return null;
    }

    /// <summary>Déduit le sous-type d'arme (Repeater, Cannon…) du nom technique ou du nom affiché.</summary>
    public static string? InferWeaponSubtypeFromName(string? technicalName, string displayName)
    {
        var tech = (technicalName ?? string.Empty).ToLowerInvariant();
        var name = displayName.ToLowerInvariant();

        if (tech.Contains("repeater") || name.Contains("repeater")) return "Repeater";
        if (tech.Contains("gatling") || name.Contains("gatling")) return "Gatling";
        if (tech.Contains("cannon") || name.Contains("cannon")) return "Cannon";
        if (tech.Contains("scattergun") || name.Contains("scattergun")) return "Scattergun";
        if (tech.Contains("railgun") || name.Contains("railgun")) return "Railgun";
        if (tech.Contains("coilgun") || name.Contains("coilgun")) return "Coilgun";
        if (tech.Contains("massdriver") || name.Contains("mass driver")) return "Mass Driver";
        return null;
    }

    [GeneratedRegex(@"Class:\s*(\w+)")]
    private static partial Regex ClassRegex();
}

/// <summary>Description d'un objet montable, indépendante de sa provenance (loadout réel ou d'origine).</summary>
public sealed record ShipComponentDescription(
    EItemType Type,
    string DisplayName,
    ComponentClass Class,
    int Size,
    string Grade,
    string? WeaponType,
    string? GuidanceType,
    WeaponDamageStats? Damage,
    string? TechnicalName,
    string? RecordId)
{
    /// <summary>Dégâts d'un tir (par seconde pour un rayon), ou <c>null</c> si l'objet n'est pas une arme.</summary>
    public float? AlphaDamage => Damage?.Total;
}
