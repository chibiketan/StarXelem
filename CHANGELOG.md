## [0.5.2]
Version SC : 5.0.0

### Ajouté
- Écran Minage : les 14 rochers de vaisseau de Nyx I, signalés par « Nyx I ». Ils ont leurs propres réglages dans le jeu : à difficulté égale, leur masse est environ 7 fois plus faible que dans l'espace
- Carte de Nyx I : filtre « SCU », un curseur de 1 à 25 SCU et plus sur le plus gros rocher de l'amas. Il remplace le filtre par taille en mètres et ne s'applique pas aux gemmes. La carte redemande un calcul

### Modifié
- Carte de Nyx I : la fiche d'un amas donne les SCU calculés de chaque rocher, au lieu d'une fourchette. « ≈ » signale les modèles jamais mesurés en jeu, estimés d'après leur taille
- Carte de Nyx I : plus de SCU pour les gemmes minées à pied ou en véhicule, dont le nombre ne dépend pas de la taille du rocher

### Supprimé
- Carte de Nyx I : la mention « Prévu, non vu » de la fiche d'un amas, toujours identique

## [0.5.1]
Version SC : 5.0.0

### Ajouté
- Carte de Nyx I : bouton « Terrain », qui colore la carte par écosystème, géologie ou sol, et affiche de près les étiquettes de biome (roches éparses, champ de rochers, eau stagnante, trop sec pour l'herbe)
- Carte de Nyx I : bouton « Ajouter un point », pour enregistrer un endroit (à ta position ou d'un clic sur la carte) avec un nom, une icône, une couleur, une note et le serveur si tu veux, puis y revenir avec l'overlay
- Un avertissement s'affiche si le point vient d'un autre serveur que le tien
- Tes points s'affichent, se masquent et se retrouvent dans « Couches » et la recherche ; ils se partagent par un texte à copier
- Carte de Nyx I : l'amas, le lieu ou le point dont la fiche est ouverte est entouré d'un anneau blanc, et un bouton centre la carte dessus

### Modifié
- Carte de Nyx I : l'onglet « Amas » s'appelle maintenant « Fiche »

### Corrigé
- Carte de Nyx I : StarXelem ne plante plus quand on choisit un lieu dans la recherche
- Carte de Nyx I : positions des rochers plus justes (relief et pente mesurés comme le jeu), avec l'amas de sadaryx qui manquait à 272 km de Nam's Hub ; les amas de sadaryx annoncés mais vides en jeu ont disparu. La carte redemande un calcul

## [0.5.0]
Version SC : 5.0.0

### Ajouté
- Écran « Carte de Nyx I » : position calculée des rochers à miner en surface, pour 19 minerais, avec relief, lieux et hubs
- Ces positions sont des prévisions : un amas peut manquer, surtout en confiance faible ; certains amas de sadaryx sont vides en jeu, et la dolivine dépend de l'herbe, estimée d'après le climat
- Calcul fait sur ton PC à partir du Data.p4k, une fois par version du jeu (une à quelques minutes)
- Filtres par minerai, nombre et taille des rochers, pente et confiance ; fiche de chaque amas avec ses coordonnées et le hub le plus proche ; de près, les rochers un par un
- Ta position sur la carte : copie de /showlocation, ou lecture à l'écran de r_DisplayInfo (activable, rythme réglable)
- Overlay de guidage par-dessus le jeu (Alt+F7, modifiable) : distance et cap de la cible, estimation entre deux relevés
- Cap du vaisseau si « Game Telemetry » est activé dans le jeu
- Écran Minage : « Voir sur la carte » pour une ressource présente sur Nyx I
- Scan : signatures propres à Nyx I, signalées par « · Nyx I »

### Corrigé
- Les raccourcis clavier fonctionnent aussi quand le jeu a le focus
- StarXelem ne plante plus quand on relance le jeu

## [0.4.2]
Version SC : 5.0.0

### Corrigé
- Changement du service utilisé pour récupérer la liste des inventaires

## [0.4.1]
Version SC : 5.0.0

### Modifié
- Mise à jour de StarBreaker pour prendre en charge la version 5.0.0 de Star Citizen

## [0.4.0]
Version SC : 4.10.3

### Ajouté
- Scan de signature radar : un raccourci clavier ou un bouton de joystick lit la signature du HUD et indique en surimpression les minéraux correspondants (ex. « 5× Iron »). Jeu en fenêtré sans bordure
- Lecture par un modèle entraîné sur les polices du jeu : toutes résolutions, tous constructeurs, en une fraction de seconde
- Valeur lue rappelée dans la popup ; une signature inconnue affiche les plus proches
- Minage à la main et au véhicule : la popup signale une signature commune à plusieurs minéraux
- Paramètres « Scan de signature » : déclencheur, test du scan et de la popup
- Détail d'un objet : contenu des sacs de minage, caisses et réservoirs (ressource, qualité, quantité, remplissage) et soute minière des vaisseaux
- Écran Minage : rocher minable en vaisseau, composition, masse et gadget ; le loadout (un de tes vaisseaux ou tout vaisseau du jeu) indique s'il brise le rocher, sa masse max, la résistance et l'instabilité
- « Où le trouver » : lieux de chaque minerai par système
- « Meilleur loadout » : le meilleur de chacun de tes vaisseaux avec tes équipements, puis ceux à acquérir, selon masse max, extraction ou instabilité
- Blueprints : une ressource minable en vaisseau ouvre l'écran Minage
- Objets : colonne Taille des équipements de vaisseau, triable et filtrable

### Modifié
- Application allégée d'environ 24 Mo

## [0.3.2]
Version SC : 4.10.3

### Corrigé
- La récupération des inventaires du joueur utilise le nouveau service gRPC (l'ancien est obsolète)

## [0.3.1]
Version SC : 4.10.3

### Ajouté
- Clic sur le logo pour afficher ou masquer le nom des écrans du menu (choix conservé)
- Les données du jeu (objets, Mon hangar et loadouts, blueprints, réputations) sont conservées et réaffichées au démarrage, même jeu fermé ; chaque écran indique leur date
- Les données conservées illisibles sont supprimées et rechargées automatiquement
- Catégorie, taille et grade des équipements de vaisseau dans le détail d'un objet
- Peinture dans la fiche loadout des vaisseaux
- Dégâts par type, cadence et DPS des armes de vaisseau, valeurs craftées incluses
- Signalement des objets loués ou bricked (liste des objets, loadout réel)
- Section Débogage dans les paramètres : vider le cache, reconstruire la base

### Corrigé
- Les données conservées ne sont plus supprimées à chaque mise à jour de l'application
- Une reconstruction de la base interrompue est relancée au démarrage suivant
- Séparateur de milliers uniformisé

## [0.3.0]
Version SC : 4.10.3

### Ajouté
- Ajout d'une fiche loadout pour chaque vaisseau possédé, accessible depuis Mon hangar
- Confrontation des blueprints aux matériaux possédés, une fois les objets chargés : bilan du blueprint sélectionné
- Calcul des propriétés de l'objet fabriqué à la qualité choisie sur une piste de qualité, en additionnant les modificateurs des composants qui partagent une propriété
- Ajout d'un badge Prêt / Partiel dans la liste des blueprints et d'un filtre « Fabricables »
- Ajout d'un bouton « Charger mes objets » sur l'écran des blueprints, qui ouvre l'écran des objets et lance le chargement
- Ajout d'une colonne « Contenu » triable dans la liste des objets
- Signalement des objets craftés dans la liste des objets par une marque « Craft »
- Ajout d'une case « Masquer les objets « <= PLACEHOLDER => » » dans la liste des objets

### Corrigé
- Correction de l'affichage du nom personnalisé des vaisseaux
- Correction de l'affichage des petites quantités de ressource : 1 cSCU s'affichait 10000 µSCU
- Les puces de type de la liste des objets sans aucun objet après filtrage sont désormais masquées

### Modifié
- Migration de l'interface vers Avalonia 12
- Mise à jour des bibliothèques .NET (Entity Framework Core, Microsoft.Extensions) en 10.0.15 et de ClosedXML en 0.105.1

### Sécurité
- Correction de vulnérabilités dans des dépendances

## [0.2.9]
Version SC : 4.10.3

### Ajouté
- Ajout de l'option `--grpc-trace <dossier>` pour enregistrer les requêtes et réponses gRPC afin de les analyser

### Corrigé
- Correction de la récupération des objets sans propriétaire (ressources minées, objets récupérés) rangés dans un conteneur ou un inventaire du joueur

## [0.2.8]
Version SC : 4.10.3

### Modifié
- Refonte de l'interface graphique

## [0.2.7]
Version SC : 4.10.3

### Modifié
- Mise à jour de Starbreaker pour utiliser le contenu des datafiles de la 4.10.3

## [0.2.6]
Version SC : 4.10.2

### Modifié
- Mise à jour de Starbreaker pour utiliser le contenu des datafiles de la 4.10.2

## [0.2.5]
Version SC : 4.10.1

### Ajouté
- Ajout d'un écran pour voir les armes FPS
- Ajout des véhicules basés sur un acteur (ARGO ATLS et ses variants, PowerSuit) à la base locale des vaisseaux

### Corrigé
- Amélioration de la réactivité de l'écran des objets : le filtrage ne fige plus l'interface
- Ajout d'un indicateur de chargement et de filtrage sur l'écran des objets
- Correction de la récupération des objets lorsque plusieurs conteneurs sont interrogés, qui en omettait une partie
- Correction de l'affichage du nom du vaisseau pour l'écran des objets
- Correction de la résolution du contenant de l'objet (pour la liste d'objets et pour le hangar)
- Légère modification des recherches pour remonter mieux les objets


## [0.2.4]
Version SC : 4.10.1

### Ajouté
- Support de la version 4.10.1 de Star Citizen

### Corrigé
- Correction de la lecture de la quantité de ressource présent dans un cargo (int16 au lieu de int64)
- Correction de l'affichage de la conversion microSCU → SCU
- Correction de la récupération des Blueprint possédés qui ne conserve que la dernière page de données reçues de l'API
- Correction de l'affichage des lieux pour les vaisseaux stockés dans des hangars sur l'écran mon hangar


## [0.2.3]
Version SC : 4.10.0
### Ajouté
- Ajout de l'information de qualité pour les cargos
- Utilisation d'une base de données locale à la place du fichier P4K

### Corrigé
- Réduction de la quantité de RAM consommée lors du chargement des données du P4K

