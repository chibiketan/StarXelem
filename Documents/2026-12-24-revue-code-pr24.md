# Revue de code de la PR 24 (carte de Nyx I)

Revue du 2026-12-24, sur le commit `6663080` : 146 fichiers, environ 17 900 lignes ajoutées. Aucun code n'avait été modifié à ce stade. Chaque point porte un numéro, pour choisir facilement ce que l'on fait ou non.

## Suite donnée (2026-12-24)

Les **lots A et B** sont faits, dans la PR 24. Les **lots C et D** sont faits ensuite, ensemble, sur la branche `refactor/carte-lot-c`. Les numéros de ligne cités plus bas sont ceux du commit relu.

- **Calcul des rochers : 56 s au lieu d'environ 4 min 50**, planète entière, 19 minerais. Les 1 616 867 amas sont identiques à ceux de l'ancien calcul, sur toutes les colonnes.
- **Carte :** l'image n'est refaite que si la vue, les couches ou les amas changent. Survol de la planète entière avec les 19 minerais (829 125 amas) : 7 ms par mouvement, contre 685 ms pour refaire l'image.
- **Tests :** 145 réussis, 0 échec, 1 ignoré volontairement. Trois sont nouveaux ou complétés : échec de lecture oublié (1.1), lectures d'écran qui ne se croisent plus (1.10), minerais finis par version (3.6).
- **Essayé dans une fenêtre simulée, hors du projet :** 1.4 (glissement interrompu, carte et curseur) et 1.5 (poignées confondues).
- **Relu dans le code seulement :** 1.2, 1.3, 1.6, 1.7 et 1.8.
- **Écarts avec ce que je proposais :** noms `MediumTileSize`, `BiomeTileSize` et `TilePixels` (5.4) ; `RotationHours` et `SplatHeight` gardés, car la sonde les affiche (6.2) ; les lignes de plus de 200 caractères de `SettingsTabView.axaml` restent, car ce sont des textes affichés (5.7).

### Lot C

- **Résultats identiques :** planète entière recalculée avec l'ancien et le nouveau code, 1 616 867 amas, 1 794 lieux et 19 minerais comparés sur toutes les colonnes, aucun écart.
- **Calcul (3.1, 3.3 à 3.5, 4.3, 4.5, 5.5) :** `PlanetMapFormat`, `LocalFrame`, `PlanetGrid`, `PlanetMath`, `PlanetBareRockRule` ; un fichier par type dans les trois fichiers cités.
- **Base et méthodes longues (3.7, 4.6) :** lectures et ajouts de `PlanetMapStore` par deux aides ; `RunAsync`, `PlanetCellWinners.Run`, `UpdatePanel` et `PlanetOverlayState.Build` découpés en étapes.
- **Déclencheurs et Windows (3.2, 3.8) :** `Services/Triggers/` (`GlobalTrigger`) et `Services/Win32/` (`MessageLoopThread`, une seule boucle de messages au lieu de trois). Les noms des réglages enregistrés ne changent pas.
- **Vues et rangement (3.9, 4.4, 4.7) :** contrôle `IconLabel`, aide `FindBrush`, `PlanetMapScreenshotScenario`, `SettingNames`, modèle des caractères dans `Resources/`.
- **Tests (6.3) :** la planète est lue une seule fois, par le code de l'application (`PlanetMapDataLoader`), et les cellules gagnantes sont partagées : 27 s au lieu de 43 s. Deux tests nouveaux sur l'écoute du presse-papiers et les raccourcis.
- **Petits changements visibles :** l'âge de la position dans le bandeau de la carte est arrondi à la minute inférieure, comme dans l'overlay ; un dénivelé de −0,3 m s'affiche « +0 » et non « −0 ».

### Lot D

