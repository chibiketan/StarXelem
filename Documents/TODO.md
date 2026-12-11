# TODO list

## global
- [X] 20/11/2026 : Passer à avalonia 12

## Ecran liste d'objet
- [X] 23/11/2026 : Ajouter les informations sur les objets craft
- [X] 23/11/2026 : Ajouter une case à cocher, active par défaut, pour masquer les objets nommés « <= PLACEHOLDER => » (demande d'utilisateurs)


## Ecran mon hangar
- [X] Ajouter une vue pour voir le loadout des vaisseaux

## Ecran liste des BP
- [X] Ajouter les informations sur les éléments détenus si l'inventaire est déjà chargé pour savoir si on peut le craft ou non
- [ ] Dans la liste des missions accrochées à un pool, trouver une mise en perspective des missions inactives/pas prêtes
- [ ] Permettre la navigation vers les missions en cliquant sur le nom

## Ecran minage
- [ ] Valider les contrôles `mx-` de l'écran Minage avec la charte graphique (`Style/SxTheme.axaml`, conventions de design, tokens) : les intégrer à la charte ou les remplacer par ses contrôles
- [ ] Valider le style `res-link` des liens vers l'écran Minage dans l'écran Blueprints (or et souligné au survol) avec la charte graphique

## Ecran liste des missions
- [ ] Ajouter la notion de mission d'introduction utilisée par les générateurs (exemple battaglia_generator.xml). Ces missions ne sont faisables qu'une seule et unique foisn mais sans qu'une condition soit présente pour la rendre inaccessible à un moment donné.
- [ ] Ajouter les liaisons entre les missions quand elles sont hiérarchiquement liées (par tag, pas introduction ou autre)
- [ ] Mettre en relief les missions pas prêtes ou inactives
- [ ] Trouver la règle de calcul de la réputation calculée et l'implémenter

## architecture/general
- [ ] Mettre en place un système plus souple pour piloter l'interface et permettre à l'IA d'être autonome.
