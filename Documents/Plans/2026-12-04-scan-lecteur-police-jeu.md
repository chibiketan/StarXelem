# Plan : détecteur de badge + lecteur entraîné sur la police du jeu

Suite de `2026-09-14-scan-ocr-fiabilisation.md`. Objectif : remplacer à terme l'OCR Windows
(`Windows.Media.Ocr`) par une chaîne dédiée au badge de signature radar, plus fiable, plus rapide, et
indépendante de la résolution.

## Point de départ (2026-12-04, après rebase sur master)

Banc `scan-image` : **16/18 au sol, 4/4 dans l'espace**, 0,4 à 3,5 s par capture (toutes en 4K). Deux échecs de
nature différente :

| Capture | Attendu | Problème |
|---|---|---|
| `13-54-11-546` | 64,000 | **Localisation** : le badge n'est trouvé par l'OCR Windows à aucun étage (ciel clair). |
| `13-53-22-556` | 16,960 | **Lecture** : lu `18,960` à 12 votes sur 12 (confusion 6/8 de la police du HUD). |

Le temps vient surtout de l'escalade des zones de localisation et des 24 passes de vote.

## Décisions (validées par l'utilisateur le 2026-12-04)

- **Toutes résolutions** : rien ne doit dépendre d'une taille d'écran fixe (4K, 1440p, 1080p…).
- **Pas de zone de scan choisie par l'utilisateur** : le badge est ancré dans la scène 3D, il se déplace à l'écran
  quand le joueur tourne la tête.
- **Police fournie par le jeu** autant que possible (extraite du `Data.p4k`), pas de police téléchargée.
- **Chaîne d'entraînement Python hors compilation**, gérée avec **uv**, dans `tools/scan-model/`. Elle produit un
  modèle `.onnx` versionné dans git et embarqué dans l'application ; `dotnet build` n'appelle jamais Python.
- **OCR Windows retiré à terme** si la nouvelle chaîne fait mieux et de façon plus robuste sur le banc.
- **Latence** : moins d'1 s entre le déclencheur et l'overlay.
- **Pas de modification des options du joueur imposée.** L'aberration chromatique (slider 0–100, à 100 chez
  l'utilisateur) sera simulée à l'entraînement ; un conseil dans les Paramètres n'est envisagé que si un gain est
  mesuré.
- **Exclu** : modifier les fichiers du jeu (intégrité du `Data.p4k`, Easy Anti-Cheat, CGU).
- **Reporté** : compléter la table des signatures (beaucoup de valeurs réelles hors « N × base ») et le décodage
  contraint par les valeurs possibles qui en dépend.

Décisions prises après l'étape 1 (2026-12-04) :

- **Meilleure lecture** : le lecteur lit tous les candidats renvoyés par le détecteur (5 au plus) et garde la lecture la
  plus sûre, au lieu de se fier au seul premier candidat.
- **Taille du HUD** (plage d'échelles 0,75–1,4 % de la hauteur d'écran) : à revoir avec les vraies captures 1080p et
  1440p.
- **Icône de l'épingle lue dans le `Data.p4k` à l'ouverture de l'application** (pas de copie embarquée) : elle suit
  automatiquement les mises à jour du jeu.

## Architecture visée

```
capture GDI ──► détecteur d'épingle (multi-échelle) ──► recadrage normalisé ──► lecteur ONNX (CRNN + CTC) ──► valeur
```

1. **Détecteur** : recherche de l'icône d'épingle (et/ou de la pastille olive) par corrélation, à plusieurs
   échelles, du centre vers les bords. Donne la position et l'échelle du badge. L'échelle du dernier badge trouvé
   peut être mémorisée pour accélérer le scan suivant.
2. **Lecteur** : petit réseau de reconnaissance de séquence (CRNN + CTC, pas de découpage en caractères),
   entrée à hauteur fixe, alphabet `0-9` et `,`. Inférence via `Microsoft.ML.OnnxRuntime`.
3. **Option** : rafale de 3 captures sur ~200 ms et vote, si le fond gêne encore (ciel clair).

Budget visé : capture 30–60 ms, détection 30–50 ms, lecture 5–10 ms par variante → bien sous 1 s même en rafale.

## Chaîne d'entraînement (`tools/scan-model/`)

1. Le **CLI C#** extrait du `Data.p4k` ce dont l'entraînement a besoin (Python ne lit pas le format p4k) et note
   l'empreinte (hash) des fichiers de police utilisés.
2. Le **script Python (uv)** lit la police, génère des badges synthétiques et entraîne le modèle. Variations :
   hauteur du texte de 6 à 20 px environ, aberration chromatique 0–100 %, flou, compression JPEG, fonds tirés
   des captures réelles, pastille semi-transparente.
3. Export `.onnx` + fichier d'empreinte, ajoutés à git.
4. Après une mise à jour du jeu, le CLI compare l'empreinte de la police à celle du modèle : ré-entraîner
   **seulement si la police a changé**.

## Validation

- Banc `scan-image` existant (vérité terrain `expected.txt`), même verdict par capture qu'aujourd'hui.
- Variantes réduites des captures 4K (1440p, 1080p) en attendant de vraies captures : **approximation**, le jeu
  dessine probablement le texte autrement quand il tourne réellement dans ces résolutions.
