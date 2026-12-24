# TODO list

## global
- [X] 20/11/2026 : Passer à avalonia 12

## Ecran liste d'objet
- [X] 23/11/2026 : Ajouter les informations sur les objets craft
- [X] 23/11/2026 : Ajouter une case à cocher, active par défaut, pour masquer les objets nommés « <= PLACEHOLDER => » (demande d'utilisateurs)


## Ecran mon hangar
- [X] Ajouter une vue pour voir le loadout des vaisseaux

## Ecran liste des BP
- [X] Ajouter les informations sur les éléments détenus si l'inventaire est déjà chargé pour savoir si on peut le craft ou non
- [ ] Dans la liste des missions accrochées à un pool, trouver une mise en perspective des missions inactives/pas prêtes
- [ ] Permettre la navigation vers les missions en cliquant sur le nom

## Ecran minage
- [ ] Valider les contrôles `mx-` de l'écran Minage avec la charte graphique (`Style/SxTheme.axaml`, conventions de design, tokens) : les intégrer à la charte ou les remplacer par ses contrôles
- [ ] Valider le style `res-link` des liens vers l'écran Minage dans l'écran Blueprints (or et souligné au survol) avec la charte graphique

- [x] Signatures des rochers de Nyx I dans la base (`MineralSignatures`, 23/12/2026) : la base garde la signature ordinaire et celle de Nyx I (14 minerais), et le scan précise « Nyx I ». Base version 14, reconstruite une fois chez chaque utilisateur. Détail et valeurs communes dans `Datafiles/MineralSignatures.md`. À vérifier en jeu.
- [ ] Écran Minage : les 14 rochers V5 de Nyx I manquent dans la liste (`MiningKindOf`, `ShipRocks`). À faire dans une autre PR (décision du 23/12/2026).

## Ecran carte des rochers et overlay de guidage (Nyx I)
- [x] Corriger le calcul du terrain (23/12/2026) : le jeu utilise une latitude et une longitude approchées, ce qui faussait environ 64 % des amas affichés sous 23° de latitude. Les 19 minerais ont été recalculés. Les listes `Documents/2026-12-19-nyx1-*.csv` gardent l'ancienne erreur.
- [x] Corriger la lecture de la carte de géologie et de sol (23/12/2026) : le jeu lit le pixel le plus proche (`0x1428f4910`, `0x142ac8290`), StarXelem lisait le pixel inférieur. Environ 11 % des amas des 13 minerais liés à la géologie ou au sol étaient faux, et presque autant manquaient. Vérifié en jeu : 2 rochers d'or vus, 2 prévus après correction, 0 avant. La carte des terres (`Land`), calculée par StarXelem, garde le pixel inférieur (`PlanetTerrain.LandIndex`).
- [x] Corriger les étiquettes de biome du béryl, de la glacosite, de la feynmaline, de l'aphorite et du sadaryx (23/12/2026) : le jeu les lit au coin de la tuile de 122 m (`0x142b08a40`), et non au centre d'une tuile de niveau 13 ou 14. Cette règle retrouve tous les rochers vus en jeu et retire les deux amas de sadaryx trouvés vides. Détail dans `2026-12-21-nyx1-etiquettes-biome.md`.
- [x] Vérifier en jeu un des amas de sadaryx encore prévus (23/12/2026) : l'amas de 8 cristaux (18,0634 / 992,0988 / −124,1891) est vide, alors que du pouchweed, lié à la même eau stagnante, est signalé sur place. Le bug des joueurs (STARC-227257) est l'explication la plus probable ; l'avertissement de l'écran carte reste. À revoir après un correctif du jeu.
- [ ] Sadaryx TROUVÉ en jeu le 23/12/2026, après le hotfix 5.0.205.51942 : amas de 3 (−842,8420 / −350,7280 / 408,1901), 3 vus pour 3 prévus. L'amas de 1 (−818,1989 / −433,0277 / 378,2488) est vide : 1 seul des 6 rochers possibles passe la règle de la roche nue, cas limite. L'autre amas de 1 (−706,3117 / −308,9418 / 636,9365, confiance faible) est vide aussi. Textes de l'écran carte nuancés le même jour (choix de l'utilisateur) ; retirer le bandeau si l'amas de 8, vide avant le hotfix, est trouvé. À faire : le revisiter.
- [ ] Hephaestanite à 2,6 km du même endroit : l'étiquette du jeu annonce 4 rochers, le calcul n'en prévoit qu'un, même après correction. Cause inconnue.
- [x] Essai en jeu au point A (LIVE 5.0.205.51942, 2026-12-23) : 11 des 12 étiquettes du HUD étaient prévues, distances à 1 m près quand elles sont lisibles au mètre. Le « groupe de 2 cuivres à côté du 4 » est l'amas prévu à 1,86 km dans la même direction : le HUD réunit sous une seule étiquette les amas du même minerai alignés à l'écran (« ALUMINUM +7 » = 5 à 1 157 m et 3 à 1 463 m) et affiche la distance du plus proche.
- [ ] Feynmaline vue à 1,1 km du point A (« +3 ») et absente de la liste : cellule (−128134, 925) de la face 1, étiquette Loose Rock calculée à 0,052 pour un seuil de 0,1 (27 rochers prévus si elle passait). Valeur sensible au moindre écart de terrain : l'étiquette n'entre pas dans la confiance.
- [x] Troisième relevé en jeu (2026-12-23), à −707,0249 / −710,7476 / 15,6620 km (50 km au sud de B) : 16 étiquettes du HUD sur 16 prévues (217,8 m pour 217,6 ; 309,0 pour 309,1 ; 526,0 pour 525,9), dont 3 feynmalines et 1 glacosite (24 et 39 rochers annoncés pour 25 et 39 prévus). Prévus dans la vue mais sans étiquette : 1 cuivre, 1 bexalite et 1 feynmaline, tous entre 2,5 et 2,8 km ; vers 2,9 km le HUD n'annonce qu'une partie des rochers.
- [x] Essai en jeu au point B : remplacé par le troisième relevé (accord de l'utilisateur, 2026-12-23). Affichage « · Nyx I » du scan vérifié en jeu le même jour (2 120 : 1× Copper (Ore) · Nyx I).
- [x] Overlay : pouvoir l'afficher et le masquer sans quitter le jeu (23/12/2026, Alt+F7 confirmé en jeu) : Star Citizen désactive les raccourcis globaux de Windows quand il est au premier plan (clavier ouvert par DirectInput avec `DISCL_NOWINKEY`) ; `RawKeyboardListener` prend le relais, pour l'overlay comme pour le scan.
- [x] Afficher la distance parcourue depuis le dernier `/showlocation` (23/12/2026, validé en jeu pour le vol en ligne droite) : l'overlay estime la position avec la vitesse et le cap de la télémétrie, et affiche la distance restante « ~ … estimé » et la distance parcourue.
    - [ ] Déplacement vertical pur aux propulseurs : il augmente la distance parcourue. L'utilisateur le teste en jeu avant de décider si ce compteur ne garde que le déplacement horizontal.
    - Limite : la télémétrie donne le cap du nez, pas la direction du déplacement ; un vol en crabe ou en marche arrière fausse la position estimée.
- [x] Alléger le calcul et l'ouverture de la carte de Nyx I (23/12/2026) : 3,3 Go au plus haut au lieu de 13,3 Go, 4 min en Release sur un 7950X, résultats identiques.
    - [x] Accélérer le calcul (24/12/2026) : 56 s au lieu d'environ 4 min 50 sur le même PC, 1 616 867 amas identiques.
    - [ ] Pistes restantes (mode « en jeu », calculer moins) : `2026-12-23-nyx1-pistes-optimisation.md`.
    - [ ] Revue de code de la PR 24 (`2026-12-24-revue-code-pr24.md`) : lots A et B faits le 24/12/2026 ; lots C (répétitions) et D (découpage des gros fichiers) à faire dans des PR à part.
    - [ ] La version du jeu est identifiée par canal et numéro : passer de LIVE à HOTFIX avec le même numéro (13468618) redemande un calcul complet, alors que les résultats sont identiques.
- [x] Étape 8, essai en jeu à deux endroits (A fait, B remplacé par le troisième relevé ; écart attendu < 50 m, points en km dans le repère `nyx1`) : A −717,2130 / −701,8611 / 5,9271 (4 cuivres) ; B −706,4640 / −710,1700 / 65,6885 (1 cuivre).
- [x] Automatiser la récupération de la position (lecture de l'écran codée le 23/12/2026, suivi validé en jeu le même jour, voir `2026-12-23-nyx1-lecture-position-ecran.md`), car taper `/showlocation` régulièrement est pénible (demande du 23/12/2026). Pistes à comparer :
    - lecture de l'écran : l'utilisateur affiche la console (`r_DisplayInfo`), l'application capture la zone et lit les caractères de la position `nyx1` (la capture d'écran et le lecteur ONNX du scan de signatures peuvent servir de base) ;
    - automatisation du clavier : l'application tape la commande à la place de l'utilisateur. Vérifier avant tout que les conditions d'utilisation du jeu et l'anti-triche (Easy Anti-Cheat) l'acceptent : risque de sanction du compte.

## Ecran liste des missions
- [ ] Ajouter la notion de mission d'introduction utilisée par les générateurs (exemple battaglia_generator.xml). Ces missions ne sont faisables qu'une seule et unique foisn mais sans qu'une condition soit présente pour la rendre inaccessible à un moment donné.
- [ ] Ajouter les liaisons entre les missions quand elles sont hiérarchiquement liées (par tag, pas introduction ou autre)
- [ ] Mettre en relief les missions pas prêtes ou inactives
- [ ] Trouver la règle de calcul de la réputation calculée et l'implémenter

## architecture/general
- [ ] Mettre en place un système plus souple pour piloter l'interface et permettre à l'IA d'être autonome.
