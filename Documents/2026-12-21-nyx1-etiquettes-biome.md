# Nyx I : règles des étiquettes de biome (exe LIVE 5.0.205.33738)

Recherche faite le 2026-12-21 pour l'étape 2 de l'écran « carte des rochers », avant de coder les distributions à étiquette (n° 15 à 25).

## Où le jeu calcule le masque

`0x142a52cb0` renvoie un masque de 21 bits pour un point du terrain. Elle remplit des cumuls en parcourant les niveaux 11 à 2 de l'arbre de points, puis compare chaque cumul à un seuil (table `0x14a312f50`, pointée par `0x14a315378`). Un seuil positif s exige une valeur ≥ s ; un seuil négatif −s exige une valeur ≤ −s.

Les noms viennent de la table de `0x1484abc20`. Leur ordre est celui des bits.

| Bit | Étiquette | Seuil | Calcul |
|---|---|---|---|
| 0x1 | Flowers | 0,16 | Cumul de la végétation dispersée (`0x1429a4660`) |
| 0x2 | Low Grass | 0,25 | idem |
| 0x4 | High Grass | 0,25 | idem |
| 0x8 | Undergrowth | 0,16 | idem |
| 0x10 | Bush | 0,04 | idem |
| 0x20 | Toxic | 0,04 | idem |
| 0x40 | Fungus | 0,04 | idem |
| 0x80 | Fauna Sustaining | 0,04 | idem |
| 0x100 | Coniferous Tree | 0,01 | idem |
| 0x200 | Deciduous Tree | 0,01 | idem |
| 0x400 | Dense Canopy | 0,16 | idem |
| 0x800 | Tall Tree | 0,004 | idem |
| 0x1000 | Freshwater | 0,25 | idem |
| 0x2000 | Saltwater | 0,5 | Sous 15 m, sol saturé ≤ 0,5 |
| 0x4000 | Stagnant Water | 0,5 | Sous 15 m, sol saturé > 0,5 (déjà connu) |
| 0x8000 | Beach | 0,5 | Octet de sol `+0x44` / 255 |
| 0x10000 | Acid | 0,5 | Poids d'un sol (`0x142b0de40`) |
| 0x20000 | Trash | 0,5 | Poids d'un sol (`0x142b0de40`) |
| 0x40000 | Rock Field | 0,4 | 1 − Π(1 − w) sur les rochers de la géologie dont l'affleurement [a, b] contient 0,5 |
| 0x80000 | Loose Rock | 0,1 | 1 − Π(1 − w) sur les rochers de la géologie dont l'affleurement a ≥ 0,2 |
| 0x100000 | Solid Rock | 0,5 | Classe de sol `+0x4c` < 3 |

Les chaînes `Grass_Low biome should be present in mask` et `(biomeMask & static_cast<uint>(WorldBuilder::EBiomeTags::Grass_Low)) != 0` confirment le type `WorldBuilder::EBiomeTags`.

## Poids d'un rocher pour Loose Rock et Rock Field

`0x1429b1520` donne le poids w du modèle n° k de la géologie (fiches de 0xb0 octets) :

- pente dans `[pf[0x18], pf[0x19]]`, sinon 0 ;
- probabilité de la classe de taille : `P[min(max(int(n·a), 0), n − 1)]` ;
- profondeur de sol : lissage `(d − pf[7]) / (pf[7]/2 − pf[7])` ;
- influence de l'affleurement `infl(x, a, b)` (`0x142a6b510`, la même que pour le seuil) ;
- les couvre-sols (`pf[10] ≠ 0`) suivent une autre formule.

Ces termes sont ceux que `savrilium.py` utilise déjà pour poser les rochers. Le calcul se fait au niveau 2, au point testé.

## Conséquences pour l'écran

- **Loose Rock** (distributions 15, 16, 17, 21 : béryl, glacosite, feynmaline, aphorite) et **Rock Field** ne dépendent que de la géologie et du terrain. On peut les calculer avec les fonctions déjà portées.
- **Low Grass et High Grass** (dolivine, n° 18 et 19), les **arbres** et **Fauna Sustaining** (plantes, n° 23 à 25) dépendent de la végétation dispersée par les écosystèmes. Il faudrait reproduire cette dispersion (listes des `.eco`, poids, étiquettes de chaque modèle), un chantier bien plus gros.
- **Stagnant Water** (sadaryx n° 20, pouchweed n° 22) est déjà connue.

## Végétation : ce que le jeu calcule (suite du 2026-12-21)

**Données.** Les plantes V5 sont les 29 `.climasset` de la planète (`uniqueClimateAssetsGUIDs`, dans `Data/Libs/Planets/climate_assets/`). Les pinceaux V4 (`brushes`) sont vides sur Nyx I, et les `.soil` ne portent que 4 drapeaux (acide, plage, eau stagnante, déchets). Chaque `.climasset` contient :
- une enveloppe : température, pluie annuelle, altitude, luminosité, affleurement, profondeur de sol, pente, chacun avec son « impact » ;
- `dominance`, `sparsity`, `soilExclusionMask` et `seedExclusionMask` ;
- des sous-modèles, chacun avec sa taille, son étiquette (`biomeTag`), `bGroundCover` et ses tranches de croissance.

Exemple : `grass_01` a `biomeMask` = 6 (Low Grass + High Grass).

**Cumul** (`0x142a52cb0`, puis `0x1429a4660`) :
- le jeu parcourt les niveaux 11 à 2 de l'arbre de points ;
- à chaque niveau, il prend les plantes actives à ce point (masque en `+200`) ;
- il calcule leur poids climatique (`0x1429b2930`), puis le poids du point (`0x1429b2210`) ;
- chaque plante ajoute à ses étiquettes min(1, part relative × poids × facteur du niveau × `+0x1c`) ;
- les niveaux hauts (arbres) ombragent les niveaux bas par un produit 1 − (1 − d)·c : c'est le rôle de la luminosité et de `shadeDensity`.

