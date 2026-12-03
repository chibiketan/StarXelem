## [0.3.1]
Version SC : 4.10.3

### Ajouté
- Un clic sur le logo affiche ou masque le nom des écrans dans le menu latéral ; ce choix est conservé au redémarrage
- Les données chargées depuis le jeu sont conservées d'un lancement à l'autre et réaffichées au démarrage, même jeu fermé : objets, vaisseaux de Mon hangar et leur loadout sauvegardé, blueprints obtenus et réputations
- Chaque écran concerné indique la date de ses données : « À jour » après un chargement, ou date du dernier chargement conservé
- Les blueprints obtenus et les réputations sont relus du dernier chargement conservé, sans interroger le jeu ; le bouton de chargement de l'écran les actualise
- Les données conservées qui ne sont plus lisibles (nouvelle version des échanges avec le jeu, fichier endommagé) sont supprimées automatiquement et rechargées depuis le jeu, sans intervention
- Affichage de la catégorie, de la taille et du grade des équipements de vaisseau dans le détail d'un objet
- Affichage de la peinture dans la fiche loadout des vaisseaux
- Affichage des dégâts par type, de la cadence et du DPS des armes de vaisseau (détail d'un objet et fiche loadout), avec les valeurs améliorées des armes craftées
- Signalement des objets loués ou bricked dans la liste des objets et dans le loadout réel des vaisseaux
- Ajout d'une section Débogage dans les paramètres pour vider le cache des données du jeu et reconstruire la base de données

### Corrigé
- Les données conservées ne sont plus supprimées à chaque nouvelle version de l'application
- Une reconstruction de la base de données interrompue est relancée au démarrage suivant, au lieu de laisser des écrans vides
- Uniformisation du séparateur de milliers dans les valeurs numériques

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

