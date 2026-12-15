## Series Launcher 1.4.12 — mémoire, synchronisation et commandes

**Conservez votre cache.** Le premier démarrage sur Radeon peut prendre plus de temps : la nouvelle traduction des shaders de calcul change la clé du cache et du manifeste. Les 261 fichiers de remplacement et métadonnées AMD et les 182 fichiers NVIDIA sont identiques à ceux de la v1.4.11.

### Radeon

- Le moteur évite des recherches inutiles pendant les copies et réévalue la mémoire disponible si le budget graphique change pendant une même image. Il peut conserver davantage de textures lorsque la cible dépasse 12 Gio et que la mémoire système le permet.
- Si le disque manque de place, le cache DirectStorage reste lisible. Le moteur vérifie l’espace toutes les 30 secondes et reprend les écritures à partir de 10 Gio + 256 Mio libres, dans la limite configurée.
- La traduction des shaders de calcul conserve une indication pour le pilote AMD sous Windows quand toutes les voies partagent déjà la même valeur. Les captures hors 16:9 bénéficient aussi d’une correction de la taille des lignes.

- Les copies de textures nécessaires à FSR ont lieu avant les changements d’état des ressources. Le moteur attend aussi la fin du calcul de visibilité des fenêtres lointaines avant de lire son résultat, pour limiter les clignotements nocturnes.
- Sur certains modèles RX 7000 et 9000, le lanceur sélectionne automatiquement les traductions du jeu pour sept programmes de ray tracing associés à des blocages dans [LARP AMD 4.7.4](https://github.com/iceboerg00/larp-amd/releases/tag/amd-4.7.4). Ce changement reste à confirmer sur les cartes concernées.
- Le moteur récupère les emplacements temporaires inutilisés à la fermeture des threads, comptabilise les transferts encore en préparation et réutilise les tampons audio. Les vibrations reprennent après reconnexion et le déplacement de la carte s’arrête si le bouton est relâché hors de la fenêtre.

### GeForce

Le moteur Series passe à [VODKA 0.7.5](https://github.com/skuza-oss/vodka/releases/tag/v0.7.5). Il évite des copies lors de la lecture du cache de pipelines et récupère des tampons de transfert inutilisés sous pression mémoire. Les deux moteurs évitent de parcourir des plages mémoire trop petites pour les allocations de ray tracing et gèrent les géométries dépourvues de tampon d’indices.

Les deux moteurs libèrent les blocs décompressés à la fermeture des fichiers et réduisent les gros tampons temporaires après les pics de chargement. Sur GeForce, le moteur réutilise également les états graphiques identiques et regroupe les écritures voisines de l’index DirectStorage.

### Mesures locales du premier candidat

Ces mesures et les captures concernent uniquement le premier candidat (`a8f6865`). La révision suivante des deux moteurs n’a pas été mesurée en jeu.

Ryzen 5 5600, RX 6700 XT, profil Series S, 1080p natif, FSR 4.1.2 et XeFG 2×. Trois passages de 75 s par version, en ordre A–B–B–A–B–A, avec cinq rotations et deux copies initialement identiques du cache. Les FPS rendus viennent du moteur, les autres mesures de cadence de PresentMon, hors images abandonnées.

| Mesure | 1.4.11 | 1.4.12 initiale |
|---|---:|---:|
| FPS rendus | 24,33 | 24,73 |
| FPS affichés | 48,65 | 49,45 |
| 1 % low affiché | 25,60 | 25,69 |
| 0,1 % low affiché | 20,60 | 17,06 |
| 99e percentile | 34,90 ms | 34,86 ms |
| Plus long intervalle | 69,44 ms | 98,41 ms |
| Intervalles > 50 ms / images abandonnées | 2 / 0 | 6 / 1 |
| Entrée dans le monde | 66,55 s | 66,59 s |
| Pic de VRAM | 8 842 Mo | 8 731 Mo |

Le gain moyen affiché est de 1,66 % sur ce scénario. Les six intervalles supérieurs à 50 ms sur la 1.4.12 se concentrent sur un seul passage autour d’un changement de mode de présentation. La cause reste incertaine. Les six paires de captures de jour ne montrent pas de différence visuelle notable. Elles ne permettent pas de vérifier les fenêtres de nuit. Aucune mesure de performances sur GeForce.
