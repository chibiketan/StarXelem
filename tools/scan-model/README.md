# tools/scan-model — lecteur du badge de signature radar

Entraîne le petit réseau qui lit la valeur des badges de signature du HUD (« 16,960 ») et l'exporte en ONNX pour
StarXelem (`src/StarXelem/Resources/badge-reader.onnx` et `badge-reader.json`, embarqués dans l'application et
versionnés dans git). Plan et résultats : `Documents/Plans/2026-12-04-scan-lecteur-police-jeu.md`.

Le modèle n'apprend **que sur des badges synthétiques**, dessinés avec les polices du jeu
(`Data\UI\fonts\Shared\fonts_en.swf`) et l'icône de l'épingle du HUD, toutes deux extraites du `Data.p4k`. Les vraies
captures ne servent qu'à évaluer.

La police du badge **dépend du constructeur du vaisseau** : le texte est un champ Heading1 dont la police est choisie
par marque dans le canevas `TextFieldWidgetStandard` (Barlow Condensed SemiBold pour MISC, Regular pour ARGO et
Crusader, Aldrich pour Anvil, Audimat Mono pour Drake, Orbitron pour Greycat…). `scan-assets` lit cette liste dans le
DataCore (constructeurs cités par un vaisseau ou un véhicule) et l'écrit dans `scan-assets.json` (`badgeFonts`) ; le
modèle apprend toutes ces polices à parts égales. Preuves : `Documents/2026-12-04-police-badge-scan-preuves.md`.

## Quand relancer l'entraînement

Après une mise à jour du jeu, extraire de nouveau les fichiers du jeu (étape 1 ci-dessous) et comparer
`private/scan-assets/scan-assets.json` à `gameAssets` dans `src/StarXelem/Resources/badge-reader.json` :

