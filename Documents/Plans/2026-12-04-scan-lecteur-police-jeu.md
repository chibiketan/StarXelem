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
| 0 | Identifier la police du badge parmi celles du jeu | police exacte, ou constat d'échec → rediscussion | **fait** : Barlow Condensed SemiBold |
| 1 | Détecteur d'épingle en C# | localisation sur 22/22 captures (et variantes réduites), temps mesuré | **fait** : 22/22 au rang 1, ~55 ms |
| 2 | Chaîne `tools/scan-model/` + lecteur ONNX | lecture évaluée au banc, comparée à l'OCR Windows | — |
| 3 | Intégration dans l'application | délai réel < 1 s, overlay inchangé | — |
| 4 | Retrait de l'OCR Windows | si 2–3 font mieux et plus robuste (décision utilisateur) | — |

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
