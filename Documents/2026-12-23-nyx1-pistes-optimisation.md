# Carte de Nyx I : pistes d'optimisation (mémoire et temps)

Étude du 2026-12-23. **Les pistes 1 et 2 ont été codées le même jour**, au début de l'étape 8 ; les autres restent des idées, rien n'est décidé.

## Accélération du 2026-12-24

Après la revue de code de la PR 24, le placement des rochers a été revu, sans changer aucun résultat. Mesuré en Release avec le vrai service de calcul, une base temporaire et le même PC :

| | Avant | Après |
|---|---|---|
| Durée, 19 minerais | environ 4 min 50 | **56 s** |
| dont glacosite, feynmaline et dolivine | 170 s | 19 s |
| Mémoire au plus haut, signatures à lire | 3,3 Go | 3,5 Go |

- Le tirage qui supprime la plupart des points ne dépend pas du terrain : il est fait en premier, avant tout calcul d'altitude.
- Pour la confiance, chaque variante s'arrête au premier rocher trouvé dans la cellule.
- Les tuiles de la couche intermédiaire déjà lues sont gardées par chaque fil (`MediumTileCache`).

Les 1 616 867 amas, les 1 794 lieux et les 44 modèles sont identiques à ceux de l'ancien calcul, sur toutes les colonnes. Les durées annoncées à l'écran sont recalées sur ces mesures.

## Résultat des pistes 1 et 2

Mesuré en Release sur la planète entière, avec le vrai service de calcul et une base temporaire :

