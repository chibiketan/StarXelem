# Écran Minage : plan d'implémentation

*Plan du 2026-12-08, à partir de la maquette A v3 (`Documents/2026-12-08-maquettes-ecran-minage.html`). Branche `claude/mining-analysis-screen-aea68f`.*

## Principes

- Les données du p4k sont calculées une fois, à la reconstruction de la base. L'écran ne lit pas le p4k.
- Les données du joueur viennent des caches existants (`ships` et `items` dans `cache.db`) et de `IShipLoadoutService` (loadout réel, sauvegardé ou d'origine, craft compris). L'écran ne relance pas de requête gRPC lui-même.
- Le calcul est isolé dans une classe sans dépendance à l'interface, vérifiable par le CLI.
- Chaque étape se termine par une compilation `--no-incremental` et un test de l'utilisateur, avant le commit.

## Étape 0 : vérifications dans les données (sans code livré)

Points à établir avant de fixer le schéma :

1. **Puissance de fracture** : le `DamageEnergy` du faisceau `ElectricArc` de chaque tête. Je le compare aux valeurs connues en jeu, s'il y en a.
2. **Modules** : où se trouve « Laser Power +25 % » (ce n'est pas dans `MiningLaserModifiers`) ; pour les modules actifs, les charges, la durée et le type (Surge, Stampede…).
3. **Ports des vaisseaux** : taille et tags des ports de tête et de module (Prospector, MOLE, Golem, Arrastra…), pour filtrer les têtes montables. Têtes propres à un vaisseau : Golem, MPUV.
4. **Lieux** : le lien entre un lieu et son preset `hpp_*` n'est pas dans le DataCore. Il est posé dans les conteneurs d'objets. **Décision (2026-12-08)** : lire les conteneurs d'objets du p4k, sans déduction par le nom du fichier. On garde aussi la position réelle de chaque lieu (utile plus tard). Le coût est accepté puisqu'il n'est payé qu'une fois par version du jeu.
5. **Craft d'une tête** : les propriétés `GPP_*` qui touchent la puissance, la résistance ou l'instabilité.

Livrable : une note dans `Documents/` avec les chemins et les champs retenus.

## Étape 1 : base de données

Nouvelles tables, remplies par une phase « Minage » de la reconstruction. `DatabaseVersion` passe à **11** : 9 et 10 sont déjà prises par les branches du scan et des conteneurs. Décision (2026-12-08) : on garde 11 et on ajustera à la fusion des branches, toujours en montant.

| Table | Contenu |
|---|---|
| `MiningGlobalParams` | paramètres globaux (vaisseau, véhicule, à pied) : atténuation, capacité, exposants, volume de référence, SCU par volume, densité des inertes |
| `MiningElements` | élément : ressource (`ResourceRef` = GUID du `ResourceType`, comme les coûts des blueprints ; la table `Resources` existante n'est pas remplie), résistance, instabilité, densité, fenêtre optimale |
| `MiningCompositions` / `MiningCompositionParts` | composition partagée entre rochers (ex. RCD large et small) et ses paliers : ordre, élément, % min et max, probabilité, échelle de qualité |
| `MiningRocks` | rocher `MineableRock_*` : nom, composition, minerai principal, minage concerné (vaisseau, véhicule, à pied), astéroïde ou surface, rareté, variante RCD |
| `MiningLasers` | tête : puissances et portées des deux faisceaux, taille, tags exigés, puissance minimale, emplacements de module |
| `MiningModifiers` | module ou gadget : passif ou actif, charges, durée |
| `MiningStatModifiers` | modificateurs des têtes, modules et gadgets : statistique, multiplication (facteur) ou addition |
| `MiningShipPorts` | vaisseau, support (tourelle, nacelle), port, taille, tags, tête et modules d'origine |
| `MiningPresets` / `MiningPresetRocks` | preset (hpp_*) et ses rochers : groupe, probabilités, part dans le groupe, part globale |
| `MiningLocations` | fournisseur placé dans un système : lieu de la carte stellaire, chaîne des conteneurs, preset, position absolue |

La signature radar des rochers n'est pas stockée : elle n'est pas utile aux calculs et pourra s'ajouter si l'écran en a besoin.

Lieux : parcours des `.socpak` à partir de `<système>system.socpak`, positions absolues comprises (environ 16 s), avec ajout de la référence `StarBreaker.CryXmlB` à StarXelem. Le détail des chemins et des champs est dans `Documents/2026-12-08-ecran-minage-etape0-donnees.md`.

Les paramètres globaux (`decayPerMass` 0,2, `powerCapacityPerMass` 10, `resistanceCurveFactor` 0,6, `instabilityCurveFactor` 1, `defaultVolume` 5 122,499, `cSCUPerVolume` 0,7) sont lus dans `miningglobalparamsship`, pas écrits en dur.

Vérification : reconstruction par le CLI (skill `workflow`), puis contrôle des lignes du rocher de Savrilium et des modificateurs du Sabir et de l'Helix I.

## Étape 2 : moteur de calcul

`Services/Mining/MiningCalculator` :
- résistance de base palier par palier, modificateurs multiplicatifs ×(1 + v/100), bornée entre 0 et 1 ;
- puissance : somme des têtes actives, modules compris ;
- règle des modules actifs (confirmée le 2026-12-08) : deux modules identiques ne se cumulent pas, un seul s'applique ; les Surge, eux, s'additionnent ;
- bonus de puissance d'une tête craftée (`GPP_Weapon_Damage`) : appliqué à la fracture et à l'extraction (choix du 2026-12-08, invérifiable en jeu faute de valeur brute) ;
- masse max = P(1 − R) ÷ 0,2 ; temps = 10 m ÷ (P(1 − R) − 0,2 m) ÷ 60 ; paliers Facile, Moyen, Difficile, Très difficile, Impossible ;
- instabilité = Σ pᵢ × instᵢ × V ÷ defaultVolume, avec V = m ÷ densité moyenne (vérifiée sur deux captures le 2026-12-08, voir la note de l'étape 0, section 7) ; affichée sans badge « Estimée » (décision du 2026-12-08) ;
- compositions moyenne, plus résistante et moins résistante, dans les plages du p4k.

Vérification : une commande CLI `--mining-check` refait les cas des captures : Savrilium (0,8432, puis 0,590 et 0,2951, affichés 29 % ; instabilité 362,64) et Bexalite (56 %, puis 39 % ; instabilité 435,29).

## Étape 3 : données du joueur

`Services/Mining/MiningLoadoutProvider` :
- vaisseaux de minage possédés (cache `ships`), avec leur loadout par `IShipLoadoutService` ;
- têtes, modules et gadgets possédés, montés ou non, avec leur emplacement (cache `items`), et valeurs craftées ;
- s'il n'y a aucun vaisseau de minage, l'écran ouvre « Tous les vaisseaux de minage ».

Services partagés à créer, sur le modèle d'`IOwnedMaterialService` : vaisseaux possédés, publiés par Mon hangar (chargement et relecture du cache), et équipements de minage possédés, publiés par Objets.

Décisions de l'étape 3 (2026-12-08) :
- équipements possédés : on réutilise la publication de l'écran Objets (`IOwnedMaterialService`), qui contient tous les objets ; chaque lot porte une lecture du craft à la demande ;
- loadouts : calculés pour tous les vaisseaux de minage possédés dès l'arrivée des vaisseaux, en arrière-plan (nécessaire au meilleur loadout).

Réalisé : `IOwnedShipService` (publié par Mon hangar), `Services/Mining/MiningLoadoutProvider` et la commande CLI `--mining-player-check`, qui rejoue le cache du joueur. La liste Objets contient aussi les objets montés sur les vaisseaux : ceux du loadout réel d'un vaisseau chargé sont écartés des équipements libres.

Décision (2026-12-08) : sans données du joueur (caches vides), l'écran ne propose que les données du p4k. Il détecte l'arrivée des données (chargement depuis un autre écran ou la session) et se met à jour. Il affiche aussi leur état, « à jour » ou « du cache », de la même façon que les autres écrans.

## Étape 4 : l'écran

`MiningTabViewModel` et `MiningTabView.axaml`, placés avant Paramètres, avec l'icône pioche :
- bloc Loadout : interrupteur par tête, opérateurs nécessaires, listes groupées (monté ici, possédés, autres), interrupteur des modules actifs ;
- bloc Rocher : type, masse, gadget, composition par palier, résultats, bouton « Calculer la masse max », difficulté ;
- bloc Où le trouver : ressource, systèmes, deux pourcentages, interrupteur « secondaire » ;
- bloc du bas : onglet Rochers brisables, avec le filtrage différé de la charte.

Charte : nouveau badge Impossible plein et échelle à cinq paliers dans `SxTheme.axaml`, à documenter dans `CLAUDE_design_convention.md` et `tokens.json`.

Décisions de l'étape 4 (2026-12-08) :
- rochers listés : les 49 placés par les presets de minage en vaisseau, plus les 3 variantes RCD (52) ; les 148 archétypes anciens (« Asteroid (C-Type) »…, sans rareté ni lieu) sont écartés ;
- « Où le trouver » : une ligne par planète, lune ou point de Lagrange et par rocher, lus dans la chaîne des conteneurs (la carte stellaire ne donne que l'étoile comme parent d'une base de minage). `MiningLocations` garde la chaîne des lieux stellaires : `DatabaseVersion` passe à 12. Les presets placés dans la même zone (Nyx : Keeger Belt et Glaciem Ring) sont fusionnés sur une ligne, leurs parts affichées en plage min – max, sur deux lignes dans chaque colonne (borne haute, puis borne basse en plus petit) pour laisser sa largeur au nom du lieu ; les presets sont rappelés dans l'infobulle ;
- onglet « Rochers brisables » : tous les rochers, Impossible compris, triés par difficulté ; le compteur de l'onglet ne compte que les brisables (à la masse saisie, composition moyenne) ;
- contrôles absents de la charte (liste déroulante, interrupteur, onglets, champ de %, étiquette de qualité, liste de choix groupée) : codés avec les valeurs de la maquette, dans la vue, et inscrits dans la charte seulement après validation sur une capture. Le badge Impossible plein et l'échelle, déjà validés, vont dans `SxTheme.axaml` ;
- onglet « Meilleur loadout » masqué jusqu'à l'étape 5 ;
- bloc Rocher : rocher, composition, masse et gadget mémorisés d'un lancement à l'autre ; au premier lancement, premier rocher, composition moyenne, masse vide, sans gadget ;
- règle des modules actifs appliquée tête par tête (calcul actuel) ;
- MPUV absent des listes : aucun loadout d'origine de LIVE ne porte de tête ;
- pièces de test écartées des listes « Autres » par leur nom technique : têtes dont le nom contient « TEST », « Test_ » ou « Template », la tête « MPUV_Arm » et le module « VehicleMod_ROCds » ; une pièce possédée ou montée reste toujours proposée.

Compositions de référence, tirées des données (tous les paliers ont un exposant de 1 et une probabilité de 1, et la somme des maximums vaut 100 %) : moyenne = milieu de chaque plage ; plus résistante = paliers de résistance positive au maximum et négative au minimum ; moins résistante = l'inverse. La résistance croît avec la part d'un élément de résistance positive et décroît avec celle d'un élément de résistance négative, donc ces bornes sont exactes.

Vérification : capture avec `--screen minage` (skill `starxelem-take-screenshot`).

## Étape 5 : meilleur loadout

Onglet « Meilleur loadout » : recherche hors du thread d'interface et annulable, en deux sections (mes vaisseaux avec mes équipements, puis nouveaux loadouts du p4k). Filtres : vaisseaux, opérateurs au plus, critère, gadget.

## Étape 6 : accès depuis Blueprints

Message `OpenMiningMessage(resourceSelfId)`. Lignes cliquables pour les ressources minables en vaisseau. À l'arrivée : premier rocher dont c'est le minerai principal avec une qualité max de 1000.

## Étape 7 : finitions

- Une seule PR pour l'ensemble (décision du 2026-12-08).
- Les sondes du CLI (`--probe-harvest`, `--probe-socpaklist`, `--probe-socxml`, `--probe-socpak`) et la référence `StarBreaker.CryXmlB` restent dans la PR, pour revérifier les lieux à chaque version (décision du 2026-12-08).
- CHANGELOG : section de moins de 1500 caractères.
- Compilation `--no-incremental` sans erreur `CS` ni `AVLN`.
- Test en jeu par l'utilisateur ; commits en français au format conventionnel.