- **Carte (4.1) :** `PlanetMapControl` passe de 1 105 à 390 lignes, plus 103 pour la souris. Le dessin est dans `Components/PlanetMap/` : fond, quadrillage, amas et rochers, habillage.
- **Écran (4.2) :** un ViewModel et une vue par bloc : calcul, couches, filtres, fiche d'amas, position, recherche. `PlanetMapTabViewModel` les relie (288 lignes au lieu de 1 467 en 4 fichiers) et `PlanetMapTabView.axaml` passe de 637 à 225 lignes.
- **Même affichage :** les mêmes clics rejoués avant et après dans une fenêtre simulée (menu, filtres, curseur, déplacement, zoom, fiche, cible, recherche, rochers de près) donnent 30 images identiques au pixel près. Dans l'application réelle, à 150 % d'échelle Windows, seul le bord du champ de recherche change, d'une fraction de pixel.
- **Mémoire, lots C et D :** calcul de la planète entière, 1,75 à 1,87 Go au plus haut avec la 0.5.0, 1,86 à 1,93 Go maintenant (deux passages chacun, écart du même ordre qu'entre deux passages). Écran carte : 3 890 Mo avant le lot D, 3 888 Mo après, lecture du p4k comprise.

## En bref

- **Aucun défaut bloquant.** Le calcul est juste (143 tests réussis, valeurs vérifiées en jeu) et le code suit les conventions du projet. J'ai trouvé 10 petits défauts, surtout des cas d'échec mal rattrapés.
- **Le calcul des rochers peut passer d'environ 4 min à moins d'une minute**, avec des rochers identiques. C'est mesuré sur 1/8 des cellules des 19 minerais, pas encore sur la planète entière.
- **La carte est entièrement redessinée à chaque mouvement de souris** : 10 ms avec le savrilium seul, mais 260 ms avec les 5 minerais les plus fréquents affichés et 600 ms avec les 19.
- **Le point faible est la propreté** : les mêmes calculs et les mêmes textes sont réécrits à plusieurs endroits, quelques fichiers sont trop gros, et 29 lignes de commentaires renvoient à des scripts Python absents du dépôt.

Effort : **S** = moins d'une heure, **M** = une demi-journée, **L** = une journée ou plus (ordres de grandeur pour un développeur).

## 1. Défauts à corriger

| N° | Où | Problème | Correction | Effort |
|---|---|---|---|---|
| 1.1 | `PlanetMapDataService.cs:113`, `PlanetMapTabViewModel.Details.cs:33` | Une lecture qui échoue une fois (signatures, préparation des rochers de près) est gardée en mémoire : elle échoue ensuite toujours, jusqu'au redémarrage ou au changement de version. | Oublier la tâche en échec pour pouvoir réessayer. | S |
| 1.2 | `PlanetMapControl.cs:791` | Un amas dont les rochers n'ont pas pu être calculés n'est plus jamais redemandé. | Retirer l'amas de `_requestedRocks` en cas d'échec. | S |
| 1.3 | `PlanetMapTiles.cs:152-196` | Seule `IOException` est attrapée à l'écriture d'une tuile. Avec une autre erreur (accès refusé), la tuile ne s'affiche jamais et rien n'est journalisé. L'image est aussi écrite directement : un arrêt au mauvais moment laisse un fichier tronqué. | Attraper et journaliser, écrire dans un fichier temporaire puis renommer. | S |
| 1.4 | `PlanetMapControl.cs`, `RangeSlider.cs` | La perte de capture de la souris (Alt+Tab pendant un glissement) n'est pas gérée : la carte ou le curseur continue de suivre la souris. | Traiter `OnPointerCaptureLost` comme un relâchement. | S |
| 1.5 | `RangeSlider.cs:103` | Quand les deux poignées sont tout à droite, un clic au centre ou à droite prend celle du haut, qui ne peut plus bouger. | Choisir la poignée selon le sens du premier mouvement. | S |
| 1.6 | `Win32ClipboardPositionService.cs:141` | Si le presse-papiers reste occupé 250 ms, la copie de `/showlocation` est perdue sans message. | Le signaler comme les autres copies refusées. | S |
| 1.7 | `PlanetMapTabViewModel.cs:344` | Le message du dernier échec de calcul passe avant l'état de la base : après un changement de version du jeu, il parle encore de l'ancienne. | Effacer l'échec au changement de version. | S |
| 1.8 | `PlanetCellWinners.cs:35, 225, 227` | Le calcul suppose 32 distributions au plus (26 aujourd'hui) sans le vérifier. Si le jeu en ajoute, le résultat serait faux ou le calcul planterait sans explication. | Contrôle explicite au départ, avec un message clair. | S |
| 1.9 | `Nyx1Probe.cs:622` (outil CLI) | Le contrôle attend encore 1 507 422 cellules de savrilium ; la bonne valeur est 1 507 278 depuis les corrections du 2026-12-23. Il affiche donc toujours « ÉCART ». | Voir 6.1. | S |
| 1.10 | `ScreenPositionService.cs:186` | Changer le rythme de lecture lance une nouvelle boucle sans attendre la fin de l'ancienne : deux lectures peuvent se croiser un court instant. | Attendre l'ancienne boucle. | S |

## 2. Algorithmes à améliorer

### 2.1 Calcul des rochers : 9 fois plus rapide, à résultat identique

J'ai testé quatre idées sur une copie du code, hors du projet, avec le vrai `Data.p4k` :

1. **Faire le tirage d'abord.** Le tirage qui décide si le rocher existe ne coûte presque rien, mais il est fait en dernier, après tout le calcul du terrain. Si le tirage dépasse déjà le poids maximal possible, le point peut être écarté tout de suite.
2. **S'arrêter au premier rocher pour la confiance.** Les 9 variantes cherchent seulement si l'amas existe encore ; elles calculent pourtant tous ses rochers.
3. **Garder les 4 tuiles de relief de la cellule.** Tous les points d'une cellule relisent les mêmes tuiles, jusqu'à 340 fois.
4. **Ignorer les points déjà bloqués** par un rocher plus gros.

| Étape (1/8 des cellules) | Actuel | Nouveau |
|---|---|---|
| 12 minerais courants et savrilium | 11,5 s | 2,2 s |
| Glacosite et feynmaline | 13,6 s | 0,8 s |
| Dolivine | 5,5 s | 0,5 s |
| Aphorite, béryl et sadaryx | 0,3 s | moins de 0,1 s |
| **Total des 19 minerais** | **30,8 s** | **3,5 s** |

- **Vérifié :** les rochers (position, modèle, poids, altitude, pente) et la confiance sont identiques sur tout l'échantillon.
- **Estimation pour la planète entière :** environ 28 s au lieu de 246 s. Il faut y ajouter la lecture du jeu (7 s), les cellules gagnantes (10 s) et l'enregistrement, qui ne changent pas.
- **À savoir :** le compteur `UnsupportedModels`, utilisé par la sonde CLI et les tests, ne serait plus exact, car des points seraient écartés avant d'être étudiés.
- **Risque :** faible, à condition de comparer la planète entière avec `planets.db` avant de valider. **Effort : M.**

### 2.2 Carte redessinée à chaque mouvement de souris

`PlanetMapControl.cs:335`. Mesure de la projection et du dessin des amas seuls, sans le fond ni les textes, dans une image de 1500 × 1000 :

| Affichage | Planète entière | Vue de 500 km |
|---|---|---|
| Savrilium (12 430 amas) | 10 ms | 1 ms |
| Cuivre (78 255) | 56 ms | 2 ms |
| 5 minerais les plus fréquents (358 753) | 258 ms | 11 ms |
| Les 19 minerais (829 125) | 607 ms | 30 ms |

- **a.** Garder l'image et ne la refaire que si la vue ou les données changent : le survol ne coûte presque plus rien. **Effort S-M, risque faible.**
- **b.** Pour le déplacement et le zoom de loin, ne dessiner qu'un point par pixel. L'image change légèrement là où les points se superposent. **Effort M, à décider après a.**
- **c.** Au passage, réutiliser les curseurs de souris, recréés à chaque mouvement (l.309, 333).

### 2.3 Gains plus petits

- **a.** Étiquettes de biome (`PlanetBiomeTags.At`) : lues au coin exact d'une tuile, elles calculent 3 coins sur 4 pour un poids nul. Les sauter rend cette lecture 2,7 fois plus rapide (366 ms contre 984 ms pour 300 000 points, aucun écart). **Effort S.**
- **b.** La même étiquette est recalculée pour chaque cellule et chaque distribution, alors que 256 cellules partagent une tuile (non mesuré). **Effort S-M.**
- **c.** Comparaisons de texte dans la boucle la plus chaude (`DistType == "eTagSet"`, `"eMineable"`) : une énumération est plus claire et plus rapide (non mesuré). **Effort S.**
- **d.** Filtre par taille dans `PlanetMapStore.cs:310` : recherche dans un texte « 1,2,3 » sur tous les amas (non mesuré). Lié au format de la base : à garder tant que ce n'est pas gênant.

## 3. Répétitions

| N° | Ce qui est répété | Proposition | Effort |
|---|---|---|---|
| 3.1 | Distances, caps, durées, signe moins et « rochers prévus » mis en forme dans `PlanetMapControl.cs:997, 1013, 1061`, `PlanetOverlayState.cs:159-162`, `PlanetMapTabViewModel.Selection.cs:204, 287`. Les arrondis diffèrent déjà (1 ou 2 décimales). | Une classe `PlanetMapFormat`. | M |
| 3.2 | Les deux déclencheurs (raccourci et joystick) : `PlanetOverlayService.cs:88-134` et `ScanSignatureOrchestrator.cs:76-119` ont la même logique. | Une classe commune, et `ScanTrigger…` renommé en `Trigger…` puisque l'overlay s'en sert aussi. | M |
| 3.3 | Géométrie : passage cube → sphère (`PlanetMapControl.cs:684`, copie de `PlanetTerrain`), repère nord/est écrit 4 fois, distance 4 fois, normalisation 5 fois, angle de virage 2 fois (`CompassBar.cs:86`, `PlanetOverlayState.cs:152`). | Compléter `UnitVector` et ajouter un petit type « repère local ». | M |
| 3.4 | Grille : taille de cellule (6 fois), cellule → tuile, position sur la face. | Un type `PlanetGrid`. | M |
| 3.5 | Terrain : `Smooth` (3 fois), interpolation entre 4 pixels (5 fois), formule de l'affleurement et du sol (2 fois), classe de taille (3 fois). | Une classe `PlanetMath` et deux méthodes sur `PlanetTerrain`. | M |
| 3.6 | « Minerai fini pour cette version » : `PlanetMapTabViewModel.cs:369, 417, 430` et `PlanetRockComputeService.cs:98`. Préparation de `SaveContextAsync` : `PlanetRockComputeService.cs:125` et `PlanetMapTabViewModel.cs:255`. | Une méthode sur le résumé, une dans le service de données. | S |
| 3.7 | `PlanetMapStore.cs` : le même bloc de lecture et d'insertion 5 fois chacun. | Deux aides : environ 150 lignes en moins. | M |
| 3.8 | Fonctions Windows : `Win32ClipboardPositionService.cs:176-260` redéclare ce qui existe dans `NativeMethods.cs` ; la boucle de messages existe 3 fois. | Regrouper dans `Services/Win32/`. | M |
| 3.9 | Vues : bloc « icône + texte » 8 fois dans `PlanetMapTabView.axaml` ; `Brush(clé)` dans 3 contrôles ; deux enregistrements presque identiques dans `SettingsTabViewModel.cs`. | Un petit contrôle, une aide commune, une méthode commune. | S-M |
| 3.10 | Rochers `_v5` de Nyx I reconnus à 3 endroits (`IMineralSignatureExtractor.cs:18`, `MiningCatalogFilter.cs:38`, `PlanetMapGeo.cs:142`), avec deux règles différentes. | Une seule règle. | S |

## 4. Code au bon endroit

| N° | Fichier | Proposition | Effort |
|---|---|---|---|
| 4.1 | `PlanetMapControl.cs` (1 079 lignes) | Séparer fond, amas et rochers, habillage (lieux, trace, cible), souris. | L |
| 4.2 | `PlanetMapTabViewModel` (4 fichiers, environ 1 500 lignes) et `PlanetMapTabView.axaml` (658 lignes) | Découper en 4 blocs, vue et ViewModel ensemble : calcul, couches et filtres, fiche d'amas, position. | L |
| 4.3 | `PlanetRockPlacement.cs` (661 lignes) | Sortir la confiance, la règle de la roche nue et les amas. | M |
| 4.4 | `MainWindowViewModel.cs:744-755`, `PlanetMapTabViewModel.Details.cs` (`SimulatePlayer`) | Le scénario de capture d'écran n'a pas sa place dans ces ViewModels : une classe dédiée, et l'analyse des options dans `AppConfig`. | S-M |
| 4.5 | `PlanetMapGeo.cs` (6 types), `IPlanetMapStore.cs` (7), `PlanetMapView.cs` (4) | Un fichier par type important. | S |
| 4.6 | `PlanetRockComputeService.RunAsync`, `PlanetCellWinners.Run`, `UpdatePanel`, `PlanetOverlayState.Build` (80 à 130 lignes chacune) | Découper en étapes nommées. | M |
| 4.7 | Réglages (`MapOverlayX`, `MapScreenReadEnabled`…) définis dans chaque service ; `display-info-glyphs.json` hors de `Resources/` | Les ranger avec les autres. | S |

## 5. Nommage et commentaires

- **5.1 Renvois introuvables.** 29 lignes citent `savrilium.py`, `sensib.py`, etc., et d'autres « l'annexe A du rapport » ou « la note d'implémentation », absents du dépôt. Les remplacer par l'explication elle-même et garder les adresses du code du jeu. **S-M**
- **5.2 Étapes du projet.** « Sous-étape 6a, 6b, 6c » et « étape 4 » dans 6 commentaires ne diront rien à un futur lecteur. **S**
- **5.3 Commentaires mal placés.** Résumés empilés dans `ScanModels.cs:7-8` et `Nyx1Probe.cs:390-391` : `CapturedFrame` a perdu le sien. **S**
- **5.4 Un nom, trois sens.** `TileSize` vaut 61 m, 122 m ou 256 pixels selon la classe. Je propose `ReliefTileSize`, `BiomeTileSize` et `TilePixels`. **S**
- **5.5 Noms trop courts** dans les calculs : `D3`, `Q`, `N24`, `qq`, `sg`, `vv`, `us`, et des nombres sans nom (4096, 0,252, 0,983). **M**
- **5.6 État déduit d'un texte.** `PlanetOverlayViewModel.cs:74` teste si le texte commence par « Droit » : une valeur dans l'état est plus sûre. **S**
- **5.7 Détails.** Nombres 3000 et 4000 et types de minage en texte (`Layers.cs:255`) ; seuil de 60 s défini deux fois (`PlanetOverlayState.cs:45`, `Selection.cs:21`) ; champs et constantes au milieu de quelques classes ; 7 lignes de plus de 200 caractères. **S**

## 6. Code inutile, tests et documents

- **6.1 Sonde `--probe-nyx1`** (`Nyx1Probe.cs`, 1 018 lignes). Elle a servi à mettre le calcul au point ; les tests refont maintenant ses contrôles. Je propose de ne garder que les listes utiles (`--list-assets`, `--list-tags`, `--sntp`, `--cull-levels`). **S-M**
- **6.2 Code sans usage dans l'application :**
  - utile seulement à la sonde : `AtAveraged`, `RockFieldThreshold`, `PlanetCellDraw.Winners`, `CountWinners` ;
  - utile seulement aux tests : `PlanetMapView.Distance` ;
  - jamais lu : `CellSizeForRadius1e6`, `HarvestableSetupRecord`, `CliffProbability`, `LastSyncUtc`, la branche `null` de `InvalidateClusters` ;
  - référence `StarBreaker.CryChunkFile` du CLI, sans usage. **S**
- **6.3 Tests.** Le chargement de la planète est recopié de l'application (3 versions) ; `PlanetMapTests.cs` contient 4 classes ; les cellules gagnantes sont recalculées dans 4 tests au lieu d'être partagées. **M**
- **6.4 Documents.** `src/CLAUDE.md` ne décrit pas les nouveaux dossiers (`Planet`, `Position`, `Telemetry`). Dans `TODO.md`, la lecture automatique de la position est faite mais pas cochée. **S**

## 7. Ce que je conseille

| Lot | Contenu | Quand |
|---|---|---|
| **A. Défauts et ménage** | 1.1 à 1.10, 3.6, 3.10, 5.1 à 5.4, 5.6, 5.7, 6.1, 6.2, 6.4 | Dans la PR 24 |
| **B. Vitesse** | 2.1, 2.2 a et c, 2.3 a et c | Dans la PR 24, avec comparaison de la planète entière |
| **C. Répétitions** | 3.1 à 3.5, 3.7 à 3.9, 4.3 à 4.7, 5.5, 6.3 | Une PR à part, juste après |
| **D. Grand découpage** | 4.1, 4.2 | Une PR à part, avec contrôle visuel de l'écran |

- **A et B** apportent un gain visible et touchent peu de code à la fois.
- **C et D** ne changent rien pour l'utilisateur et déplacent beaucoup de code. Les séparer garde la PR 24 relisable et rend une éventuelle régression facile à trouver.
- **À laisser de côté :** 2.2 b et 2.3 b et d, tant que rien ne gêne à l'usage.

## Ce que la revue ne couvre pas

- Les vues ont été relues dans le code, pas réessayées à l'écran.
- Les défauts de la partie 1 viennent de la lecture du code : je ne les ai pas provoqués.
- Les tests n'ont pas été relancés, puisque rien n'a changé depuis leur dernier passage aujourd'hui (143 réussis, 1 ignoré volontairement).
- Les mesures viennent de ce PC (Ryzen 9 7950X) ; les rapports devraient rester proches ailleurs, pas les durées.
