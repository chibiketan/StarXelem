# Écran Minage : étape 0, vérifications dans les données

*Note du 2026-12-08. Les valeurs viennent du p4k LIVE, lu par le CLI (`StarXelem.cli.testdb`, sondes `--probe-harvest`, `--probe-socpaklist`, `--probe-socxml`) et par le dump XML du DataCore. Elle complète le plan `Documents/2026-12-08-plan-ecran-minage.md`.*

## 1. Puissance des têtes

La tête est un `EntityClassDefinition` dont `AttachDef.Type` vaut `WeaponMining`. Ses deux faisceaux sont dans `SCItemWeaponComponentParams.fireActions`, en `SWeaponActionFireBeamParams` :

| Index | Faisceau | Reconnu par | Valeur |
|---|---|---|---|
| 0 | Fracture | `hitType = ElectricArc`, `beamGroup.tractorBeam = False` | `damagePerSecond.DamageEnergy` |
| 1 | Extraction | `beamGroup.tractorBeam = True` | `damagePerSecond.DamageEnergy` |

Chaque faisceau a aussi `fullDamageRange` et `zeroDamageRange`, la portée optimale et la portée maximale. `SEntityComponentMiningLaserParams.throttleMinimum` (0,2) donne la puissance minimale.

Relevé des têtes (sans les gabarits et les têtes de test) :

| Tête | Taille | Fracture | Extraction | Portée | Modules | Résistance | Instabilité |
|---|---|---|---|---|---|---|---|
| Arbor MH1 | 1 | 2 340 | 1 850 | 60/180 | 1 | ×1,25 | ×0,65 |
| Arbor MH2 | 2 | 2 900 | 2 590 | 90/270 | 2 | ×1,25 | ×0,65 |
| Lancet MH1 | 1 | 3 120 | 1 850 | 30/90 | 1 | — | ×0,90 |
| Lancet MH2 | 2 | 4 350 | 2 590 | 45/135 | 2 | — | ×0,90 |
| Helix I | 1 | 3 900 | 1 850 | 15/45 | 2 | ×0,70 | — |
| Helix II | 2 | 4 930 | 2 590 | 30/90 | 3 | ×0,70 | — |
| Impact I | 1 | 2 600 | 2 775 | 45/135 | 2 | ×1,10 | ×0,90 |
| Impact II | 2 | 4 060 | 3 145 | 60/180 | 3 | ×1,10 | ×0,90 |
| Hofstede S1 | 1 | 2 600 | 1 295 | 45/135 | 1 | ×0,70 | ×1,10 |
| Hofstede S2 | 2 | 4 060 | 1 295 | 60/180 | 2 | ×0,70 | ×1,10 |
| Klein S1 | 1 | 3 120 | 2 220 | 45/135 | 0 | ×0,55 | ×1,35 |
| Klein S2 | 2 | 4 350 | 2 775 | 60/180 | 1 | ×0,55 | ×1,35 |
| Golem (tête propre) | 1 | 3 900 | 1 295 | 40/45 | 2 | ×1,25 | ×1,35 |
| Hyun (GAMA, tête propre) | 1 | 3 150 | 1 295 | 40/45 | 2 | ×1,25 | ×1,35 |
| Bras du MPUV | 1 | 1 850 | 1 000 | 30/150 | 1 | — | — |

Les têtes de taille 0 (Arbor, Helix, Hofstede, Klein S0) ont une fracture de 0,8 à 1 : ce sont les têtes de multi-outil et de ROC, hors du périmètre « vaisseaux ». Les modificateurs de fenêtre optimale et de cluster sont aussi relevés, mais pas recopiés ici.

**À confirmer avec toi** : la puissance affichée en jeu pour l'Helix I (3 900 selon le p4k).

## 2. Modules et gadgets

Les modificateurs de minage se trouvent dans `EntityComponentAttachableModifierParams.modifiers` :