- empreintes SHA-256 et polices des constructeurs (`badgeFonts` : nom d'export, échelle, constructeurs)
  **inchangées** : rien à faire ;
- fichier de polices, icône ou police d'un constructeur **changés** : relancer toute la procédure, vérifier le banc,
  puis commiter le nouveau modèle.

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
# 1. Polices, icône (avec leurs SHA-256) et police du badge par constructeur ; --p4k si le jeu n'est pas trouvé
#    dans le registre.
cli scan-assets private\scan-assets --channel LIVE

# 2. Morceaux de fond tirés des captures, loin des badges (data/backgrounds.npy).
uv run --project tools\scan-model tools\scan-model\prepare_backgrounds.py

# 3. Candidats du détecteur sur les vraies captures, pour l'évaluation (data/real-candidates.csv).
cli scan-detect private\debug --height 2160,1440,1080 --export tools\scan-model\data\real-candidates.csv

# 4. (facultatif) Planche de contrôle : vrais recadrages en haut, synthétiques en dessous, une colonne par police
#    (data/preview.png).
uv run --project tools\scan-model tools\scan-model\preview.py

# 5. Entraînement (5000 pas par défaut) et export vers src\StarXelem\Resources : ≈ 7 min sur une RTX 3090 avec 20
#    processus de génération ; c'est la génération des badges, sur le processeur, qui limite.
uv run --project tools\scan-model tools\scan-model\train.py

# 6. Banc de lecture en C# : même résultat attendu que l'évaluation finale de train.py.
cli scan-read private\debug --height 2160,1440,1080
```

`train.py` affiche la précision sur 300 badges synthétiques par police (globale, et police la plus faible) et, par
résolution, sur les vraies captures (lecture retenue juste, et lecture du vrai candidat juste) ; le détail par police
est affiché à la fin et écrit dans `badge-reader.json`. Ces mesures portent sur la moyenne glissante des poids (`--ema`),
qui est aussi ce qui est exporté. Il garde les poids dans `runs/<date>/model.pt` et écrit dans
`badge-reader.json` les empreintes des fichiers du jeu et les résultats de l'évaluation. Options utiles :
`--steps`, `--workers` (processus de génération), `--seed`, `--no-export` (essai sans toucher aux ressources de
l'application), `--negatives` (part des exemples sans badge, 0,2), `--measured-weight` (poids des deux Barlow
Condensed, mesurées sur de vraies captures ; 1 = parts égales, 3 n'apportait rien de net).

**Exemples sans badge.** Les faux candidats du détecteur tombent surtout sur des textes du HUD du vaisseau
(« COOL », « SCANNING », « 9km », « 6.84 », « 31: CRUSADER »). Un lecteur qui connaît les chiffres de toutes les polices
du HUD les lisait avec assurance (« 9 » à 0,99) et la meilleure lecture n'était plus celle du badge. Les exemples sans
badge contiennent donc souvent de tels textes (mots, nombres avec unité, décimales à point, deux-points), dessinés dans
les polices des constructeurs ; un texte avec des chiffres reste entier dans la zone lue, pour ne jamais apprendre
qu'un nombre seul n'est pas une valeur. `train.py` mesure la part de ces exemples lus comme une valeur sûre.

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
  le bord, puis redimensionnement bilinéaire à la manière de Pillow (`ScanPlane.Resize`) vers 128 × 32. La zone
  (5,6 × 1,4 P) couvre « 888,888 » dans la police la plus large (Orbitron).
- **Entrée** `image` : (N, 1, 32, 128), luminance (R + G + B) / 3 divisée par 255.
- **Sortie** `log_probs` : (N, 32, 12), log-probabilités ; classe 0 = blanc CTC, puis l'alphabet `0123456789,`.
- **Décodage** glouton (classe la plus probable à chaque pas, répétitions fusionnées, blancs retirés) ; confiance =
  probabilité minimale des caractères émis. La valeur retenue est la lecture bien formée (`^[1-9]\d{0,2}(,\d{3})*$`)
  de plus forte confiance parmi les candidats du détecteur.

Toute modification de ces règles doit être faite des deux côtés (`scanmodel/geometry.py`, `scanmodel/model.py` et
`BadgeReader.cs`).

## Contenu

| Fichier | Rôle |
|---|---|
| `scanmodel/swf.py` | Lecture des polices `DefineFont3` d'un SWF (par nom d'export, balise `ExportAssets`) et rendu des glyphes (pair-impair, sur-échantillonné) |
| `scanmodel/svgpin.py` | Rendu de l'icône SVG de l'épingle |
| `scanmodel/synth.py` | Générateur de badges synthétiques (police du constructeur, pastille, couleurs du HUD, ombre, lueur, aberration chromatique, flou, bruit, JPEG, erreurs du détecteur, exemples sans badge avec textes du HUD) |
| `scanmodel/geometry.py` | Recadrage et taille d'entrée, partagés par la synthèse et l'évaluation |
| `scanmodel/real.py` | Recadrages des vraies captures à partir de `real-candidates.csv` |
| `scanmodel/model.py` | Réseau (CRNN + CTC, ≈ 690 000 paramètres), encodage et décodage |
| `prepare_backgrounds.py`, `preview.py`, `train.py` | Étapes 2, 4 et 5 de la procédure |

`data/` et `runs/` sont reproductibles et ignorés par git.

## Limites connues

- Les morceaux de fond viennent des mêmes captures que l'évaluation (loin des badges), et ces captures ont guidé la
  synthèse et le nombre de pas : le score réel est optimiste. À revalider sur de nouvelles captures.
- Les vraies captures ne couvrent que deux polices (MISC et ARGO). Pour les autres, la taille vient de la fiche de
  police (même taille de police, facteur `scaleModifier`) et la position a des marges élargies faute de mesure ; les
  scores par police sont synthétiques.
- Confusion 6/8 en 4K quand l'ouverture du 6 est fermée par la graisse, l'ombre et l'aberration chromatique.
- Les variantes 1440p et 1080p sont des réductions des captures 4K, pas de vraies captures dans ces résolutions.