**Poids climatique** (`0x1429b2930`). C'est un produit de lissages, chacun sur une plage [min, max] :
- champs du point `+4`, `+8`, `+0xc` et `+0x10` (température, pluie, altitude, luminosité, ordre à confirmer) ;
- chaque terme passe par log, × impact, puis exp ;
- s'y ajoutent une porte (`0x1429b36d0`) et un terme de pente.

**Inconnu restant :**
- d'où viennent la température et la pluie d'un point (textures `_clim` des écosystèmes ? `vTemperatureRange` et `vAnnualRainfall` du `.ale` ?) ;
- la porte `0x1429b36d0` ;
- `0x1429b2210` ;
- le choix des plantes actives (`+200`) ;
- la part de hasard par point.

**Ampleur.** Reproduire ce calcul fidèlement veut dire porter :
- le climat de la planète ;
- la cascade des 10 niveaux avec l'ombrage ;
- tout cela pour les ~3 milliards de cellules gagnantes des plantes.

Le seul contrôle possible : des relevés en jeu (dolivine, plantes).

## Loose Rock : premier essai, contredit en jeu (2026-12-21)

**Décision de l'utilisateur.** Végétation (herbes, arbres) reportée après la PR. Loose Rock d'abord. Plantes non stockées.

**Constats dans l'exe.**
- `0x142a528e0` est `PlanetV5::ScatterGeneratorCPU::GetBiome(EntityId, pos, SpawnPointAttributes&, altitude, pente, …, std::array<float,21>*, bool)`. La luminosité vaut (pente·k + 1)·100, la pente est en 1 − cos.
- Les attributs du point viennent d'un enregistrement brut (`0x142ae1db0`) :
  - `+0x0c` profondeur de sol = u16`+0x16`/65535 × profondeur maximale ;
  - `+0x10` affleurement = u16`+0x36`/65535 ;
  - `+0x18` = (`+0x3c` − `+0x40`) + 0,5 ;
  - `+0x1c` = valeur d'une table indexée par la géologie ;
  - `+0x20` géologie (octet `+0x46`) ;
  - `+0x44` poids des sols ;
  - `+0x4c` = 0 dans ce chemin, donc Solid Rock toujours vrai ici.
- Sur Nyx I, les 12 rochers et les 3 couvre-sols des 4 géologies ont tous un affleurement minimal ≥ 0,3 et une plage qui contient 0,5. Loose Rock (≥ 0,1) et Rock Field (≥ 0,4) utilisent donc le même produit 1 − Π(1 − w).

**Essai** (`PlanetBiomeTags`, sonde `--probe-nyx1 --biome-sample`). Calcul fait avec les fonctions de terrain validées pour le savrilium, sans les couvre-sols :
- sur 200 000 tuiles de terre : Loose Rock vrai sur 4,3 %, Rock Field sur 1,7 % ;
- les couvre-sols ne pourraient changer le résultat que sur 0,47 % des tuiles.

**Contradiction.** Une glacosite (distribution 15, Loose Rock) a été vue en jeu le 2026-12-20, mais mon calcul ne pose pas l'étiquette à cet endroit :

| Point évalué | Valeur | Affleurement |
|---|---|---|
| Centre de la tuile de 122 m | 0,000 | 0,27 |
| Point exact du rocher | 0,009 | 0,39 |
| Meilleur point à ±40 m (31 m) | 0,36 | — |

Il en va de même à l'endroit où l'aphorite a été vue.

**Conclusion.** Ce n'est pas le bon point, pas les bons champs, ou il manque une partie du calcul. Pistes :
- le chemin qui teste l'étiquette d'une distribution de ressource (`0x142a35cd0`, `0x142a5a270`) ;
- le remplissage de l'enregistrement brut (`0x142ae2540`) ;
- un test sur plusieurs points ou plusieurs niveaux.

## Où le jeu évalue le masque pour les minerais (2026-12-21, suite)

**Chemin réel du tirage**, dans `PlanetV5::ScatterGeneratorCPU::DoScattering` (`0x142a0d040`). C'est un portage CPU de deux programmes HLSL : `GenerateSpawnPointsProgram` et `PopulateSpawnPointsProgram`.
- `FUN_142b08a40` (Generate, un appel par sous-patch) :
  - calcule le centre du sous-patch : origine + (i/n + 1/(2n) − 0,5) × taille du patch, avec n = 2^(−RelativeLevel) ;
  - lit le terrain en ce centre par `FUN_142a651f0` → `FUN_142ae2280` (lecture via le cache, à un niveau de mip qui dépend du niveau du patch) ;
  - calcule **un seul masque d'étiquettes** par `FUN_142a53e50` : même formule que `0x142a52cb0`, Loose Rock = 1 − Π(1 − w) ≥ 0,1 ;
  - transmet ce masque à `FUN_142a50d10`, qui génère les points du sous-patch.
- `FUN_142a4fd60` (un appel par point généré) :
  - lit la géologie et le sol **au point** ;
  - construit le masque des distributions autorisées (champ `+0x58`) : type 0 = géologie, type 1 = sol, type 2 = étiquettes, ces dernières testées contre le **masque du sous-patch**.
- `FUN_142ab7940` → `FUN_142a71880` (tirage du minerai par cellule, hachages 0x1f123bb5 / 0x05491333 / 29 / 0x3d1 déjà validés) :
  - ne garde que les distributions présentes dans `+0x58` ;
  - revérifie les plages de géologie et de sol.

**Conséquence.** Pour les distributions 15, 16, 17, 21 (Loose Rock) et 20 (eau stagnante), l'étiquette se décide au **centre du sous-patch**, pas à la cellule. Les tuiles de niveau 14 que j'avais essayées n'étaient donc qu'une supposition.

**Essai par niveau de tuile.** Valeur de Loose Rock au centre de la tuile qui contient le rocher, avec mes fonctions de terrain à pleine résolution :