- Captures demandées à l'utilisateur (semaine du 2026-12-07) : 1080p et 1440p réels, aberration chromatique à 0,
  fonds variés (espace, sol clair, sol sombre), avec `expected.txt`.

## Étapes

| # | Étape | Sortie attendue | État |
|---|---|---|---|
| 0 | Identifier la police du badge parmi celles du jeu | police exacte, ou constat d'échec → rediscussion | **fait** : Barlow Condensed SemiBold pour MISC ; en fait une police par constructeur (voir 2 bis) |
| 1 | Détecteur d'épingle en C# | localisation sur 22/22 captures (et variantes réduites), temps mesuré | **fait** : 22/22 au rang 1, ~55 ms |
| 2 | Chaîne `tools/scan-model/` + lecteur ONNX | lecture évaluée au banc, comparée à l'OCR Windows | **fait** : 64/66 contre 28/66 pour l'OCR Windows, ≈ 70 ms |
| 2 bis | Lecteur multipolice (11 polices des constructeurs) | même banc réel, lecture de chaque police mesurée | **fait** : 64/66 au banc, 93 à 98 % par police (avant : 0,5 à 95 %) |
| 3 | Intégration dans l'application | délai réel < 1 s, overlay inchangé | **fait** : 22/22 par le service de l'application, 47–250 ms en Release ; test en jeu à faire |
| 4 | Retrait de l'OCR Windows | si 2–3 font mieux et plus robuste (décision utilisateur) | **fait** : OCR sorti de l'application, gardé dans le CLI pour comparaison ; application en `net10.0` (−24 Mo publiés) |

## Étape 0 — identification de la police

Sources dans le `Data.p4k` (LIVE) :

- `Data\UI\fonts\Shared\FontConfig.xml` (CryXmlB) : 23 entrées vers 15 familles — Aldrich, Audimat Mono, Barlow
  Condensed, Blender Pro, Capsuula, Electrolize, Furore, Jura, Michroma, Open Sans, Orbitron, Outfit, Quantico,
  Raleway, Titillium Web.
- `Data\UI\fonts\Shared\fonts_en.swf` (SWF compressé zlib, v15) et `fonts_en.gfx` (Scaleform) : dessin des glyphes.

Méthode : lire les polices du SWF, dessiner les chiffres et la virgule de chaque police, comparer aux badges réels.

### Résultat (2026-12-04, LIVE 4.10)

**Le badge utilise Barlow Condensed SemiBold**, police n° 25 de `fonts_en.swf`.

Lecture du SWF : `CWS` version 15 (zlib), **29 polices** en balises `DefineFont3` standard (carré EM de 20480,
contours en courbes quadratiques, table de codes 16 bits, avances par glyphe). Le `.gfx` contient les mêmes 29
polices (en-tête `GFX`, non compressé) plus une balise Scaleform 1000. Le SWF contient aussi des polices propres à
CIG absentes du FontConfig (CIG Optical, CIG Chemline, CIGGEOCON, CIGCARFLT, CIG Drake Font) ; les trois dernières
n'ont pas de chiffres.

