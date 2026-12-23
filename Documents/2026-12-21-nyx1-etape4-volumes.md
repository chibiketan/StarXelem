# Nyx I, étape 4 : toutes les ressources, durée et volume (2026-12-21)

**Mesure.** Sonde `--probe-nyx1 --all-rocks [--conf]`, LIVE 5.0.205.33738, sur la machine de développement.

**Paramètres du calcul.**
- Règle A pour Loose Rock.
- Eau stagnante branchée.
- Départage comme le jeu.

**Seuls les amas avec la règle de la roche nue sont affichés.**

## Résultats par ressource

| n° | Ressource | Condition | Amas attendus (rapport § 4) | Amas sans la règle | Rochers sans la règle | Amas avec | Forte / moyenne / faible (avec) | Placement | Confiance |
|---|---|---|---|---|---|---|---|---|---|
| 0, 1 | Or | granite_01, 02 | 99 000 | 112 031 | 174 795 | 55 539 | 27 066 / 25 014 / 3 459 | 31 s | 16 s |
| 2, 3 | Bexalite | granite_01, 02 | 99 000 | 109 529 | 171 016 | 55 084 | 26 599 / 24 998 / 3 487 | 31 s | 16 s |
| 4 | Titane | semi_arid_01 | 66 000 | 77 061 | 122 470 | 37 915 | 19 143 / 16 354 / 2 418 | 20 s | 11 s |
| 5 | Torite | granite_01 | 64 000 | 64 143 | 101 949 | 33 939 | 16 960 / 14 936 / 2 043 | 18 s | 9 s |
| 6 | Aslarite | limestone_02 | 61 000 | 55 849 | 87 831 | 29 042 | 13 927 / 13 232 / 1 883 | 17 s | 8 s |
| 7 | Agricium | semi_arid_01 | 66 000 | 77 951 | 123 483 | 38 002 | 19 130 / 16 443 / 2 429 | 21 s | 11 s |
| 8 | Laranite | semi_arid_01 | 66 000 | 78 298 | 124 437 | 38 481 | 19 502 / 16 499 / 2 480 | 21 s | 11 s |
| 9 | Héphaestanite | granite_01 | 114 000 | 116 227 | 184 350 | 60 744 | 30 054 / 26 879 / 3 811 | 33 s | 16 s |
| 10 | Étain | balanced_01 | 110 000 | 128 595 | 203 914 | 62 239 | 31 159 / 27 112 / 3 968 | 36 s | 18 s |
| 11 | Cuivre | arid_01 | 120 000 | 143 505 | 227 905 | 78 240 | 40 338 / 32 488 / 5 414 | 38 s | 20 s |
| 12 | Aluminium | arid_01 | 120 000 | 144 373 | 230 557 | 78 957 | 40 882 / 32 641 / 5 434 | 38 s | 20 s |
| 13 | Quartz | granite_02 | 112 000 | 133 999 | 206 831 | 65 006 | 31 248 / 29 500 / 4 258 | 40 s | 19 s |
| 14 | Savrilium | balanced_01 | 22 000 | 25 372 | 40 011 | 12 334 | 6 127 / 5 389 / 818 | 7 s | 4 s |
| 21 | Béryl (vaisseau) | Loose Rock | — | 16 008 | 27 340 | 6 194 | 3 765 / 2 229 / 200 | 1 s | 3 s |
| 15 | Glacosite (véhicule) | Loose Rock | — | 130 519 | 2 598 066 | 67 488 | 45 451 / 20 320 / 1 717 | 69 s | 271 s |
| 16 | Feynmaline (véhicule) | Loose Rock | — | 130 595 | 2 596 043 | 67 407 | 45 329 / 20 264 / 1 814 | 69 s | 273 s |
| 17 | Aphorite (à pied) | Loose Rock | — | 2 691 | 64 236 | 1 220 | 660 / 457 / 103 | 2 s | 6 s |
| 20 | Sadaryx (à pied) | Eau stagnante | — | 4 | 61 | 4 | 1 / 2 / 1 | 1 s | 0 s |
| 18, 19 | Dolivine (à pied) | Herbes | — | 0 | 0 | 0 | — | — | — |
| 22 à 25 | Plantes | Végétation | — | 0 | 0 | 0 | — | — | — |

- **Comparaison au rapport.** Les minerais de vaisseau restent entre −8 % (aslarite) et +20 % (cuivre, quartz) des nombres théoriques du § 4. Pour le savrilium, l'écart était déjà de +15 %. Au total, les minerais de vaisseau font 1,27 million d'amas sans la règle (« environ 1,1 million » dans la note) et 0,65 million avec (« environ 0,6 million »).
- **Dolivine et plantes.** Elles restent à 0, car la végétation n'est pas simulée : c'est la décision de la reporter après la PR.
- **Sadaryx.** On retrouve les 4 amas de `sadaryx.py`, que le jeu ne montre pas (STARC-227257).
- **Véhicule et à pied.** Les rochers sont petits (niveaux 5 à 8) : environ 20 rochers par amas pour la glacosite, 24 pour l'aphorite.

## Totaux

| | Sans la règle | Avec la règle |
|---|---|---|
| Amas | 1 546 750 | 787 835 |
| Rochers | 7 285 295 | 3 253 626 |
| dont glacosite et feynmaline | 5 194 109 rochers (71 %) | 2 266 492 rochers (70 %) |

**Durée totale :** 1 278 s, soit 21 min. Elle se décompose ainsi :
- cellules gagnantes, étiquettes comprises : 40 s ;
- placement : 494 s, dont 138 s pour les véhicules ;
- confiance : 731 s, dont 544 s pour les véhicules.

**Accélération de la confiance.** Les variantes ne parcourent plus que les cellules qui portent un rocher dans le calcul de référence. Le résultat est identique : le test du savrilium passe toujours.

## Décisions de l'utilisateur (2026-12-21)

Elles remplacent les § 5.3 et 5.4 de la note d'implémentation :

1. **Véhicules (glacosite, feynmaline).** Calcul complet, confiance comprise, comme les autres ressources.
2. **Durée.** Le calcul de Nyx I (21 min) ne fait **pas** partie de la reconstruction de la base. On le lance à part, par un bouton « Calculer les rochers de Nyx I » dans l'écran carte, avec une barre de progression.
   - Le bouton est proposé quand la carte est vide, ou quand la version du jeu a changé.
   - Le CLI garde une commande pour les essais.
3. **Stockage.** On ne stocke **que les amas**, dans une base SQLite à part, comme `cache.db`, que la reconstruction ne touche pas.
   - La base note la version du jeu qui l'a produite.
4. **Rochers détaillés.** Au zoom fort, l'application recalcule à la demande les rochers d'un amas.
   - Le terrain de Nyx I est lu dans le p4k au premier zoom fort.
   - Le recalcul refait `PlaceCell` pour la seule cellule de l'amas, ce qui est quasi instantané.
