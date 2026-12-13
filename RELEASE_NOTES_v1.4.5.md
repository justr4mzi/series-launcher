## AMD : chargement des textures et rendu des ombres

Cette version intègre des correctifs de [LARP AMD 4.7.2 d’iceboerg00](https://github.com/iceboerg00/larp-amd/releases/tag/amd-4.7.2) et de [LarpCity](https://github.com/larpcity/larp/tree/4be145aa9e9d46584297523860a56adea0e145de) dans le moteur AMD personnalisé de Series Launcher.

- **Textures et chargement** : le GPU prépare les textures compressées compatibles. Le moteur réutilise les blocs déjà décompressés en fonction de la RAM disponible et reprend les lectures interrompues par une erreur Windows temporaire.
- **Processeur** : DirectStorage utilise jusqu’à quatre workers par défaut. Sur les processeurs disposant d’au moins douze threads logiques, le moteur limite le nombre de tâches de rendu prioritaires pour laisser du temps à l’audio.
- **Ombres** : correction du comptage des zones éclairées par le soleil et du filtrage des ombres locales. Les shaders compatibles utilisent le calcul 16 bits natif quand la carte le prend en charge.
- **Rendu** : le moteur réutilise les vues de mémoire valides pendant une même liste de commandes et évite de parcourir les emplacements inutilisés.
- **Stabilité** : meilleur suivi des ressources entre files GPU, contrôle de la place disponible avant de reconstruire les structures de ray tracing et nouvel essai avec le shader traduit d’origine si le pilote refuse un shader de remplacement.

**Au premier lancement sur AMD**, certains pipelines peuvent être recompilés. Laissez le chargement se terminer. Vous pouvez conserver votre cache et vos réglages.

### Mesure en jeu sur RX 6700 XT

Ryzen 5 5600, profil Series S, 1080p natif, limite à 30 FPS, sans génération d’images. Deux passages à cache chaud, avec la même copie de sauvegarde et les mêmes mouvements de caméra. Mesure PresentMon de 75 secondes après chargement.

| Indicateur | v1.4.4 | v1.4.5 |
|---|---:|---:|
| FPS moyens | 23,92 | 25,64 |
| 1 % low | 17,14 | 20,58 |
| Temps entre images au 99ᵉ percentile | 50,69 ms | 46,94 ms |
| Intervalles de plus de 50 ms | 29 | 4 |

Le 1 % low est calculé à partir de la durée moyenne des 1 % d’images les plus lentes. Ces résultats décrivent ce parcours sur une seule configuration. Les performances varient avec la scène, le matériel et l’état du cache.

Le détail des adaptations est disponible dans `docs/kbm-port.md` après application du patch de l’archive `larp-amd-sources.zip`.