- `ItemMiningModifierParams.MiningLaserModifier` : résistance, instabilité, fenêtre optimale, etc., en `FloatModifierMultiplicative`, c'est-à-dire ×(1 + v/100) ;
- `ItemWeaponModifiersParams.weaponModifier.weaponStats.damageMultiplier` : **c'est la puissance** (« Laser Power +25 % » du Rieger-C3 = 1,25). `fireActionIndex` dit quel faisceau est touché : 0 pour la fracture, 1 pour l'extraction (le Vaux joue sur l'extraction) ;
- `modifierLifetime.lifetime` : la durée d'un module actif (15 à 60 s) ;
- `charges` : le nombre d'utilisations (1 pour un module passif) ;
- `activationMethod` : `ActivateOnAttach` pour un module passif, `ActivateOnDemand` pour un module actif ;
- `MiningFilterItemModifierParams.filterParams.filterModifier` : le filtre d'inertes (FLTR, XTR).

Modules actifs (fracture, résistance, instabilité, durée, charges) :

| Module | Puissance | Résistance | Instabilité | Durée | Charges |
|---|---|---|---|---|---|
| Brandt | ×1,35 | ×1,155 | — | 60 s | 5 |
| Clear Cut | ×1,15 | — | — | 30 s | 6 |
| Forel | extraction ×1,5 | ×1,155 | — | 60 s | 6 |
| Lifeline | — | ×0,845 | ×0,80 | 15 s | 3 |
| Optimum | ×0,85 | — | ×0,90 | 60 s | 5 |
| Rime | ×0,85 | ×0,752 | — | 20 s | 10 |
| Stampede | ×1,35 (extr. ×0,85) | — | ×0,90 | 30 s | 6 |
| Surge | ×1,5 | ×0,845 | ×1,10 | 15 s | 7 |
| Torpid | — | — | — | 60 s | 5 |

Modules passifs qui jouent sur la fracture : Rieger 1/2/3 (×1,15/1,20/1,25), Focus 1/2/3 (×0,85/0,90/0,95), Deluge (×1,15, résistance ×0,845), Overrun (×1,02, résistance ×0,752). Les FLTR, XTR et Vaux jouent sur l'extraction (×0,85 à ×1,25).

Gadgets : Sabir (résistance ×0,50, instabilité ×1,15), BoreMax (résistance ×1,10, instabilité ×0,30), OptiMax (résistance ×0,75), WaveShift et Stalwart (instabilité ×0,65), Okunis (aucun effet sur la résistance ni sur l'instabilité). Leur modificateur est un `ItemMineableRockModifierParams` : il s'applique au rocher, pas au laser.

Le type d'un module actif n'existe pas en tant que champ. La règle se fera donc par la classe d'entité. **Confirmé le 2026-12-08** : deux modules identiques ne se cumulent pas (un seul s'applique), mais les Surge s'additionnent.

## 3. Ports des vaisseaux

Le port de tête n'est pas sur le vaisseau, mais sur l'objet monté : tourelle ou nacelle. Ce montage figure dans le loadout par défaut du DataCore (`SItemPortLoadoutEntryParams`) et ne se change pas.

| Support | Port | Taille | `PortTags` |
|---|---|---|---|
| MOLE, tourelles avant/gauche/droite | `hardpoint_weapon_mining` | 2 | `miningMount` |
| Prospector, `mount_gimbal_mining` | `hardpoint_mining_laser` | 1 | `miningMount` |
| Golem, `mount_gimbal_mining_golem` | `hardpoint_mining_laser` | 1 | `miningMount DRAK_Golem` |
| MPUV, `mount_gimbal_mining_mpuv` | `hardpoint_mining_laser` | 1 | `miningMount` |
| ROC-DS (véhicule, hors périmètre) | `hardpoint_mining_laser` | 0 | `miningMount roc_ds` |

Règle de montage : la taille doit être égale, et les `RequiredTags` de la tête doivent figurer dans les `PortTags` du port. La tête Golem (`DRAK_Golem`) ne va que sur le Golem, la Hyun (`GAMA_Hyun`) seulement sur le vaisseau qui porte ce tag, la Hofstede S0 (`roc_ds`) seulement sur le ROC-DS. Les ports de module sont sur la tête : `Ports` dont le type est `MiningModifier`, avec `PortTags` `miningConsumable`.

Les vaisseaux de minage se repèrent en parcourant le loadout par défaut, à la recherche d'un objet qui porte un port `WeaponMining`. On évite ainsi une liste écrite en dur.

## 4. Lieux

### Où est l'information

Le lien lieu ↔ preset est dans les conteneurs d'objets du p4k (`.socpak`, des p4k imbriqués). Le chemin est le suivant :

1. La racine d'un système est `Data/ObjectContainers/PU/system/<s>/<s>system.socpak` (stanton, pyro, nyx).
2. Le fichier `<nom>.xml` d'un socpak (XML en clair) liste les conteneurs enfants dans `ChildObjectContainers/Child`. Chaque enfant donne :
   - `name` : le chemin du socpak enfant ;
   - `entityName` ;
   - `pos` et `rot` : position et rotation relatives au parent, quaternion « w,x,y,z » ;
   - parfois `starMapRecord` : le GUID du `StarMapObject`, c'est-à-dire le lieu nommé.

   Un `Child` peut en contenir d'autres, avec une position relative à lui.
3. Les entités d'un socpak sont dans ses `.soc`, en CryXmlB, et dans `<nom>/pivot.entxml` pour une planète. Une entité « fournisseur » contient `HarvestableProviderComponent` avec `HarvestableProviderParams preset="<GUID>"`, et ce GUID est celui du `HarvestableProviderPreset` (`hpp_*`). Sa position `Pos` est relative au conteneur.
4. Position absolue = position du parent + rotation du parent appliquée à la position locale, calculée en `double` (les distances vont jusqu'à 10¹⁰ m).

### Coût

Il faut lire tout le p4k une fois (index des entrées), puis parcourir 3 109 socpak pour Stanton (9 s) et 2 629 pour Pyro et Nyx (7 s). Avec un cache par socpak (un même socpak peut être placé plusieurs fois), la phase complète prend **environ 16 s** sur ce poste. C'est acceptable pour une reconstruction faite une fois par version du jeu.

Il faut ajouter la référence `StarBreaker.CryXmlB.dll` au projet StarXelem : c'est déjà fait pour le CLI.

### Ce qu'on trouve (LIVE)

1 430 fournisseurs. Le lieu nommé est le `StarMapObject` le plus proche dans la hiérarchie.

- Chaque planète et chaque lune a son preset : `HPP_Stanton1` … `HPP_Stanton4c`, `HPP_Pyro1` … `HPP_Pyro6`. Yela a deux presets, `HPP_Stanton2c` et `HPP_Stanton2c_Belt` (la ceinture).
- Les points de Lagrange ont un preset sans lien avec leur nom. Par exemple, Stanton1 L1 → A, L2 → F, L3 → E, L4 → A, L5 → C ; Stanton2 L1/L2 → E, L3 → C, L4 → B, L5 → D. **Une déduction par le nom aurait été fausse.**
- Les « Private Mining Points » des points de Lagrange de Stanton (8 par point) portent `AsteroidCluster_Low_Yield` ou `AsteroidCluster_Medium_Yield`. Leurs sous-zones d'activité de minage portent `HPP_Lagrange_C`.
- Aaron Halo : 52 amas `HPP_AaronHalo`.
- Pyro : les points de Lagrange combinent `HPP_Pyro_Warm01/02`, `HPP_Pyro_Cool01/02` et `HPP_Pyro_DeepSpaceAsteroids`. Les amas « Region A à D » et « Dungeon » utilisent `HPP_Pyro_DeepSpaceAsteroids`. **Curiosité** : Pyro6 utilise aussi `HPP_Stanton2c_Belt`.
- Nyx : `HPP_Nyx_KeegerBelt` (ceinture de Keeger et amas Rockcracker) et `HPP_Nyx_GlaciemRing`. La station QV de TSG utilise `HPP_Pyro_DeepSpaceAsteroids`.
- 256 `HPP_ShipGraveyard_001` sur les lunes et ArcCorp : ce sont des cimetières d'épaves. On ne gardera que les presets qui ont un groupe `SpaceShip_Mineables` (à vérifier à l'implémentation).

Ce que la base conservera :
- par lieu (`StarMapObject`) : le système, le nom localisé, le type (planète, lune, Lagrange, amas, ceinture), la position absolue et le preset ;
- par preset : sa composition, déjà lue dans le DataCore.

## 5. Craft d'une tête

Les blueprints de têtes (`crafting/blueprints/crafting/vehiclegear/mininglaser/bp_craft_mining_laser_*`) n'ont que deux propriétés : `GPP_Weapon_Damage` (« Laser Power ») et `GPP_Health_MaxHealth`. Une tête craftée ne change donc **que la puissance**, par un facteur (voir le format dans la mémoire « objets craftés »). Les modules craftables (Clear Cut, Stampede, Deluge, Overrun, Torrent) n'ont aucune propriété variable.

**Décision (2026-12-08)** : `GPP_Weapon_Damage` s'applique aux deux faisceaux, fracture et extraction, comme un `damageMultiplier` sans index. Le jeu n'affiche pas de valeur brute, donc ce choix ne peut pas être vérifié.

## 6. Données du joueur : arrivée et fraîcheur

Les autres écrans utilisent ce modèle :
- `DataFreshnessViewModel` (badge `comp:DataFreshnessBadge`) : « À jour · HH:mm » ou « Données du … · il y a … », avec `IsFromCache` ;
- un service partagé avec un événement : `IOwnedMaterialService` (`Current`, `InventoryChanged`), publié par l'écran Objets et écouté par Blueprints.

Pour l'écran Minage :
- objets possédés : `IOwnedMaterialService` ne transporte que les matériaux. Il faut le même mécanisme pour les têtes, modules et gadgets possédés (par exemple un `IOwnedItemService`, ou étendre l'existant) ;
- vaisseaux possédés : aucun service partagé n'existe aujourd'hui. L'écran Mon hangar charge et met en cache sans publier. Il faut ajouter un équivalent (`IOwnedShipService`), alimenté par le chargement depuis le jeu et par la relecture du cache ;
- l'écran Minage écoute ces deux événements et affiche un badge de fraîcheur. S'il manque l'une des deux sources, il ne montre que les données du p4k.

## 7. Résistance et instabilité : vérifiées en jeu

Deux captures, avec un Prospector équipé d'une Helix I et de deux Rieger-C3 :
- Savrilium : masse 30 985, 13,08 SCU, instabilité 362,64, Sabir posé (2026-12-08) ;
- Bexalite : masse 28 886, 35,07 SCU, résistance 56 % brute puis 39 % sous le laser, instabilité 435,29 dans les deux cas. L'Helix I ne modifie pas l'instabilité.

**Volume du rocher.** Les pourcentages de la composition sont des fractions de volume. La densité vient de `ResourceType.densityType` (g/cm³) : Bexalite 6,9 ; or 19,32 ; Borase 4,5 ; Savrilium 18,06 ; inertes 1.

```
ρ = Σ (pᵢ/100 × ρᵢ)                  inertes compris, avec ρ = 1
V = m ÷ ρ
SCU = V × cSCUPerVolume (0,7) ÷ 100
```

Contrôle : V = 5 012 pour le Bexalite (5 010 d'après les SCU), V = 1 870 pour le Savrilium (1 869 d'après les SCU).

**Instabilité.**

```
I = Σ (pᵢ/100)^instabilityCurveFactor × elementInstabilityᵢ × V ÷ defaultVolume
```

Les deux paramètres viennent de `miningglobalparamsship` : `instabilityCurveFactor` vaut 1 et `mineableExplosionParams.defaultVolume` vaut 5 122,499. Les inertes n'ont pas de fiche `MineableElement` et ne comptent pas dans la somme. Les modificateurs multiplicatifs (laser, modules, gadget) s'appliquent ensuite.

| Rocher | Σ pᵢ × instᵢ | V | I calculée | I affichée |
|---|---|---|---|---|
| Savrilium (× 1,15 du Sabir) | 863,76 | 1 870,1 | 362,64 | 362,64 |
| Bexalite | 444,99 | 5 011,9 | 435,38 | 435,29 |

L'écart de 0,02 % sur le Bexalite vient de l'arrondi des pourcentages affichés, dont la somme fait 99,98 %. **Conséquence :** à composition égale, l'instabilité est proportionnelle à la masse.

**Résistance.** Le calcul palier par palier donne R = 0,5689 pour le Bexalite, affichée 56 %, puis 0,5689 × 0,70 = 0,398, affichée 39 % (le HUD tronque).

**Puissance.** Le « FRACTURE PWR 156 » du panneau de la tête est un pourcentage (100 × 1,25²), pas une puissance. Les captures ne permettent donc pas de vérifier les 3 900 de l'Helix I. Les deux rochers sont bien « Impossible » avec 3 900 × 1,25², mais ils le restent pour toute puissance plausible.

## Ce qui reste ouvert

- La puissance de l'Helix I en jeu, pour valider la lecture de `DamageEnergy`. Il faudrait un rocher dont le libellé change près de la limite.

Tranché le 2026-12-08 :
- modules actifs : deux modules identiques ne se cumulent pas, un seul s'applique ; les Surge s'additionnent ;
- `GPP_Weapon_Damage` : appliqué à la fracture et à l'extraction (voir la section 5) ;
- instabilité : affichée sans badge « Estimée » (voir la section 7) ;
- sondes du CLI : conservées dans la PR.
