# Nyx I, étape 5 : position du joueur (2026-12-21)

## Décisions de l'utilisateur

| Sujet | Décision |
|---|---|
| Centre de la planète et rotation | **Lus dans le p4k.** θ_ref reste une constante livrée (94,1652° à 2026-12-21 08:00:00 UTC) |
| Heure NTP | **Au démarrage de l'application, puis toutes les 30 min** |
| « Recaler la position » | **Pas pour l'instant** : seule la constante livrée sert |
| Essai en jeu | **Reporté à l'étape 6**, avec l'écran carte. Seuls les tests unitaires sont faits maintenant |

## Ce qui est codé

- **`Services/Planet/PlanetFrame`** : repère tournant de la planète.
  - **Lecture dans le p4k.** Le centre vient du `pos` de l'enfant `entityName="nyx1"` de `nyxsystem.xml`, dans `nyxsystem.socpak` ; les positions des parents sont composées. L'axe et la période viennent de l'entité qui porte `planetRotationSpeed` dans `nyx1.xml` (`nyx1.socpak`).
  - **Conversions.** `ToPlanet` et `ToRoot` font une rotation autour de l'axe (formule de Rodrigues). Avec l'axe z de Nyx I, c'est exactement la formule du § 4.2.
  - **Valeurs lues dans LIVE 5.0.205.33738.** Centre (6 469 339 219,7629 ; −3 794 425 469,1675 ; 0) m, axe (0, 0, 1), un tour en 2,48 h : ce sont les valeurs de la note.
- **`Services/Position/ShowLocationParser`** : lecture du texte `Coordinates: x:… y:… z:…`, en culture invariante.
- **`Services/Position/SntpNetworkTimeService`** (`INetworkTimeService`) : heure réseau.
  - Interroge `time.windows.com`, puis `pool.ntp.org` en secours. Quatre requêtes par serveur ; on garde celle dont l'aller-retour est le plus court.
  - Mesure au démarrage, puis toutes les 30 min. Elle est lancée dans `App.OnFrameworkInitializationCompleted`.
  - `Correct(pcUtc)` corrige une heure du PC. Sans réponse d'un serveur, l'heure du PC sert telle quelle et `IsSynchronized` reste faux.
  - La requête n'envoie que l'en-tête client SNTP (48 octets).
- **`Services/Position/Win32ClipboardPositionService`** (`IPlayerPositionService`) : écoute du presse-papiers.
  - Une fenêtre de messages (`HWND_MESSAGE`), sur un fil STA dédié, reçoit `WM_CLIPBOARDUPDATE` (`AddClipboardFormatListener`). L'heure est prise dès la notification.
  - Marche et arrêt par `StartListening` et `StopListening` ; l'écoute s'arrête à la fermeture de l'application.
  - L'historique reste en mémoire, pour la session.
  - Une copie est refusée si le repère n'est pas chargé, ou si elle est à plus de 1 050 km du centre. La raison est publiée dans `CopyRejected`.
  - Le service pour le concepteur est `DesignPlayerPositionService`.
- **CLI** :
  - `--probe-nyx1 --sntp` mesure l'écart de l'horloge et affiche le repère lu dans le p4k ;
  - `--find-frame` fouille les socpak.

## Contrôles

- **Tests `Nyx1PositionTests` : 14 tests, tous réussis.**
  - **Repère lu dans le p4k :** égal aux constantes de la note.
  - **18 captures** (`nyx1-ref-captures.csv`, heures exactes des fichiers de capture) : avec θ_ref = 94,145° et l'heure du PC, l'écart à la console est celui de `rotation_nyx1.py` à 5 cm près. La distance à l'axe se conserve à 10 m près.
  - **3 copies horodatées par SNTP :** à moins de 10 m de la console avec l'angle livré.
  - **Copie du § 4.1 :** 433 m de rotation avant correction, 1 à 2,5 m de la console une fois la rotation de 0,73 s retirée.
  - **Autres contrôles :** aller-retour entre les deux repères ; un tour complet en 2,48 h ; lecture du texte (virgule refusée, ligne de console refusée) ; correction de l'heure ; refus loin de la planète ; calcul de l'écart et de l'aller-retour SNTP.
- **Suite complète : 42 tests sur 42.**
- **Essai réel de la commande `--sntp` (2026-12-21) :** `time.windows.com` répond, l'horloge du PC retarde de 45 ms, aller-retour de 17 ms.

## Non vérifié

- **L'écoute réelle du presse-papiers par l'application.** Elle n'est pas testée automatiquement, pour ne pas écraser le presse-papiers de l'utilisateur. Elle sera essayée en jeu à l'étape 6.
- **La période de rotation est confirmée (2026-12-23).** Une capture montre `nyx1`, `Root` et `ServerTime` (12:39:38) ensemble, 52,7 h soit 21 tours après la référence : angle mesuré 178,4628°, prévu 178,4394°. L'écart de 0,58 s tient dans l'arrondi de l'heure affichée (à la seconde inférieure). La période de 2,48 h est donc juste à environ 0,03 s par tour, et θ_ref n'a pas à changer.
