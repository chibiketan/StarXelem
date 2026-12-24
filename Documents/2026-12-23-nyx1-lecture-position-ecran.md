# Lecture régulière de la position à l'écran (`r_DisplayInfo`)

Cadrage du 2026-12-23, validé avec l'utilisateur. Codé et testé le même jour ; suivi essayé en jeu le même jour, validé par l'utilisateur (« le suivi est top »).

## Ce que le jeu affiche

Avec `r_DisplayInfo 1`, le coin en haut à droite montre la pile des zones, dont une ligne :

`Zone: nyx1 Pos: -971.5501km 244.7324km 66.1163km`

- C'est la position dans le repère de la planète, à 10 cm près : ni heure, ni rotation à calculer.
- La ligne change de hauteur : elle descend quand le joueur est près d'un lieu (zones plus précises au-dessus).
- Une coordonnée peut être en `km` ou en `m` (vu sur les lignes d'autres zones).
- La ligne `Zone: Root` de la même image donne la position dans le repère du système, et `ServerTime` l'heure : de quoi recaler θ_ref à l'étape 8.

## Essai de lecture

Texte à chasse fixe : chaque caractère est comparé à un modèle moyen, sans réseau de neurones. Chaque capture est lue avec des modèles appris sur les autres.

| Captures (3840 × 2160, JPEG du jeu) | Résultat |
|---|---|
| 13 avec le texte affiché | 11 lues sans erreur, 2 non lues (fond clair), 0 position fausse |
| 2 sans le texte | rien de lu, comme attendu |

Version codée (`DisplayInfoReader`) : la forme de la ligne (texte fixe, puis trois coordonnées) est imposée, ce qui lève les deux échecs. Chaque capture lue avec des modèles appris sur les autres : **13 sur 13, 0 fausse**. Avec les modèles livrés, appris sur 8 captures, les 5 autres sont lues aussi.

Limites : un seul vaisseau à bord, et des captures JPEG du jeu. La chaîne complète (capture par Windows, lecture, carte) a été essayée sur une fenêtre factice montrant une capture, pas encore sur le jeu.

## Taille du texte selon la résolution

Mesuré le 2026-12-23 sur une capture du menu, jeu réglé en 1920 × 1080 sur l'écran 4K : le fichier fait 3840 × 2160, l'image 1080p a été agrandie × 2. Ramené à 1920 × 1080, le texte a exactement la taille de la 4K (pas de 11,26 pixels), et les modèles de la 4K lisent la ligne `Zone: Root` : tous les chiffres sont justes. Lu tel quel, sans réduction, rien n'est reconnu.

Règle : le texte a une taille fixe en pixels du **rendu du jeu**. Il faut donc ramener la capture à la résolution réglée dans le jeu (`Width` et `Height` de `USER/Client/0/Profiles/default/attributes.xml`) avant de lire. Vérifié le 2026-12-23 en vrai 1920 × 1080 et 2560 × 1440 (« borderless ») : même taille, même place, lu sans réduction. Agrandissement × 1,5 (1440p étiré sur la 4K) vérifié seulement sur une image agrandie par nos soins.

## Choix validés

| Sujet | Choix |
|---|---|
| Rythme | Réglable dans les Paramètres : 1, 2, 5 ou 10 s |
| Lecture en échec | L'estimation par la vitesse prend le relais depuis la dernière position lue ; message si rien n'est lu pendant 10 s |
| Overlay | Position par défaut en haut à gauche ; message s'il est glissé sur la zone lue. Pas d'exclusion des captures |
| Activation | Bouton de l'écran carte, à côté de « Écoute /showlocation », état mémorisé ; ne tourne que si le jeu est ouvert |
| Distance parcourue | Masquée tant que la dernière position a moins de « rythme + 2 s » ; affichée au-delà |
| Trajet | Tracé sur la carte pour la session, un point au plus tous les 100 m ; les relevés `/showlocation` restent |
| Résolutions | Toutes dès la première version |
| Texte introuvable | Message qui rappelle `r_DisplayInfo 1` |

## Ce qui est codé

- `Services/Position/Screen/DisplayInfoReader.cs` : lecteur, modèles dans `display-info-glyphs.json` (27 caractères, 11 × 17 pixels).
- `ScreenPositionService` : capture du seul coin en haut à droite (600 × 240 pixels du rendu), réduction à la résolution du jeu, sinon taille réelle. Refus d'une position à moins de 950 km ou plus de 1 050 km du centre ; un saut impossible attend une deuxième lecture qui le confirme.
- Rythme par défaut : 1 s. Une lecture prend moins de 50 ms.
- Overlay : sous « rythme + 2 s », ni distance parcourue ni marque « estimé » ; l'estimation sert quand même à suivre le mouvement entre deux lectures.
- Essai sans le jeu : option de lancement `--map-read-screen` (ne change pas le réglage enregistré).

## Reste à faire

- Vu en jeu le 2026-12-23 : lecture en vol jusqu'à 16 m de la cible, de nuit sous la pluie, trajet et overlay à jour, avec un `r_DisplayInfo` plus détaillé que le niveau 1.
- Pas encore confirmé : fond clair (neige, ciel de jour), menus ouverts, changement de zone.
- Défaut vu sur la carte et corrigé le 2026-12-23 : tout près de la cible, le rond du joueur cachait le début de l'étiquette de distance (« 6 m · 201° », premier chiffre masqué). Elle passe maintenant à droite des cercles.
- Avertissement de l'overlay glissé sur la zone lue : codé, jamais vu à l'écran.