| Niveau (côté de la tuile) | Glacosite (vue en jeu) | Aphorite (coordonnées d'un joueur) |
|---|---|---|
| 12 (488 m) | 0,000 | 0,000 |
| 13 (244 m) | **0,268** | 0,000 |
| 14 (122 m) | 0,000 | 0,049 |
| 15 à 20 | ≤ 0,025 | ≤ 0,061 |

Le seuil n'est atteint qu'une fois, pour la glacosite au niveau 13. Avec environ 4 % de tuiles positives par niveau, cela peut être le hasard. L'aphorite ne passe à aucun niveau, mais ses coordonnées viennent d'un joueur et sont peut-être imprécises.

**Inconnues à lever**
1. La taille du sous-patch pour les distributions de ressources : niveau du patch et `RelativeLevel`, lus dans `+0x13a8` et `+0x1448` du programme.
2. Le niveau de mip lu par `FUN_142ae2280` → `FUN_142ae3360` / `FUN_142ae4610`. Une lecture plus grossière lisse l'affleurement et le sol, ce qui change le résultat.
3. Plus de relevés en jeu (minerais Loose Rock avec position précise) pour départager les hypothèses.

### Taille du sous-patch (lecture de l'exe, 2026-12-21)

- `QueueScatteringOnPatch` (`0x142ac4e00`) → lambda `SubmitScatteringOnPatch` (`0x142994040`) → `FUN_142abc6a0` calcule les paramètres du patch à partir de la `SubDivRegion2D` : niveau `+0x08`, taille `+0x10` (m).
- **RelativeLevel** = niveau − ⌊log2(2·taille / 100)⌋ (constante `0x14a311620` = 100,0), ramené à 0 s'il est positif. Le patch est découpé en n × n sous-patchs, n = 2^(−RelativeLevel), 1024 sous-patchs au plus (32 de côté).
- Quand le niveau est déduit de la taille (`FUN_142a5b420`, constantes 100 et 16 000, plafond 10), RelativeLevel vaut 0 : **un seul masque par patch**. Le niveau réel de la région vient de l'arbre de dispersion (`FUN_142b0b420`), qui reste à lire.
- **GridDepth** (`FUN_142a65de0`) dépend de réglages propres au programme de dispersion : liste de tailles (1000 m par défaut) et espacement des points (`FUN_142a75280`). Ces réglages sont sans doute dans les données (couche de dispersion), à retrouver.
- Lecture du terrain au centre (`FUN_142a651f0`) : `FUN_142ae2280` passe par l'échantillonneur `+0x11b8` du programme ; sa résolution n'est pas encore connue.

**Bilan.** La règle « un masque par patch, lu au centre » est sûre. La taille du patch des ressources ne l'est pas encore : elle dépend de l'arbre de dispersion et des réglages de la couche.

### Réglages et niveau de naissance (lecture de l'exe, 2026-12-21, suite)

**Valeurs par défaut des réglages** (structure statique `0x14a3114e0`, enregistrement `FUN_142acff50`) :

| Réglage | Défaut |
|---|---|
| `w_Scattering_SubdivisionLevels` | 10 |
| `w_Scattering_FirstScatterRegionSize` | 16 000 m |
| `w_Scattering_ResourceGridSize` | 8 m (« grille des ressources à fréquence unique ; une cellule gagnante retire les autres rochers ») |
| `w_Scattering_ResourceGridMaxRockSize` | 1 m |
| `w_Scattering_UseVT` | 0 : lecture directe des cartes de la planète |
| `w_Scattering_QuantizeAnalyticToVTLattice` | 1 : température et pluie lues aux 4 points du réseau du niveau de naissance |
| `w_Scattering_PromotionSubdivisionLevel` | 14 |
| `w_Scattering_UseCPUScatteringAtPromotionLevel` | 0 |

Selon la description de `w_Scattering_UseCPUVirtualCache`, tous les autres canaux sont lus **exactement au point**.

**Niveau de naissance d'un modèle** (`FUN_1429ede50`) :
- niveau = ⌊log2(P / max(1, cull × échelle max × portion × f))⌋ + 1, borné entre le premier niveau de la planète et le plus fin ;
- portion = 0,8 (réglage de qualité, borné entre 0,1 et 2) ; f = tan(0,48) × 4 × 0,8 ≈ 1,67 ;
- P = champ `+0x68` des paramètres de la planète, pas encore identifié (2R ?).

La distance de cull du modèle vient de la géométrie chargée (méthode virtuelle `+0x678` du `.cgf`), pas du `.geoasset` : celui-ci ne donne que `LODRatio` = 100 et la taille.

**Essais**
- Le poids `FUN_1429b18a0`, appelé par le calcul du masque, est identique au portage (`0x1429b1520`).
- Une moyenne de l'affleurement, du sol et de la pente sur la tuile ne change rien : la glacosite reste à 0 aux niveaux 12, 13 et 14.
- Seule la valeur au centre de la tuile de niveau 13 (244 m) dépasse le seuil (0,268).

**Reste à trouver :** la distance de cull des rochers minables (lecture du `.cgf`) et P. On en déduira le niveau de naissance, puis on vérifiera qu'il vaut 13 pour la glacosite.

### Distance de cull d'un modèle (lecture de l'exe, 2026-12-21, suite)

**Fiche de débogage du jeu**
- Le jeu affiche lui-même le détail du calcul (`FUN_142a29f00`, appelle `FUN_142b110d0` puis `FUN_1429ede50`) :
  - « Authored cull distance » ;
  - « Effective cull distance (authored x scale x sysSpec) » ;
  - niveau idéal, niveau choisi, bornes ;
  - « Patch size at chosen level » = P / 2^niveau.
- Avec P = 2R, la taille au niveau 13 vaut 244 m, comme `TileSize` du portage. Cela confirme P = 2R, sans preuve formelle.
- Il sait aussi exporter `%USER%/Planet_Tool/PlanetDrawDistances.csv` (`FUN_142a3adf0`, colonnes `AuthoredCullDistance`, `MaxInstanceScale`, `DrawDistanceAtCull1`). C'est un outil de développement ; aucune commande pour le lancer n'a été trouvée.

**Distance « saisie »**

La méthode `+0x678` du `.cgf` (table de `CStatObj` en `0x1493e4520`) lit simplement le champ `+0x328`. Ce champ est rempli au chargement (`FUN_1474bd340` et `FUN_1474bdf30`, `CStatObj::LoadCGF_0x900`) :

`cull = DistanceÉcran(r) × multiplicateur`

- **r** = `+0x158` = demi-diagonale de la boîte englobante du modèle (`CStatObj::CalcRadiuses`, `FUN_14748da90`).
- **multiplicateur** (`FUN_1474b95d0`, selon le chemin du fichier) :
  - chemin sans « planets » : 1 ;
  - « planets » + « geology » : **1,5**, ou 0,2 si le chemin contient `_grp` ;
  - débris, souche, « broken » : 0,2 ; jeunes arbres : 0,4 ; plantes aquatiques : 0,5 ; flore : 0,25 ou 1 selon l'espèce ; table par espèce (cordyline…) prioritaire.
- **DistanceÉcran(r)** : méthode `+0x8b8` du moteur 3D (`FUN_1474b0af0`, table de `C3DEngine` en `0x1493e3640`). Elle appelle la méthode `+0x528` de l'objet global `0x14a561f00` avec :
  - r ;
  - 1,0 ;
  - `e_ScreenSpaceDistanceFixedResolution` × 0,5 = 1080 × 0,5 = 540 ;
  - 2·tan(30°), soit un champ de vision vertical de 60° ;
  - `e_ScreenSpaceDistanceCullingMinPixels` = 5.

  C'est la distance à laquelle l'objet ne couvre plus que 5 pixels sur un écran de 1080 lignes. Si `MinPixels` ≤ 0, la distance vaut 1e12 (pas de cull).
- `e_ViewDistRatio` (60) ne sert pas ici. Il ne sert qu'à une autre valeur (`+0x324` = 60 × r × 4).

**Formule exacte (trouvée le 2026-12-21).**
- L'objet `0x14a561f00` est le système de zones (`CZoneSystem`). Il est créé dans `C3DEngine::Init` (`FUN_1474ba200`, constructeur `FUN_14722dfb0`, table en `0x1493b0d18`). La méthode `+0x528` est `FUN_147258f20` :

  `DistanceÉcran = facteur × r × demi-résolution / (2·tan 30° × √MinPixels)`, en double, soit `r × 1 × 540 / (1,1547 × √5)` = **209,14 × r**.

  `MinPixels` passe par une racine carrée : c'est une surface (5 pixels²), pas un diamètre.
- Rayon des `.cgf` : bloc `MeshIvo320` (type `0x92914444`), boîte englobante en floats à `+24` (min) et `+36` (max). Le lecteur StarBreaker de ce bloc plante, car les données du maillage sont dans le `.cgfm` : la sonde lit la boîte à la main.

**Niveau de naissance des rochers de Nyx I** (sonde `--probe-nyx1 --biome-sample --cull-levels`, LIVE 5.0.205.33738). P = 2R = 2 000 000 m, f = 1,6658, multiplicateur 1,5 (chemin `objects/planets/geology/…`, sans `_grp`). Mêmes modèles dans les 4 géologies (limestone_01/02, granite_01/02), échelle 0,83–1,2 :

| Modèle | Minable | r (m) | Distance de cull (m) | Niveau (échelle max) | Côté du patch |
|---|---|---|---|---|---|
| rock_02_bld_a_0100 | oui | 0,84 | 263 | **13** | 244 m |
| rock_02_bld_a_0120 | non | 0,96 | 302 | 13 | 244 m |
| rock_02_bld_a_0150 | oui | 1,35 | 422 | 12 | 488 m |
| rock_02_bld_a_0250 | oui | 1,88 | 589 | 12 | 488 m |
| rock_02_bld_a_0390, 0420 | oui | 3,2 – 3,5 | 1 008 – 1 101 | 11 | 977 m |
| rock_02_bld_a_0590, 0730, 0930, 1050 | oui | 4,5 – 7,6 | 1 418 – 2 399 | 10 | 1 953 m |
| rock_02_bld_a_1290, 1530 | oui | 9,8 – 11,5 | 3 081 – 3 610 | 9 | 3 906 m |

L'échelle max est une constante du modèle (`vRandomScale[1]`), pas une valeur tirée par instance : chaque modèle a un niveau unique.

**Conséquence.** Chaque modèle de rocher naît dans des patchs de sa propre taille, de 244 m à 3,9 km. Le masque d'étiquettes (un par patch, lu au centre) dépend donc du modèle.
- **Glacosite vue en jeu :** Loose Rock vaut 0,268 au centre de la tuile de niveau 13 et 0 aux niveaux 9 à 12. Le calcul concorde si ce rocher était le plus petit modèle minable (0100, niveau 13). La taille du rocher vu n'a pas été notée.
- **Aphorite et dolivine (coordonnées d'un joueur) :** 0 aux niveaux 9 à 13. Ce serait une contradiction si les coordonnées sont justes.

### Qui tire le minerai, et avec quel masque (lecture de l'exe, 2026-12-21, suite)

- **Une tâche par sous-patch** (`FUN_1429da730`) : Generate (`FUN_142b08a40`, calcul du masque), puis `FUN_142ab7940` pour chaque point généré. Le tirage du minerai a donc lieu **dans le programme de dispersion du modèle**, point par point.
- **`FUN_142a71880`** reçoit le point et la cellule de 8 m qui le contient :
  - parcourt les 32 distributions ;
  - ne garde que celles du masque `+0x58` du point (étiquettes du patch, plages de géologie et de sol) ;
  - garde la gagnante selon le départage (pas de 0x3d1) ;
  - le tirage n'a lieu que si `+0x158` du programme est > 0 (taille de la grille ; probabilité × (1000 / taille)²).
- **Niveau du masque.** RelativeLevel = L − ⌊log2(2·taille/100)⌋ = 2L − 15 pour un patch de niveau L. Il est > 0 pour les niveaux 9 à 13 : **un seul sous-patch, donc un seul masque, au centre du patch du modèle**.
- **Valeurs lues** (`FUN_142a651f0` → `FUN_142ae2280`). Réglages par défaut : `w_Scattering_UseVT` = 0 (`0x14a311674`), surcharge −1 (`0x14a311678`), `QuantizeAnalyticToVTLattice` = 1 (`0x14a31167c`). Le cache ne fournit que la température, les précipitations et l'effet de plage : **l'affleurement, le sol et la pente sont exacts au centre du patch**. La méthode `AtCellTile` au niveau du modèle est donc la bonne lecture.
- **Conséquence pour le portage.** Une cellule Loose Rock ne porte du minerai que si le point d'un modèle minable y tombe, et si le centre du patch de ce modèle (niveau 9 à 13 selon sa taille) a Loose Rock. Le portage énumère les cellules sans simuler les points : il ne sait pas quel modèle tombe dans quelle cellule.

### Génération des points (lecture de l'exe, 2026-12-21, suite)

- **Arbre en quatre** (`FUN_142a50d10`, appelé par Generate) : pour chaque profondeur d, 4^d points. Chaque point est tiré au hasard dans sa case (taille du patch / 2^d), relativement à son parent (`FUN_142a4fd60`, hachage `pos + graine·0x9e3779b9`, trois nombres aléatoires).
- **Profondeur selon la distance** (`FUN_142a65de0`) : elle dépend des tables de distance par niveau (`+0x18`, `+0x30` des paramètres) et de la caméra (`FUN_142a75280`). Elle est bornée par une profondeur maximale (`+0x10`) et par une case d'au moins R/2^21, soit 0,48 m (`FUN_142abc6a0`). **De près, les cases font moins de 7,63 m : chaque cellule de minerai reçoit des points de tous les programmes présents.**
- **Masque d'un point** (`FUN_142a4fd60`) :
  - étiquettes : celles du patch (`FUN_142a651f0`, au centre du patch, `DAT_14a311620` = 100 m : niveau relatif L − 14) ;
  - géologie (classe modulo `+0x147c`) et sol (`+0x110`) : relus **à la position du point** (`FUN_142ae2280`).
  - Le point n'est actif que si la classe renvoyée vaut −1 (ou 3 avec une emprise < 6 m), et si son emprise ≤ `+0x156c`.
- **Tirage** (`FUN_142a0a030` → `FUN_142a71880`) :
  - cellule = ⌊position du point / `+0x158`⌋ (7,63 m) ;
  - si le parent est dans la même cellule, son résultat est réutilisé ;
  - le résultat est passé au choix du modèle (`FUN_142b11ce0`), puis à `FUN_142b13250`.
- **Le hachage de `FUN_142ab7940`** (coordonnées du sous-patch, niveau 14) n'est pas celui du minerai : il sert à autre chose (orientation, variante).

**Conséquence.** Le tirage étant le même pour tous les programmes (même cellule, même hachage), une cellule gagnante porte du minerai si **au moins un** programme présent a un point actif dans la cellule et que l'étiquette Loose Rock est vraie au centre de son patch. De près, tous les programmes ont des points dans chaque cellule. Simuler les points revient donc à tester l'étiquette au centre du patch de chaque programme présent : niveaux 9 à 13 pour les rochers, et sans doute 14 à 16 pour les couvre-sols, si leurs programmes tirent aussi (`+0x158` > 0). Ce dernier cas expliquerait l'aphorite (0,049 au niveau 14) et la dolivine (0,061 au niveau 16).

### Quels programmes tirent, et le choix du modèle (lecture de l'exe, 2026-12-21, suite)

- **Tous les programmes de la passe principale tirent.**
  - `DoScattering` (`FUN_142a0d040`, chaîne « PlanetV5::ScatterGeneratorCPU::DoScattering ») fixe `+0x158` = R · 0,5^⌈log2(R / 8 m)⌉ = 7,63 m pour Nyx I.
  - 8 m est le réglage global `DAT_14a311530` ; il ne dépend pas du modèle.
  - Le tirage n'a qu'une chaîne d'appels : `FUN_1429da730` (tâche « Scatter SubJob » de DoScattering) → `FUN_142ab7940` → `FUN_142a0a030` → `FUN_142a71880`.
- **Les couvre-sols ne tirent pas**, du moins par les appels directs.
  - Ils ont leur propre passe : `QueueGRDCScatterJob` (`FUN_142ac3150`) lance `FUN_1429d92a0` → `FUN_142991a50`, qui ne mène pas à DoScattering.
  - Le jeu le dit aussi : « Spawns from the ground cover pass instead of the main asset pass ».
  - L'hypothèse des couvre-sols ne tient donc pas.
- **Le choix du modèle peut écarter un gagnant** (`FUN_142b11ce0`).
  - Le tirage gagnant ajoute les modèles minables de la géologie du point (masque `+0x18` du modèle) aux candidats. Il le fait avec un poids 1, quelle que soit leur taille. Les candidats vont de la classe de taille du point jusqu'à la plus grande (10).
  - Les modèles ordinaires de taille voisine (½ à 2 fois le point) restent candidats avec leur probabilité d'apparition.
  - Un seul modèle est tiré, au prorata des poids. Le minerai n'est gardé que si ce modèle porte la distribution (`FUN_142adf3b0`) ; sinon le résultat vaut −1.
  - Pour un point : P(minerai | cellule gagnante) = n_minables / (n_minables + Σ poids ordinaires). Avec de nombreux points par cellule, il suffit qu'un seul tire un modèle minable.
- **Les modèles sont rangés par géologie et par classe de taille** (`+0x58`, tranches à `+0x90`), pas par niveau de patch. Un programme d'un niveau plus profond que le niveau de naissance du rocher peut donc aussi le choisir, avec le masque du centre de **son** patch. Cela expliquerait l'aphorite (Loose Rock au niveau 14) et la dolivine (au niveau 16) sans les couvre-sols. **Non vérifié** : quels niveaux de patch lancent DoScattering près du joueur, et si un modèle n'est proposé qu'à partir de son niveau de naissance (arbre de dispersion `FUN_142b0b420`).

### Le niveau de naissance ne compte pas pour un rocher minable (lecture de l'exe, 2026-12-21, suite)

- `FUN_142b0b420` n'est pas l'arbre de dispersion : c'est `PlanetJobScheduler::SubmitJobsForFrame`, qui ne fait que distribuer les tâches.
- **Classe de taille d'un point** (`FUN_142afde90`) : ⌊log2(taille du point / `+0x194`)⌋, bornée de 0 à 9.
- **Candidats** dans `FUN_142b11ce0`, parmi les modèles de la géologie du point :
  - cellule perdante : seulement les classes voisines de celle du point (classe − 1 à classe + 1) ;
  - **cellule gagnante : toutes les classes (0 à 10)**. Un modèle minable de la distribution y entre avec un poids 1, quelle que soit sa taille. Il faut seulement que sa taille soit dans la plage de la distribution (`+0x18`/`+0x1c`, voir `FUN_142adf3b0`).
- **Conséquence :** n'importe quel point d'une cellule gagnante peut porter le rocher minable, quel que soit le niveau du patch qui l'a créé. Seuls comptent le masque du point (Loose Rock au centre de son sous-patch, géologie, sol) et le tirage face aux modèles ordinaires.
  - Plusieurs points d'une même cellule peuvent tirer le rocher, ce qui va dans le sens des amas.
  - Le « niveau de naissance » (cvar `w_Scattering_ScreensizeCullPortion` : « spawn-level selection ») ne restreint donc que les modèles ordinaires.
- **Réglages lus dans le constructeur du programme** (`FUN_1429639c0`) :
  - `+0x1600` = profondeur calculée dans `SubmitScatteringOnPatch` (`FUN_142994040`) : au plus 4^d ≤ 65 536 points, et pas plus de 1 024 points par patch de base ;
  - `+0x15fc` = `DAT_14a315370` ;
  - `+0x13a8` = niveau relatif (L − 14).
- **Non lu :** de quel niveau sont les sous-patchs dont le centre donne l'étiquette. Les cvars `w_Scattering_FirstScatterRegionSize` et `w_Scattering_SubdivisionLevels` (« Number of hierarchy levels to subdivide scatter patches ») le fixent sans doute.

> **Correction (relecture du 2026-12-21, cadrage de l'étape 3).** Le « poids 1, quelle que soit la taille » ci-dessus est faux : voir « Choix du modèle relu » plus bas. La bande de taille (½ à 2 fois le point) s'applique aussi aux modèles minables, et le choix du modèle est exactement celui de `savrilium.py`.

**Confrontation avec les relevés** (sonde `--biome-sample`, Loose Rock au centre des tuiles des niveaux 10 à 20) :

| Point vu en jeu | Meilleur niveau | Loose Rock (seuil 0,1) | Maximum à ±40 m |
| --- | --- | --- | --- |
| Glacosite | 13 | 0,268, passe | — |
| Aphorite et dolivine (position du joueur) | 14 | 0,049, ne passe pas | 0,610 à 26 m |
| Dolivine (position du joueur) | 16 | 0,061, ne passe pas | — |

La règle « au moins un niveau a Loose Rock au centre de sa tuile » ne suffit donc pas pour l'aphorite et la dolivine, à moins que les rochers aient été à une vingtaine de mètres de la position relevée (celle du joueur, pas celle du rocher).

**Explication de l'utilisateur (2026-12-21) :** les deux cas sortent de la dispersion de surface.
- **Aphorite et dolivine du premier point :** elles viennent de la génération des grottes, pas de la dispersion de surface. Elles ne servent donc pas à valider la règle.
- **Dernière dolivine :** elle a été trouvée dans un biome herbeux. Elle relève des distributions Low Grass et High Grass (n° 18 et 19), qui dépendent de la végétation, reportée après la PR.

Aucun relevé ne contredit donc la règle Loose Rock. Seule la glacosite la teste, et elle ne passe qu'au niveau 13, le niveau de naissance des rochers minables. Elle ne permet donc pas de choisir entre « niveau 13 seul » et « au moins un niveau » (les autres niveaux valent 0).

### Comparaison des deux règles (sonde `--probe-nyx1 --loose-compare`, 2026-12-21)

- A : Loose Rock ≥ 0,1 au centre de la tuile de niveau 13.
- B : Loose Rock ≥ 0,1 au centre de la tuile d'au moins un des niveaux 10 à 20.
- Aucune des quatre distributions n'exige une autre étiquette.
- Durée : 6 min pour les quatre distributions, 160 millions de tuiles évaluées.

| Distribution | Gagnantes sur terre | A | B | Seulement B |
| --- | --- | --- | --- | --- |
| 15 | 6 951 798 | 303 364 | 1 462 860 | 79,3 % |
| 16 | 6 956 154 | 303 252 | 1 461 630 | 79,3 % |
| 17 | 141 000 | 6 243 | 29 657 | 78,9 % |
| 21 | 2 548 568 | 111 272 | 536 354 | 79,3 % |

**Lecture des résultats :**
- Chaque niveau seul retient environ 4,4 % des cellules sur terre, et les niveaux sont presque indépendants. B retient donc près de 5 fois plus de cellules que A.
- La glacosite vue en jeu est dans une cellule gagnante à 4,5 m, et elle n'est retenue qu'au niveau 13.
  - Si B était juste, il n'y aurait qu'une chance sur cinq environ que le seul niveau retenu soit justement le 13.
  - Ce seul relevé penche donc vers A, d'un facteur 5 environ, sans le prouver.

**Essai qui tranche, autour de Covalex Center R1YW67** (393,6051 / 564,9078 / 730,6908 km). Dans un rayon de 2 km, A ne prévoit aucun rocher à pied. B en prévoit quatre :

| Distribution | Position (km, repère `nyx1`) | Distance du hub | Cap calculé | Niveaux qui retiennent la cellule |
| --- | --- | --- | --- | --- |
| 15 | 393,1359 / 565,0958 / 730,7695 | 512 m | 74° | 10 |
| 15 | 393,1204 / 564,4535 / 731,2591 | 874 m | 9° | 10 et 18 |
| 21 | 393,7235 / 564,9088 / 730,6286 | 134 m | 226° | 10 |
| 16 | 393,5772 / 564,9127 / 730,6986 | 29 m | 61° | 10, sans doute dans la zone dégagée du hub |

- Le cap est compté depuis le nord (+Z) ; la convention de la boussole du jeu n'est pas vérifiée.
**Résultat en jeu (2026-12-21, serveur `pub-euw1b-sc-alpha-500-…-game-27`, shard 487).** Rien au point de 512 m. Rien non plus au point de 874 m, ni à la vue en tournant sur place, ni au ping. Sur la capture, la console donne la position du joueur dans `nyx1` : 393,1776 / 565,0071 / 730,9024 km. C'est à 150 m environ du point de 512 m à l'horizontale, 63 m plus haut. **Les deux cellules que seule B retient sont vides : avec la glacosite, cela va dans le sens de A (niveau 13 seul).** Réserve : une cellule gagnante peut rester vide si le modèle tiré est un rocher ordinaire. Deux cellules vides n'écartent donc pas B à coup sûr.

**Règle A codée (2026-12-21, décision de l'utilisateur).**
- **`PlanetBiomeTags.IsLooseRockAtCell`** : Loose Rock ≥ 0,1 au centre de la tuile de niveau 13 qui contient la cellule.
- **`PlanetCellWinners.Compute(…, tags:)`** : ajoute les distributions qui n'exigent que Loose Rock (15, 16, 17 et 21).
  - Une cellule est retenue si elle est sur terre et porte l'étiquette ; ces distributions entrent ensuite dans le départage.
  - Sans `tags`, le calcul ne change pas : la comparaison avec `autour.py` reste valable.
- **Test `Cellules_Loose_Rock_au_niveau_13`** : il retrouve les comptes de la sonde et la cellule de la glacosite. Il passe, comme les 26 tests de la suite.
- **Eau stagnante branchée ensuite (2026-12-21).** C'est la règle de `sadaryx.py`, validée en jeu sur un pouchweed.
  - **Conditions** (`PlanetBiomeTags.IsStagnantWaterAtCell`) :
    - au centre de la tuile de niveau 14 (122 m), poids du sol saturé > 0,5 et altitude < 15 m ;
    - au centre de la cellule, altitude > −8 m. Il n'y a pas de test de terre : cette condition en tient lieu.
  - **Poids du sol saturé** (`SaturatedSoilWeight`) : B-spline quadratique 3 × 3 sur la carte des sols (sol n° 4).
  - **Distribution concernée :** seulement la 20 (sadaryx). La 22 (pouchweed) est une plante, sans classe d'entité : elle n'est pas stockée et n'entre pas dans le départage.
  - **Test :**
    - il retrouve les 448 050 cellules gagnantes du rapport du 2026-12-19, et un compte gardé entre 1 131 et 2 686 ;
    - il retrouve les quatre amas calculés de `-sadaryx-positions.csv` et la cellule du pouchweed ;
    - 26 tests sur 26 passent.
  - **Décision de l'utilisateur (2026-12-21) :** l'écran montre le sadaryx, avec un signalement. En jeu, il n'apparaît pas en surface (bug STARC-227257) : les amas affichés peuvent être vides.
  - **Différence de niveau :** l'eau stagnante se lit au niveau 14, comme dans le script validé, alors que Loose Rock se lit au niveau 13. Le relevé du pouchweed n'a été vérifié qu'au niveau 14.
- **Pas traité :** la végétation (18, 19, 22 à 25).

- Un rocher à pied (béryl, glacosite, feynmaline ou aphorite) trouvé à 512 m ou à 874 m donnerait raison à B. Rien aux deux endroits irait dans le sens de A, avec une réserve : même dans une cellule gagnante, le modèle tiré peut ne pas être un rocher minable, et la géologie ou le sol du point peuvent ne pas convenir.

**Reste à vérifier**
- Le bornage du niveau (`+4` et `+0x70` des paramètres de la planète) : les niveaux 9 à 13 paraissent dans les bornes (première région de 16 000 m, soit le niveau 7), sans preuve.
- Le lien entre la cellule gagnante (grille de 8 m) et le modèle posé dessus : quel modèle, donc quel niveau, porte le minerai d'une cellule.
- Des relevés en jeu notant la **taille** du rocher minable, pour confirmer le niveau.

## Choix du modèle relu (exe LIVE 5.0.205.33738, cadrage de l'étape 3, 2026-12-21)

Relecture complète de `FUN_142b11ce0` (choix du modèle) et de `FUN_1429b1c20` (poids d'un modèle), demandée avant de coder l'étape 3. **Elle corrige la lecture précédente et rejoint `savrilium.py`.**

**Candidats d'une cellule gagnante** (distribution d, point de taille p, géologie g) :
- les modèles de la géologie, toutes classes de taille (0 à 10), dans l'ordre du fichier ; au plus 12 candidats de poids non nul ;
- **modèle qui porte d** (bit d du masque `+0x18`) et dont la taille est dans la plage de d (`assetSizeRange`) : poids de départ 1 ;
- **autre modèle** (ordinaire, ou minable hors de la plage) : écarté si sa taille est ≥ `+0x15c` = **1,0 m** (`w_Scattering_ResourceGridMaxRockSize`, `DAT_14a311534`, lu dans `DoScattering`). Sinon, poids de départ = probabilité du modèle (`+0x20`) s'il est plus grand que le point, 1 − probabilité s'il est plus petit.

**Poids final** (`FUN_1429b1c20`, appelée avec la bande de taille active) = poids de départ ×
- la probabilité de la classe de taille de la géologie (`sizeProbabilities[int(n × affleurement min)]`) ;
- **0 si la taille du modèle sort de [p/2, 2p]**, pour tous les modèles, minables compris ;
- la pente (1 dans la plage du modèle, 0 au-delà) ;
- le facteur du sol et celui de l'affleurement ;
- puis arrondi en demi-précision (float16).

**Tirage** : même hachage que le Python (`s·0x32b + 0x13 + n°·0x25`, puis `s·0x30 + 0x8b7`). Le minerai n'est gardé que si le modèle tiré porte d (`FUN_142adf3b0`).

**Conséquences :**
- Pour Nyx I, le plus petit modèle mesure 1,08 m : aucun modèle ordinaire n'entre en concurrence. Le choix se réduit aux modèles minables, comme dans `savrilium.py`.
- Le moteur générique doit quand même garder la concurrence des modèles de moins de 1 m, pour d'autres géologies.
- **Les niveaux de points se déduisent des tailles** : un modèle de taille S ne peut naître que sur un point de taille p ∈ [S/2, 2S], avec p = 2 × 122,07 m / 2^L.
  - Savrilium (5,63 à 15,9 m) : niveaux 3 à 6, les 22 points de `savrilium.py`.
  - Sadaryx (modèle 0100, 1,08 m) : niveaux 7 et 8, ceux de `sadaryx.py`.
  - La profondeur dépend de la caméra dans le jeu, mais le résultat ne change pas tant que le joueur est assez près pour que ces niveaux soient générés (cases ≥ 0,48 m, niveau 8 au plus).
- La remarque « le niveau de naissance ne compte pas » (plus haut) ne vaut donc pas pour la taille du point. La règle A de Loose Rock (niveau 13), choisie alors sur un seul essai en jeu, est fausse : voir la section suivante.

## Où l'étiquette est lue : le coin de la tuile de 122 m (2026-12-23)

**Lu dans l'exe.** Le terrain est généré par morceaux de niveau 7 à 14. Chaque morceau est découpé en carrés de 122,07 m (niveau 14), quel que soit son niveau (`0x142994040`, `0x142abc6a0`). La génération (`0x142b08a40`) lit l'étiquette une fois par carré, au centre moins une demi-tuile (`+0x1604`), donc à son **coin**, du côté des petits u et v.

**Règle retenue**, dans `PlanetBiomeTags` : une cellule (cx, cy) prend l'étiquette du point (⌊cx / 16⌋ × 122,07 m, ⌊cy / 16⌋ × 122,07 m) de sa face. Loose Rock demande une valeur ≥ 0,1 en ce point. Stagnant Water y lit l'altitude (< 15 m) et le poids du sol saturé (> 0,5).

**Comparaison avec les relevés en jeu :**

| Relevé | Valeur au coin | Prévu | Vu en jeu |
|---|---|---|---|
| 3 rochers de béryl (face 1, cellule 24013, 18784) | 0,87 | oui | oui |
| Glacosite près de Fort Omar | 0,30 | oui | oui |
| Feynmaline à 1 771 m du point du 23/12 | 0,91 | oui | oui |
| Cellules d'essai à 512 m et 874 m de Covalex Center | 0,00 | non | non |
| Feynmalines à 732 m et 1 522 m du point du 23/12 | 0,00 | non | non |
| Pouchweed (face 4, cellule −34858, −89497) | eau stagnante | oui | oui |
| Amas de 51 sadaryx | altitude 25,1 m | non | non |
| Amas de 5 sadaryx | altitude 28,0 m | non | non |
| Amas de 8 sadaryx (18,0634 / 992,0988 / −124,1891) | eau stagnante | oui | **non** |

L'ancienne règle (centre d'une tuile de niveau 13) donnait « non » pour le béryl.

**Sadaryx.** Les deux amas vides s'expliquent donc par une erreur du calcul. Cela ne prouve pas que le sadaryx apparaisse ailleurs : les joueurs signalent un bug (STARC-227257).

**Visite du 2026-12-23 (12:39 UTC).** L'utilisateur s'est placé à 16 m de l'amas de 8 cristaux, le plus gros des quatre encore prévus : rien au sol, aucun marqueur de sadaryx. Le HUD y affiche en revanche deux marqueurs « Pouchweed + 73 », plante qui dépend de la même étiquette « eau stagnante » (leur distance n'est pas lisible sur la capture). C'est la première visite d'un amas prévu par la règle corrigée. Elle va dans le sens du bug du jeu, sans le prouver : confiance de l'amas moyenne, un seul serveur (build 13478997, plus récent que le client 13468618). Restent trois amas, de 3, 1 et 1 cristaux.

**Non expliqué :** le HUD annonçait 4 rochers d'hephaestanite près de −977,337 / 178,813 / 139,669 km, le calcul n'en prévoit qu'un.

**Visites du 2026-12-23 au soir, après le hotfix 5.0.205.51942.** Premier sadaryx trouvé en surface :

| Amas (km, repère `nyx1`) | Prévu | Vu | Remarque |
|---|---|---|---|
| −842,8420 / −350,7280 / 408,1901 | 3 | **3** | coin de tuile à 2,0 m, les 3 rochers passent la règle de la roche nue |
| −818,1989 / −433,0277 / 378,2488 | 1 | 0 | coin à 11,8 m ; 6 rochers possibles, 1 seul passe la règle : cas limite |
| −706,3117 / −308,9418 / 636,9365 | 1 | 0 | confiance faible : affleurement 0,324 pour un minimum de 0,30, sol 0,92 m pour un maximum de 1 m |

Le calcul du sadaryx est donc juste au moins une fois. On ne sait pas si l'amas de 8, vide avant le hotfix, l'est toujours : il faudrait y retourner pour savoir si le hotfix a corrigé STARC-227257.
