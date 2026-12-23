# Nyx I, étape 3 : points, choix du modèle, roche nue, amas (2026-12-21)

## Ce qui est codé

**`Services/Planet/PlanetRockPlacement.cs`**, portage générique de `savrilium.py` et `roche.py`, conforme à la relecture de l'exe (`FUN_142b11ce0`, `FUN_1429b1c20`, voir la note des étiquettes de biome) :

- **Modèles.** Ils sont lus dans les `.geology` et `.geoasset` du p4k.
  - Chaque géologie de Nyx I a 15 modèles, dans l'ordre du fichier. Le numéro global vaut 15 × géologie + rang, comme dans le Python.
  - Un modèle porte une distribution s'il est minable (`eMineable`) et si sa taille est dans `assetSizeRange`.
- **Niveaux des points.** Ils se déduisent des tailles : le point fait entre S/2 et 2S. On obtient les niveaux 3 à 6 pour le savrilium, 7 et 8 pour le sadaryx.
- **Choix du modèle.** C'est celui du Python : poids, demi-précision, hachages, puis tirage de conservation. Les modèles ordinaires de 1 m ou plus sont écartés.
  - Les modèles ordinaires de moins de 1 m ne sont pas gérés, faute d'en connaître la probabilité. Aucun n'existe sur Nyx I. Ils sont comptés dans `UnsupportedModels`.
- **Règle de la roche nue.** Elle s'applique avant la chaîne. Chaque rocher porte deux indicateurs : `WithoutRule` et `WithRule`.
- **Amas.** Ce sont les rochers d'une même cellule.
  - Position : moyenne des directions × (rayon + altitude moyenne).
  - On garde aussi le plus gros modèle, la pente la plus forte, le tirage/seuil et le poids minimal.
- **Préfiltres.** Ceux du script sont gardés pour retrouver la même liste : affleurement minimal − 0,34 au centre de la cellule, − 0,252 au point.

**Durée.** 7 s pour le savrilium (1,5 million de cellules gagnantes, en parallèle), plus 25 s pour les cellules gagnantes de toute la planète.

## Résultats

| Contrôle | Python | C# |
|---|---|---|
| Rochers sans la règle | 40 018 | 40 011, tous identiques (même modèle, écarts ≤ 5·10⁻⁷ m) |
| Rochers avec la règle | 18 286 | 18 284, tous identiques |
| Amas avec la règle (liste du 2026-12-21) | 12 336 | 12 334, tous retrouvés à 0,1 m près (rochers, taille, altitude, pente, rochers sans la règle) |

- **Seul écart.** 7 rochers (2 amas avec la règle) sont dans des cellules que le C# attribue à un autre minerai au départage. Le jeu départage, alors que `savrilium.py` ne le faisait pas : le C# est donc plus fidèle sur ce point.
- **Outils.**
  - Sonde : `--probe-nyx1 --rocks --rocksref=<dossier>`. Elle compare chaque rocher à `savr_roche_0.csv` et `savr_roche_6.csv`, extraits des `.npz` du Python.
  - Tests : `Nyx1RockTests`. Ils vérifient les niveaux des points et la liste du savrilium.

## Confiance : les 9 variantes (décision de l'utilisateur, 2026-12-21)

Une marge locale ne retrouvait que 75 % du classement du Python. Deux des variantes, « tuile 32 m » et « sans couche », déplacent la couche intermédiaire partout, ce qu'une marge ne peut pas anticiper. **L'utilisateur a choisi de calculer les 9 variantes.**

- **`PlanetRockVariant`.** Les 9 variantes de `sensib.py`, dans son ordre : affleurement ±0,04 et ±0,08, sol ±0,2 m, pente sur 4 m, tuile de 32 m, sans couche.
  - `Place(draw, cells, variant, bareRock: false)` refait le calcul sans la règle de la roche nue, comme `sensib.py`.
  - La taille de tuile de la couche intermédiaire est devenue un paramètre de `PlanetTerrain.MediumLayer` et de `Tile`.
- **`Confidence(draw, cells, rocks)`.** La règle est celle de `zonesav.py` :
  - **forte** : la cellule est présente dans les 9 variantes, et tirage/seuil < 0,983 ;
  - **moyenne** : présente dans au moins 5 des 7 premières variantes ;
  - **faible** : les autres cas.
- **Résultat.** La confiance est **identique au Python pour les 25 372 cellules** : 13 740 fortes, 10 542 moyennes, 1 090 faibles. C'est aussi vrai pour les 12 334 amas avec la règle : 6 127 fortes, 5 391 moyennes et 818 faibles dans la liste.
- **Durée.** 68 s pour le savrilium, en plus des 7 s du calcul de référence.
- **Contrôle.** Le test `Liste_du_savrilium_reproduite_confiance_comprise` vérifie la confiance de chaque amas. La sonde `--rocks` compare cellule par cellule à `savr_robust.csv`.