| | Avant | Après |
|---|---|---|
| Mémoire au plus haut pendant le calcul | 13,3 Go | **3,3 Go** la première fois, 2,95 Go si les signatures sont déjà connues |
| Mémoire quand la carte vient de s'ouvrir | 2,2 à 2,8 Go | 1,6 Go |
| Mémoire après le calcul | non mesurée | 1,6 Go (reprise de 3 minerais) |
| Durée, 19 minerais | environ 5 min (extrapolée) | **4 min 07** (mesurée, d'autres tâches tournaient en même temps) |

L'objectif de 3 Go est donc dépassé de 0,3 Go au premier calcul d'une version du jeu : c'est la lecture des signatures, inévitable cette fois-là.

Les 1 556 638 amas sont identiques à ceux de l'ancien calcul, sur toutes les colonnes.

Confirmé dans l'application le 2026-12-23 par l'utilisateur, après le hotfix 5.0.205.51942 (13486822) : mêmes amas que sur 5.0.205.33738, environ 4 min.

Ce qui a changé :

- signatures lues seulement si la version du jeu a changé ;
- candidates testées sur les six faces dès leur tirage, puis rangées sur 4 octets, dans 1 024 bandes triées une par une (`PlanetCellWinners`) ;
- cellules sans roche affleurante écartées avant d'être gardées (`PlanetRockPlacement.CellFilter`) ;
- rochers placés par paquets de cellules, avec des listes de travail réutilisées, et confiance calculée cellule par cellule ;
- mémoire rendue à Windows après la lecture de la carte, après les cellules et à la fin (`PlanetMemory`). Chaque nettoyage fige l'application environ 0,3 s.

La durée affichée à l'écran (« 21 min ») est maintenant estimée selon le nombre de fils du processeur. Elle n'a été vérifiée que sur 32 fils.

Le reste du document décrit l'état **avant** ces changements.

Mesures faites hors de l'application, avec les mêmes réglages de mémoire, sur un Ryzen 9 7950X (32 fils) et 64 Go. Les Go indiqués sont la mémoire réservée par le programme.

## Où part la mémoire

### Ouvrir la carte (de 2 à 4 Go environ)

| Étape | Gardé en mémoire | Remarque |
|---|---|---|
| Data.p4k et DataCore | 1 240 Mo | Déjà là avant la carte |
| Textures du terrain | 250 Mo | Utile seulement pour dessiner le relief et placer les rochers vus de près |
| Signatures des rochers | **730 Mo** | Charge toutes les entités du jeu, à chaque lancement où la carte est ouverte, alors que le résultat est déjà dans `planets.db` |
| Autres lectures | 25 Mo | |

S'y ajoutent plusieurs centaines de Mo de mémoire libérable mais pas encore rendue à Windows (2 240 Mo juste après la lecture des textures, 1 550 Mo après nettoyage). Non mesuré : les amas affichés et les tuiles du fond de carte.

### Calculer les positions (13 Go)

Tout le pic vient d'une seule étape de 16 s, les « cellules gagnantes » : 13,3 Go au plus haut, 21 Go alloués au total. Elle garde en même temps les 79 millions de cellules de la planète, sous plusieurs formes. Le reste du calcul ne dépasse pas 4,5 Go, dont 1,2 Go pour cette liste.

## Où part le temps

Les 22 minutes connues viennent de la version **Debug**. La version publiée est compilée en Release :

| Étape | Debug | Release |
|---|---|---|
| Cellules gagnantes | 47 s | 16 s |
| Savrilium | 10,7 s | 2,7 s |
| Cuivre (mesuré sur une partie, ramené au total) | 59 s | 14 s |
| Glacosite (mesurée sur 1/24, ramenée au total) | 372 s | 72 s |
| **Planète entière, extrapolée** | **22 min** | **environ 5 min** |

- L'extrapolation Debug retombe sur la durée réelle, ce qui rend celle de Release crédible. Le calcul complet en Release n'a pas été lancé.
- Sur un PC à 4 ou 6 cœurs, compter plutôt 20 à 40 min (estimation, non mesurée).
- Glacosite et feynmaline prennent à elles deux près de la moitié du temps, pour 0,8 % des cellules : leurs cristaux sont petits, il y a beaucoup de points à essayer par cellule. 80 % de leur temps sert à l'indice de confiance (9 calculs de plus).

## Contrainte

Tout se calcule sur le PC de l'utilisateur, à partir de son propre `Data.p4k`. Distribuer des positions déjà calculées (téléchargement ou fichier joint à l'installeur) est **écarté** par l'utilisateur le 2026-12-23 : la source de ces calculs appartient à CIG, et StarXelem s'appuie le moins possible sur des données externes (droit, et point d'entrée de plus pour une vulnérabilité).

Le calcul local doit donc passer sur un PC ordinaire, avec 16 Go de mémoire et quelques cœurs, une fois par version du jeu.

## Pistes, dans l'ordre proposé

### 1. Alléger l'ouverture de la carte

- Ne lire les signatures que si la version du jeu a changé : **−730 Mo**, modification très courte, sans lien avec la justesse des positions.
- Ne charger le terrain que pour dessiner une tuile absente du cache ou des rochers vus de près, et le libérer ensuite : −250 Mo.
- Demander un nettoyage de la mémoire après le chargement.

### 2. Faire tenir le calcul dans moins de mémoire

Indispensable avant de livrer l'écran : à 13 Go, le calcul échoue ou bloque un PC de 16 Go.

- Traiter une face du cube à la fois : le tirage est le même pour les six, seul le tri par zone change. La liste est divisée par six.
- Ranger une cellule dans 8 octets au lieu de 12 ou 16, et écarter tout de suite les cellules sans roche affleurante : le placement en élimine déjà la plupart.
- Objectif raisonnable : moins de 3 Go en tout, à mesurer.

### 3. Mode « en jeu »

L'overlay et la lecture de la position n'ont besoin que de la cible et de la position du joueur. Quand StarXelem est réduit ou que la carte est cachée, libérer le terrain, les tuiles, les amas, et si possible les 1,2 Go du DataCore (relus en 5 s au retour). C'est la piste qui compte le plus pour laisser tourner StarXelem pendant une partie. À étudier : ce que les autres écrans gardent du DataCore.

### 4. Calculer moins

- Ne calculer que les minerais choisis par l'utilisateur, au lieu des 19 à la suite. Pour le savrilium seul : environ 20 s en Release sur le 7950X (16 s de préparation commune, puis 3 s).
- Calculer l'indice de confiance à part, plus tard ou seulement pour les amas regardés : il prend 80 % du temps de la glacosite et de la feynmaline, et environ un tiers de celui des autres.
- Laisser quelques cœurs libres et baisser la priorité du calcul quand le jeu tourne.

### 5. Accélérer le calcul sur le processeur

- Indice de confiance : les variantes ne changent souvent qu'un seul terme (affleurement ou sol). Calculer le terrain une fois et le réutiliser.
- Supprimer les petites allocations par cellule (6 Go pour le savrilium seul).
- Regrouper les points pour les instructions vectorielles (AVX2).

### 6. Calcul sur la carte graphique

Faisable en principe : chaque cellule est indépendante, et ce sont surtout des lectures de textures et des hachages. Tous les utilisateurs en profiteraient, puisque chacun calcule chez lui. Elle reste pourtant la plus lourde, donc à garder pour le cas où les pistes 4 et 5 ne suffisent pas :

- elle ne règle pas la mémoire, qui vient de la liste des cellules et non du calcul ;
- la simple précision ne donne que 6 cm au bord de la planète, et la double est très lente ou absente sur beaucoup de cartes : il faudrait réécrire les coordonnées par rapport à la cellule ;
- il faut garder la version processeur pour les PC sans carte adaptée, donc valider deux calculs au rocher près ;
- la carte graphique est occupée quand le jeu tourne.

Bibliothèque à examiner : ComputeSharp (C# vers DirectX 12). Gain de vitesse non mesuré.
