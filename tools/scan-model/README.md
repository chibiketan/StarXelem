# tools/scan-model — lecteur du badge de signature radar

Entraîne le petit réseau qui lit la valeur des badges de signature du HUD (« 16,960 ») et l'exporte en ONNX pour
StarXelem (`src/StarXelem/Resources/badge-reader.onnx` et `badge-reader.json`, embarqués dans l'application et
versionnés dans git). Plan et résultats : `Documents/Plans/2026-12-04-scan-lecteur-police-jeu.md`.

Le modèle n'apprend **que sur des badges synthétiques**, dessinés avec la police du jeu (Barlow Condensed SemiBold de
`Data\UI\fonts\Shared\fonts_en.swf`) et l'icône de l'épingle du HUD, toutes deux extraites du `Data.p4k`. Les vraies
captures ne servent qu'à évaluer.

## Quand relancer l'entraînement

Après une mise à jour du jeu, extraire de nouveau les fichiers du jeu (étape 1 ci-dessous) et comparer les empreintes
SHA-256 de `private/scan-assets/scan-assets.json` à celles de `gameAssets` dans
`src/StarXelem/Resources/badge-reader.json` :

- empreinte de la police **inchangée** : rien à faire ;
- police ou icône **changée** : relancer toute la procédure, vérifier le banc, puis commiter le nouveau modèle.

## Prérequis

- [uv](https://docs.astral.sh/uv/) ; `uv sync` dans ce dossier installe Python 3.13 et les dépendances (PyTorch avec
  CUDA sous Windows et Linux, il fonctionne aussi sans carte NVIDIA, en beaucoup plus lent).
- Le CLI de test compilé en Release :
  `dotnet build src\StarXelem.cli.testdb\StarXelem.cli.testdb.csproj -c Release --no-incremental`
  (exécutable `src\StarXelem.cli.testdb\bin\Release\net10.0-windows10.0.19041.0\StarXelem.cli.testdb.exe`, noté
  `cli` ci-dessous ; à lancer depuis la racine du dépôt).
- Des captures 4K avec leur vérité terrain dans `private/debug` : `expected.txt` (valeurs, dans l'ordre des noms de
  fichier) et `badges.txt` (boîte du texte de chaque badge).

## Procédure

Depuis la racine du dépôt :

```powershell
# 1. Police et icône du jeu (avec leurs SHA-256) ; --p4k si le jeu n'est pas trouvé dans le registre.
cli scan-assets private\scan-assets --channel LIVE

# 2. Morceaux de fond tirés des captures, loin des badges (data/backgrounds.npy).
uv run --project tools\scan-model tools\scan-model\prepare_backgrounds.py

# 3. Candidats du détecteur sur les vraies captures, pour l'évaluation (data/real-candidates.csv).
cli scan-detect private\debug --height 2160,1440,1080 --export tools\scan-model\data\real-candidates.csv

# 4. (facultatif) Planche de contrôle : vrais recadrages en haut, synthétiques en dessous (data/preview.png).
uv run --project tools\scan-model tools\scan-model\preview.py

# 5. Entraînement (4000 pas par défaut) et export vers src\StarXelem\Resources : ≈ 5 min sur une RTX 3090 avec 20
#    processus de génération ; c'est la génération des badges, sur le processeur, qui limite.
uv run --project tools\scan-model tools\scan-model\train.py

# 6. Banc de lecture en C# : même résultat attendu que l'évaluation finale de train.py.
cli scan-read private\debug --height 2160,1440,1080
```

`train.py` affiche la précision sur 2000 badges synthétiques et, par résolution, sur les vraies captures (lecture
retenue juste, et lecture du vrai candidat juste) ; ces mesures portent sur la moyenne glissante des poids (`--ema`),
qui est aussi ce qui est exporté. Il garde les poids dans `runs/<date>/model.pt` et écrit dans
`badge-reader.json` les empreintes des fichiers du jeu et les résultats de l'évaluation. Options utiles :
`--steps`, `--workers` (processus de génération), `--seed`, `--no-export` (essai sans toucher aux ressources de
l'application).

Entraîner plus longtemps n'aide pas : la précision sur les badges synthétiques monte encore un peu, mais la lecture
des vraies captures se dégrade (le modèle se spécialise sur ce que la synthèse a d'artificiel). Après une
modification de la synthèse, relancer avec `--steps 8000 --no-export` et regarder à quel pas la lecture réelle
plafonne.

`scan-read --dump <dossier>` écrit les recadrages envoyés au modèle par le C# : ils doivent être identiques (à un
niveau de gris près) à ceux de `scanmodel/real.py`.

## Contrat entre l'entraînement et l'application

Décrit dans `badge-reader.json` et lu par `Services/Scan/BadgeReader.cs` :

- **Recadrage** autour du centre de l'épingle trouvé par le détecteur, en hauteurs d'épingle P : x de `crop.left` à
  `crop.right`, y de `crop.top` à `crop.bottom`. Bords arrondis par floor(v + 0,5), pixels hors image répétés depuis
  le bord, puis redimensionnement bilinéaire à la manière de Pillow (`ScanPlane.Resize`) vers 96 × 32.
- **Entrée** `image` : (N, 1, 32, 96), luminance (R + G + B) / 3 divisée par 255.
- **Sortie** `log_probs` : (N, 24, 12), log-probabilités ; classe 0 = blanc CTC, puis l'alphabet `0123456789,`.
- **Décodage** glouton (classe la plus probable à chaque pas, répétitions fusionnées, blancs retirés) ; confiance =
  probabilité minimale des caractères émis. La valeur retenue est la lecture bien formée (`^[1-9]\d{0,2}(,\d{3})*$`)
  de plus forte confiance parmi les candidats du détecteur.

Toute modification de ces règles doit être faite des deux côtés (`scanmodel/geometry.py`, `scanmodel/model.py` et
`BadgeReader.cs`).

## Contenu

| Fichier | Rôle |
|---|---|
| `scanmodel/swf.py` | Lecture des polices `DefineFont3` d'un SWF et rendu des glyphes (pair-impair, sur-échantillonné) |
| `scanmodel/svgpin.py` | Rendu de l'icône SVG de l'épingle |
| `scanmodel/synth.py` | Générateur de badges synthétiques (pastille, couleurs du HUD, lueur, aberration chromatique, flou, bruit, JPEG, erreurs du détecteur, exemples sans badge) |
| `scanmodel/geometry.py` | Recadrage et taille d'entrée, partagés par la synthèse et l'évaluation |
| `scanmodel/real.py` | Recadrages des vraies captures à partir de `real-candidates.csv` |
| `scanmodel/model.py` | Réseau (CRNN + CTC, ≈ 690 000 paramètres), encodage et décodage |
| `prepare_backgrounds.py`, `preview.py`, `train.py` | Étapes 2, 4 et 5 de la procédure |

`data/` et `runs/` sont reproductibles et ignorés par git.

## Limites connues

- Les morceaux de fond viennent des mêmes captures que l'évaluation (loin des badges), et ces captures ont guidé la
  synthèse et le nombre de pas : le score réel est optimiste. À revalider sur de nouvelles captures.
- Confusion 6/8 en 4K quand l'ouverture du 6 est fermée par la graisse, l'ombre et l'aberration chromatique.
- Les variantes 1440p et 1080p sont des réductions des captures 4K, pas de vraies captures dans ces résolutions.