Mesure : pour 16 badges du banc de valeur connue (12 au sol, 4 dans l'espace), corrélation normalisée maximale entre
le canal vert du badge et la valeur dessinée dans chaque police (hauteur ±2 px, largeur ±15 %, décalage libre) :

| Police | NCC moyen | NCC min | Rapport l/h de « 63,000 » |
|---|---|---|---|
| **Barlow Condensed SemiBold (#25)** | **0,759** | **0,652** | 2,90 |
| Barlow Condensed Regular (#1) | 0,647 | 0,531 | 2,82 |
| Outfit Bold (#4) | 0,603 | 0,497 | 3,82 |
| Titillium Web SemiBold (#9) | 0,571 | 0,211 | 3,74 |
| Quantico (#19) | 0,562 | 0,249 | 3,81 |

Le pire badge de Barlow Condensed SemiBold (0,652) dépasse la moyenne de toutes les autres polices sauf la Regular.
La boîte OCR de « 63,000 » donne un rapport d'environ 3,1 (marges comprises) : seules les deux Barlow Condensed
ont ces proportions, les autres sont 30 à 90 % plus larges. À l'œil, à 15 px, les formes de 1, 4, 5, 7 et de la
virgule sont identiques.

Remarques pour l'entraînement :

- Le texte réel paraît **un peu plus gras** que le SemiBold dessiné (lueur du HUD, aberration chromatique, ou
  graisse synthétique du moteur). À couvrir par une augmentation d'épaisseur (dilatation légère).
- La confusion 6/8 s'explique : le 6 de Barlow a une terminaison haute ouverte qui se referme presque à 15 px.
  Le modèle doit l'apprendre sur des rendus à très petite taille.
- Empreintes (SHA-256, 16 premiers caractères) des fichiers LIVE 4.10 : `fonts_en.swf` `fc2d896123af5c2a`,
  `fonts_en.gfx` `c8cdec0a0565cbd6`. À recalculer par le CLI et à comparer à chaque mise à jour du jeu.
- Scripts d'exploration (lecteur `DefineFont3` en Python, rendu pair-impair, mesure NCC) : base de la future
  chaîne `tools/scan-model/` (étape 2). Le CLI C# n'aura qu'à extraire `fonts_en.swf` du p4k.

## Étape 1 — détecteur d'épingle

### Méthode retenue (prototype Python, puis portage C#)

- **Canal** : luminance L = (R + G + B) / 3. La couleur olive de la pastille n'est pas fiable (ciel clair, aberration
  chromatique) ; un canal « jaunissement » ((R + G) / 2 − B) a été essayé et abandonné.
- **Gabarit** : l'icône vectorielle du jeu `Data\UI\Textures\Vector\MobiGlas\Icons\PU_mobiapp_icon_current_location.svg`
  (épingle + ellipse de base), dessinée à 12 px de haut (remplissage pair-impair, sur-échantillonnage 4×4). 9 px : 21/22 ;
  8 px : 20–21/22. Un gabarit composite épingle + pastille a été moins bon.
- **Échelles** : la capture est réduite à 1080 lignes au plus, puis remise à l'échelle pour que l'épingle cherchée fasse
  12 px. Hauteurs d'épingle essayées : 0,75 %, 0,9 %, 1,05 %, 1,2 % et 1,4 % de la hauteur d'écran (mesurée : ≈ 1,05 %,
  22,7 px en 4K). Hypothèse : le HUD est proportionnel à la résolution (à confirmer avec les vraies captures 1080p/1440p).
  Plage large 0,55–1,8 % : 22/22 dans le top 5 mais seulement 18–19/22 au rang 1.
- **Corrélation normalisée** (NCC) directe, vectorisée, en parallèle par ligne ; corrélation forcée à 0 quand l'écart-type
  local de L est inférieur à 8 (zone unie). 5 meilleurs pics par échelle (suppression des non-maxima).
- **Vérification du texte** : énergie de gradient horizontal |dL/dx| dans la bande des chiffres (de +0,6 P à +3 P à droite
  du centre de l'épingle, ± 0,3 P en hauteur), comparée à deux bandes témoins au-dessus et au-dessous (0,75 à 1,3 P).
  Score = NCC + 0,1 × ln((texte + 1) / (témoin + 1)). C'est ce bonus qui fait passer de 18–19/22 à 22/22.
- Fusion des doublons trouvés à plusieurs échelles, 5 candidats au plus, du meilleur au moins bon.

### Code

- `Services/Scan/ScanPlane.cs` : plan flottant à un canal (luminance, redimensionnement à la manière de Pillow pour
  rester comparable au prototype et à la future chaîne d'entraînement, énergie de gradient).
- `Services/Scan/PinTemplate.cs` : rendu du SVG de l'épingle (SkiaSharp).
- `Services/Scan/BadgeDetector.cs` et `BadgeCandidate.cs` : le détecteur ; réglages `Detector*` dans `ScanConstants`.
- CLI : `scan-assets <dossier>` extrait du `Data.p4k` l'icône et `fonts_en.swf` avec leurs SHA-256
  (`scan-assets.json`) ; `scan-detect <dossiers> [--truth <fichier>] [--height 2160,1440,1080]` est le banc.
  Fichier de vérité terrain `private/debug/badges.txt` (lu automatiquement, comme `expected.txt`) :
  `nom_du_fichier x y largeur hauteur` par ligne (boîte du texte en pixels de la capture). Il note la localisation
  seule et permet de savoir si une mauvaise valeur vient du détecteur ou du lecteur ; facultatif pour les nouvelles
  captures (celles sans ligne sont détectées sans être notées).
- Empreinte de l'icône (LIVE 4.10) : `0945c926dc7bae06`.

### Résultat (2026-12-04, CLI en Release)

| Variante | Rang 1 | Top 5 | Détection moyenne | Pire |
|---|---|---|---|---|
| 2160p (captures d'origine) | **22/22** | 22/22 | 61 ms | 120 ms |
| 1440p (réduction) | **22/22** | 22/22 | 54 ms | 76 ms |
| 1080p (réduction) | **22/22** | 22/22 | 49 ms | 54 ms |

Plus 2 ms pour la luminance de la capture 4K. Le temps ne dépend presque pas de la résolution (les images de travail
ont la même taille à épingle égale). La capture `13-54-11-546` (64 000, jamais localisée par l'OCR Windows) est trouvée
au rang 1. Scores : corrélation avec l'épingle 0,70 à 0,90, bonus de texte +0,06 à +0,28.

Position du texte par rapport à l'épingle (boîtes de l'OCR Windows, donc approximatives), en hauteurs d'épingle P :
début des chiffres de +0,67 à +1,21 P du centre, fin de +2,1 à +3,5 P, centre du texte de 0,03 à 0,24 P plus bas que le
centre de l'épingle, hauteur des chiffres ≈ 0,66 P (boîtes serrées). Servira au recadrage du lecteur (étape 2).

Le compilé Debug est environ 10 fois plus lent (≈ 600 ms) : ne mesurer les temps qu'en Release.

## Étape 2 — chaîne `tools/scan-model/` et lecteur ONNX

### Méthode

- **Apprentissage sur des badges synthétiques uniquement** ; les 22 vraies captures (et leurs réductions) ne servent
  qu'à évaluer. Procédure complète et contrat entre l'entraînement et l'application : `tools/scan-model/README.md`.
- **Mesures sur les vrais badges** (en hauteurs d'épingle P) : chiffres de 0,57 à 0,70 P de haut (moyenne 0,61),
  début des chiffres à 0,66–0,88 P du centre de l'épingle, centre du texte 0,04 à 0,17 P plus bas que celui de
  l'épingle. Couleur du texte variable : blanc ou jaune pâle au sol, orange ou rouge en vaisseau. Aberration
  chromatique d'environ 2 px en 4K.
- **Synthèse** : chiffres dessinés avec la police du jeu (Barlow Condensed SemiBold lue dans `fonts_en.swf`) et
  l'épingle du SVG du jeu ; pastille translucide avec trame et liseré, couleurs du HUD, ombre, lueur, aberration
  chromatique, léger épaississement, flou, bruit, JPEG ; fonds tirés des captures (1100 morceaux loin des badges) ou
  procéduraux ; erreurs du détecteur simulées (centre ± 0,04 P, échelle 0,88–1,14) ; contraste minimal garanti ;
  10 % d'exemples sans badge (texte vide), pour que les faux candidats du détecteur ne donnent pas de lecture sûre
  d'elle. Environ 4,6 ms par badge, 20 processus en parallèle.
- **Recadrage** autour du centre de l'épingle : x de +0,35 à +4,55 P, y de −0,55 à +0,85 P, ramené à 96 × 32 en
  luminance.
- **Ombre et graisse** (mesurées sur le « 17,080 » en 4K) : fond ≈ 180, intérieur des chiffres 210–250, ombre nette
  d'environ 1 px en bas à droite qui descend à 120–150 ; traits de 3 px pour 15 px de haut, plus gras que la police.
  La synthèse met cette ombre dans 85 % des cas et épaissit les chiffres de 1 à 5 % de leur hauteur par côté.
- **Réseau** : CRNN (convolutions 32-64-128-128-192, convolution 1D résiduelle, ≈ 690 000 paramètres), sortie CTC
  sur 24 pas, alphabet `0-9` et `,`. AdamW + OneCycle, **4000 pas** de 256 badges (1 million de badges, ≈ 5 min),
  moyenne glissante des poids (EMA 0,999) évaluée et exportée.
- **Choix de la valeur** (décision du 2026-12-04, « la meilleure lecture ») : les 5 candidats du détecteur sont lus
  en un seul passage du modèle ; la valeur retenue est la lecture bien formée (`^[1-9]\d{0,2}(,\d{3})*$`) de plus
  forte confiance (probabilité minimale des caractères émis).
- **Export** ONNX (opset 18, taille de lot libre) contrôlé contre PyTorch (écart < 1e-3), avec `badge-reader.json` :
  géométrie du recadrage, entrée et sortie, empreintes de la police et de l'icône utilisées, résultats de
  l'évaluation.

### Code

- `tools/scan-model/` : `scanmodel/` (lecture du SWF, rendu de l'épingle, synthèse, géométrie, réseau),
  `prepare_backgrounds.py`, `preview.py`, `train.py`, README. `data/` et `runs/` ne sont pas versionnés.
- `Services/Scan/BadgeReader.cs` (session ONNX Runtime, recadrage, décodage CTC, meilleure lecture),
  `BadgeReaderMetadata.cs`, `BadgeReading.cs`, `ScanPlane.Crop`. Modèle embarqué :
  `Resources/badge-reader.onnx` et `.json`. Paquet `Microsoft.ML.OnnxRuntime` 1.32.0.
- CLI : `scan-read <dossiers> [--height 2160,1440,1080] [--dump <dossier>] [--model <onnx>]` (banc de lecture) ;
  `scan-detect --export <csv>` (candidats des vraies captures pour l'évaluation Python).
- Publication : les `.lib` livrés par le paquet OnnxRuntime (21 Mo, inutiles à l'exécution) sont exclus par la cible
  `ExcludeOnnxRuntimeLinkLibraries` du csproj.

### Mise au point

| Essai | 2160p | 1440p | 1080p | Synthétique |
|---|---|---|---|---|
| 1000 pas, première synthèse | 20/22 | 18/22 | 19/22 | — |
| 20 000 pas, première synthèse | 15/22 | 15/22 | 18/22 | 96,9 % |
| 6000 pas, ombre + fonds clairs + EMA (meilleur point : 3000–4000 pas) | 22/22 | 22/22 | 22/22 | 95,7 % |
| **4000 pas, graine 2026 (modèle exporté)** | **20/22** | **22/22** | **22/22** | 95,6 % |
| 4000 pas, graine 2027 | 20/22 | 22/22 | 21/22 | 95,4 % |
| 4000 pas, épaississement jusqu'à 7 % (graines 2026 / 2027) | 22 / 19 | 22 / 22 | 20 / 21 | ≈ 94,3 % |

- **Entraîner longtemps dégrade la lecture réelle** alors que la précision synthétique monte encore : le modèle se
  spécialise sur ce que la synthèse a d'artificiel. Avec la première synthèse (ombre faible une fois sur deux, fonds
  surtout sombres), la lecture réelle oscillait de 14 à 22/22 d'un point de contrôle à l'autre.
- L'ombre nette, les fonds clairs (60 % de morceaux de captures) et la moyenne des poids ont supprimé l'essentiel de
  l'écart. Les erreurs restantes changent de place selon la graine et portent presque toutes sur le **6** des captures
  `13-54-11-546` (64 000) et `22-40-14-83E` (16 900, espace) : en 4K, l'ouverture du 6 est presque fermée par la graisse
  ajoutée par le moteur, l'ombre et l'aberration chromatique (confusion 6/8 déjà notée à l'étape 0).
- **Biais** : les 22 captures ont servi à la fois de source de fonds (loin des badges), de guide pour la synthèse et
  pour le nombre de pas. Le score réel est donc optimiste ; il faudra le revalider sur les captures de la semaine du
  2026-12-07, sans retoucher la synthèse entre-temps.
- Essayé et écarté pour l'instant : vote sur trois échelles de recadrage (0,94 / 1 / 1,06) : +1 à +2 lectures justes
  en basse résolution avec le modèle d'essai, mais de nouvelles erreurs (« 84,000 », lecture « 4 » d'un faux
  candidat répétée sur les trois échelles).

### Résultat (2026-12-04, CLI en Release, captures de `private/debug`)

| Variante | Nouvelle chaîne | OCR Windows (`scan-image`) |
|---|---|---|
| 2160p (captures d'origine) | **20/22** | 20/22 |
| 1440p (réduction) | **22/22** | 8/22 |
| 1080p (réduction) | **22/22** | 0/22 |
| Temps par capture | détection 47–68 ms + lecture des 5 candidats ≈ 2 ms | 0,6 à 1,1 s en moyenne, jusqu'à 3,1 s |

- Les deux échecs en 4K : `22-40-14-83E` lu « 186,900 » (confiance 0,36) et `13-54-11-546` lu « 4,000 » (0,71) au
  lieu de 16 900 et 64 000. L'OCR Windows échoue aussi sur `13-54-11-546` (badge jamais trouvé). Les faux candidats
  du détecteur ne donnent plus aucune lecture grâce aux exemples sans badge.
- **Le C# reproduit exactement l'évaluation Python** : recadrages identiques à 1 niveau de gris près (0,02 % des
  pixels), mêmes lectures et mêmes confiances. Les entrées sont arrondies à l'entier comme les images d'entraînement.
- Poids : modèle de 2,7 Mo (2,5 Mo compressé), OnnxRuntime ≈ 20 Mo (7,2 Mo compressé dans l'exécutable à fichier
  unique). L'exécutable publié passe à ≈ 85 Mo, soit environ +10 Mo.
- À voir à l'étape 3 : la confiance de la lecture retenue (seuil d'affichage) ; un seuil vers 0,4 aurait écarté
  « 186,900 » mais pas « 4,000 ».

## Étape 2 bis — une police par constructeur (décision du 2026-12-04 : « multipolice »)

### Constat

L'analyse des fichiers du jeu (`Documents/2026-12-04-police-badge-scan-preuves.md`) montre que le texte du badge est
un champ Heading1 dont la police dépend du **constructeur du vaisseau** : Barlow Condensed SemiBold n'est que celle de
MISC (les 18 captures au sol, en Prospector) ; les 4 captures dans l'espace (ARGO MOTH) sont en Barlow Condensed
Regular. Le modèle commité (d9df22f), mesuré sur 600 badges synthétiques par police à la même taille de police :

| Police | Constructeurs | Justes | Fausses mais sûres |
|---|---|---|---|
| Barlow Condensed SemiBold | MISC | 95,8 % | 1,8 % |
| Barlow Condensed Regular | ARGO, Crusader | 94,8 % | 2,7 % |
| 9 autres polices | Anvil, Drake, Greycat, Aegis, Origin… | 0,5 à 45 % | 7 à 45 % |

Les lectures fausses mais bien formées et sûres (confiance ≥ 0,5) ne seraient filtrées par rien. De plus, Orbitron,
Aldrich et Electrolize sont 1,6 à 1,9 fois plus larges que Barlow Condensed : à 6 chiffres, la valeur dépassait la
zone lue (x ≤ 4,55 P).

### Méthode

- **Liste des polices lue dans le DataCore** par `scan-assets` : canevas `TextFieldWidgetStandard` (GUID
  `ed45b6af-…`, canevas par défaut des champs texte fixé dans l'exécutable), entrée Heading1 (tag
  `textstyle-heading1`) par défaut et de chaque marque (`brandStyles`) → fiche `BuildingBlocks_FontStyle` (nom
  d'export, `scaleModifier`, marges). Seuls comptent les constructeurs cités par un vaisseau ou un véhicule
  (`VehicleComponentParams.manufacturer` des entités `spaceships` et `groundvehicles`) et leur
  `BuildingBlocksStyle` ; les styles de boutiques sont écartés. Résultat, écrit dans `scan-assets.json`
  (`badgeFonts`) : **11 polices**, toutes dans `fonts_en.swf` (export → `DefineFont3` par la balise `ExportAssets`).
- **Taille** : même taille de police pour toutes les marques (40, posée par le widget ; les captures MISC et ARGO ont
  la même hauteur de chiffres), multipliée par le `scaleModifier` de la fiche. Ces facteurs (0,84 à 1) ramènent les
  chiffres de toutes les polices à 0,59–0,64 EM : les concepteurs normalisent visiblement la hauteur.
- **Synthèse** : police tirée à parts égales parmi les 11 ; géométrie mesurée gardée pour les deux Barlow Condensed,
  marges élargies pour les autres (début du texte 0,55–0,95 P, centre −0,10 à +0,28 P) faute de captures ; une valeur
  qui sortirait de la zone lue est rejetée (pas d'apprentissage d'une fin devinée).
- **Zone lue élargie** : x de +0,35 à **+5,95 P** (« 888,888 » en Orbitron), entrée **128 × 32** (même résolution,
  22,9 px par P), sortie CTC sur 32 pas. Le réseau, entièrement convolutif, ne change pas ; le C# lit la géométrie dans
  `badge-reader.json` et n'a pas changé non plus.
- **Évaluation** : 300 badges synthétiques par police (score par police dans `badge-reader.json`), plus le banc réel
  MISC et ARGO comme avant. `badge-reader.json` garde aussi la liste des polices apprises (`gameAssets.badgeFonts`),
  à comparer à `scan-assets.json` après une mise à jour du jeu.
- **Textes du HUD dans les exemples sans badge** (20 % des exemples au lieu de 10 %) : mots, nombres avec unité,
  décimales à point, deux-points, dans les polices des constructeurs. Un texte avec des chiffres reste entier dans la
  zone lue (coupé, « 6.84 » deviendrait « 84 », une vraie valeur).
- **5000 pas** (≈ 7 min) au lieu de 4000 : la lecture réelle plafonne de 4000 à 6000 pas.

### Code

- CLI `scan-assets` : lecture du DataCore (`Data\Game2.dcb`) et liste `badgeFonts` dans `scan-assets.json`.
- `scanmodel/swf.py` : polices chargées par nom d'export (`load_exported_fonts`) ; `scanmodel/synth.py` : une police
  tirée par badge, taille selon la fiche, rejet hors cadre, textes du HUD dans les exemples sans badge ;
  `scanmodel/geometry.py` : zone élargie, entrée 128 × 32 ; `train.py` : évaluation par police et sur les exemples sans
  badge, options `--negatives` et `--measured-weight` ; `preview.py` : une colonne par police, une ligne d'exemples
  sans badge.
- C# : `BadgeReaderMetadata.BadgeFontSpec` (liste des polices apprises) ; rien d'autre, la géométrie est lue dans le
  JSON.

### Mise au point

| Essai | 2160p | 1440p | 1080p | Synthétique | Lectures sûres sans badge |
|---|---|---|---|---|---|
| Modèle d9df22f (une seule police) | 20/22 | 22/22 | 22/22 | 95,6 % (MISC seule) | — |
| 11 polices, exemples sans badge sans texte, meilleur point (5000–6000 pas) | 21–22/22 | 19–20/22 | 20/22 | 96,8–97,2 % | — |
| 11 polices, 8000 pas | 19/22 | 18/22 | 19/22 | 97,4 % | — |
| + textes du HUD dans les exemples sans badge, 6000 pas | 22/22 | 21/22 | 21/22 | 96,6 % | 0,5 % |
| idem, poids triple pour les deux Barlow Condensed | 22/22 | 21/22 | 20/22 | 96,7 % | 0,1 % |
| **idem à parts égales, 5000 pas, graine 2026 (modèle exporté)** | **22/22** | **22/22** | **20/22** | 96,1 % | 0,5 % |

- **Faux candidats lus** : sans textes du HUD dans les exemples sans badge, le modèle multipolice lisait les chiffres
  des éléments du HUD où tombent les faux candidats du détecteur (« 9km » lu « 9 » à 0,99, « 7 » à 0,75) et la
  meilleure lecture n'était plus celle du badge. Avec une seule police, il les ignorait. Avec les textes du HUD,
  les faux candidats ne lisent plus rien sur le banc.
- **Sur-entraînement** : comme avec une seule police, la lecture réelle se dégrade au-delà d'environ 6000 pas.
- **Poids des polices Barlow** : les tripler n'apporte rien de net (+1 à 2 points en synthétique sur ces deux
  polices, même banc réel) ; parts égales retenues.
- Les deux Barlow Condensed restent les polices les plus difficiles en synthétique (89–93 % contre 96–98 %) : chiffres
  étroits, à 15 px de haut en 4K et moins en 1080p.

### Résultat (2026-12-04, CLI en Release, captures de `private/debug`)

| Variante | Multipolice | Modèle d9df22f (MISC seule) | OCR Windows |
|---|---|---|---|
| 2160p | **22/22** | 20/22 | 20/22 |
| 1440p (réduction) | **22/22** | 22/22 | 8/22 |
| 1080p (réduction) | 20/22 | 22/22 | 0/22 |
| Total | **64/66** | 64/66 | 28/66 |
| Temps | détection 47–59 ms + lecture des 5 candidats ≈ 2,3 ms | ≈ 2 ms de lecture | 0,6 à 1,1 s |

Lecture par police (600 badges synthétiques par police, modèle exporté ; « avant » = modèle d9df22f, mesuré avec la
synthèse d'alors, sans facteur d'échelle ni zone élargie) :

| Police | Constructeurs | Justes | Fausses mais sûres (avant) |
|---|---|---|---|
| Aldrich | Anvil, RSI 2025, Vanduul, Kruger | 96,0 % | 2,8 % (19,5 %) |
| Barlow Condensed Regular | ARGO, Crusader | 93,0 % | 3,0 % (2,7 %) |
| Barlow Condensed SemiBold | MISC | 93,5 % | 3,0 % (1,8 %) |
| Electrolize | C.O., Esperia, Tumbril | 98,0 % | 0,3 % (18,3 %) |
| Audimat Mono (`$Low-Reg`) | Drake, Gallenson (GLSN) | 96,3 % | 2,0 % (34,0 %) |
| Orbitron Medium | Greycat | 97,2 % | 1,0 % (6,8 %) |
| Outfit | Gatac, Aopoa | 98,2 % | 0,8 % (23,5 %) |
| Blender Pro Bold | Origin, RSI (ancien) | 98,2 % | 1,2 % (45,2 %) |
| Blender Pro Book | Mirai | 97,3 % | 1,3 % (31,7 %) |
| Blender Pro Medium | Banu, Mirai 2025 | 97,5 % | 1,7 % (31,5 %) |
| Titillium Web | Aegis | 96,3 % | 1,8 % (32,3 %) |

- Les deux échecs, en 1080p réduit : `22-40-14-83E` (ARGO) lu « 18,900 » (0,72) au lieu de 16 900, la confusion 6/8
  déjà connue ; `13-49-51-B32` lu « 546,000 » (0,50) au lieu de 56 000. Le C# donne les mêmes lectures et confiances
  que l'évaluation Python.
- Le recul en 1080p (20/22 contre 22/22) et le léger recul de Barlow en synthétique sont le prix des 9 autres
  polices ; les vraies captures 1080p de la semaine du 2026-12-07 diront s'il se confirme.
- **Non vérifié sur de vrais badges** : les 9 polices hors Barlow (taille et position déduites des fiches de police).
  Captures à demander : au moins un vaisseau Drake, un Anvil ou RSI, un Greycat. Elles confirmeront aussi en jeu que
  la police suit le constructeur.
- Le modèle garde la même taille (2,7 Mo) ; la zone lue plus large coûte ≈ 0,3 ms de lecture.

## Étape 3 — intégration dans l'application

### Décisions (validées par l'utilisateur le 2026-12-04)

- **Nouvelle chaîne seule** : l'OCR Windows n'est plus appelé ; son code reste jusqu'à l'étape 4.
- **Aucun seuil de confiance** : toute valeur bien formée est affichée, la confiance ne va qu'au journal. Au banc, les
  lectures justes descendent à 0,41 (« 64,000 » en 1080p) et les deux fausses sont à 0,50 et 0,72 : un seuil
  supprimerait surtout des lectures justes.
- **Avant le chargement du `Data.p4k`** (icône de l'épingle pas encore lue) : message dans l'overlay, au centre de la
  fenêtre du jeu (« Scan indisponible : Data.p4k en cours de chargement »).

### Code

- `BadgeSignatureReaderService` (`Services/Scan`) implémente `ISignatureOcrService` et remplace
  `WindowsSignatureOcrService` dans l'injection de dépendances :
  - le modèle est chargé en arrière-plan à la construction ;
  - l'icône de l'épingle est lue dans le `Data.p4k` (`ScanConstants.PinIconP4kPath`) dès que `FileLoadState` passe à
    `Loaded`, puis relue si un autre `Data.p4k` est choisi ; une empreinte SHA-256 différente de celle de
    `badge-reader.json` est signalée dans le journal ;
  - une capture fictive est lue une fois au chargement, hors scan (compilation JIT, initialisation d'OnnxRuntime) ;
  - lecture : luminance → détecteur → lecture des 5 candidats → `BadgeReader.SelectBest` (lecture la plus sûre) ;
  - la position de l'overlay vient de la zone lue (bord gauche et bas, en hauteurs d'épingle), convertie en
    coordonnées écran ;
  - avec `STARXELEM_SCAN_DEBUG_DIR`, les 5 recadrages sont enregistrés (`badge_1.png`…), en plus de la capture.
- `ISignatureOcrService.AvailabilityChanged` : l'avertissement des Paramètres disparaît quand le scan devient possible.
- L'orchestrateur affiche `UnavailableReason` dans l'overlay quand la lecture est impossible ; le reste est inchangé
  (valeur connue en base → minéraux, sinon « signature inconnue » et voisins).
- Banc `scan-image` : passe par défaut par ce service et le vrai `Data.p4k` (`--p4k`, sinon LIVE) ; `--windows-ocr`
  pour l'ancien OCR.

### Résultat (2026-12-04, banc `scan-image` sur `private/debug`, captures 4K)

| Mesure | Release | Debug |
|---|---|---|
| Lecture juste | 22/22 | 4/4 (`espace`) |
| Luminance + détection + lecture, par capture | 47 à 250 ms | ≈ 650 ms |
| Lecteur prêt après l'ouverture du `Data.p4k` | ≈ 170 ms | ≈ 900 ms |

- Délai complet en jeu : à ces temps s'ajoutent la capture GDI et l'affichage de l'overlay (estimés à 30–60 ms et
  quelques ms, non mesurés : le jeu n'était pas lancé). En Release, on reste nettement sous 1 s. En Debug, environ
  0,75 s : la marge est faible.
- Application lancée sur l'onglet Paramètres : aucun avertissement une fois le `Data.p4k` chargé.
- Premier essai de l'utilisateur (capture d'un Aegis Idris dans une visionneuse, sur l'écran principal) : « 10,755 »
  bien lu, mais popup décalée vers la gauche. Le défaut existait déjà avec l'OCR Windows : `ClampToScreen` lisait la
  taille de la fenêtre juste après `Show()`, quand elle a encore sa taille par défaut (≈ 1905 × 992). Toute popup
  demandée au-delà de x = 1935 ou y = 1096 (écran 4K à 150 %) revenait donc vers le centre. Avec l'OCR, le badge
  était presque toujours au centre, ce qui masquait le défaut. Correction : la fenêtre est mesurée et placée avant
  `Show()`, avec une taille convertie selon l'échelle de l'écran. Vérifié par un programme d'essai sur les deux
  écrans : position exacte, ou collée au bord quand elle déborderait.
- **Reste à vérifier en jeu** : délai réel, et position de la popup avec la correction. Le délai de chaque scan est
  écrit dans le journal au niveau Information, donc visible en Debug seulement.
- Plus de filtre de plausibilité, contrairement à l'OCR Windows (3 000 à 120 000) : un faux candidat qui lirait
  « 9 » s'afficherait comme « signature inconnue ». Au banc, les faux candidats ne lisent rien.

## Étape 4 — retrait de l'OCR Windows

### Décisions (validées par l'utilisateur le 2026-12-04)

- **Application en `net10.0`**, comme avant le scan. Le TFM `net10.0-windows10.0.19041.0` n'avait été adopté
  (commit 0ef2065) que pour `Windows.Media.Ocr` ; il faisait publier `Microsoft.Windows.SDK.NET.dll` (23,7 Mo) et
  `WinRT.Runtime.dll`. Contrepartie acceptée : avertissements CA1416 sur les API Windows (10, dans
  `RegistrySettingsService`), laissés tels quels.
- **OCR déplacé dans le CLI**, pour garder la comparaison au banc (`scan-image --windows-ocr [--learn]`,
  `scan-template`). Le CLI reste en `net10.0-windows10.0.19041.0`.
- **Fichier `scan-glyphs.json` des utilisateurs laissé en place** (base apprise à côté de la base locale) : inerte,
  aucun code de nettoyage.
- **Renommage** : plus de « OCR » dans les noms de l'application, et la confiance du lecteur remplace les votes.

### Code

- Déplacés dans `src/StarXelem.cli.testdb/WindowsOcr/` (espace de noms `StarXelem.Cli.TestDb.WindowsOcr`) :
  `WindowsSignatureOcrService`, `DigitTemplateReader`, `DigitGlyphStore`, `IDigitGlyphStore`, `ScanImageOps`, et la
  graine `scan-glyphs.json` (ressource embarquée du CLI, nom logique `WindowsOcr.scan-glyphs.json`). Les réglages
  `Ocr*`, `Template*`, `AutoLearn*` et `Glyph*` passent de `ScanConstants` à `WindowsOcrConstants` (CLI) ;
  `GlyphStoreFileName` disparaît avec l'enregistrement de `IDigitGlyphStore` dans l'injection de dépendances.
- `ISignatureOcrService` → `ISignatureReaderService`, `DesignSignatureOcrService` → `DesignSignatureReaderService` ;
  dans les Paramètres, `IsOcrAvailable` → `IsReaderAvailable` et `OcrUnavailableReason` → `ReaderUnavailableReason`.
- `SignatureCandidate(Value, RawText, ScreenBounds, Confidence)` : `Votes`, `ValidPasses` et `FromTemplates`
  disparaissent. L'OCR du CLI les garde dans un candidat interne et renvoie comme confiance la part des passes qui
  ont voté pour la valeur. Le banc `scan-image` affiche la confiance.

### Résultat (2026-12-04, Debug)

| Vérification | Résultat |
|---|---|
| Compilation de la solution (`--no-incremental`) | 0 erreur CS ou AVLN ; 10 avertissements CA1416 nouveaux, tous dans `RegistrySettingsService` (API du registre) |
| `scan-image`, lecteur de l'application | 18/18 au sol, 4/4 dans l'espace |
| `scan-image --windows-ocr`, OCR déplacé dans le CLI | 16/18 et 4/4 : les deux échecs du point de départ (18 960 pour 16 960, 64 000 jamais localisé) ; graine de 118 glyphes chargée |
| `scan-template` | s'exécute (code de l'expérience seulement déplacé ; résultats non comparés à l'avant) |
| Application lancée (`bin\Debug\net10.0\`), onglet Paramètres | paramètres du registre et joystick chargés ; aucun avertissement de scan une fois le `Data.p4k` chargé |
