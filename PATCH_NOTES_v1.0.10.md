# Notes de version — v1.0.10

## Moteurs Windows AMD et NVIDIA

- Mise à jour vers [LarpCity 1.3.0](https://github.com/larpcity/larp/releases/tag/v1.3.0), à partir des sources officielles séparées pour Windows AMD (`5abf5e3`) et Windows NVIDIA (`f2d29fe`). L’EXE autonome embarque les deux moteurs, leurs shaders et leurs bibliothèques.
- La version 1.3.0 apporte un cache de shaders plus sélectif, des corrections de stabilité du rendu, des lectures d’archives plus rapides et une correction du scintillement de la génération d’images DLSS via Streamline. Sur les cartes AMD avec un budget inférieur à 10 Go, elle peut aussi réduire l’utilisation de mémoire vidéo.
- Sur AMD, la rétention des objets de synchronisation GPU est incluse dans la 1.3.0. Les correctifs du lanceur pour l’ordre des copies et des tuiles de géométrie, l’attente quand le périphérique est perdu, ainsi que les traces dans `logs\play.log` sont repris.
- Le premier lancement depuis la v1.0.9 peut retraduire les shaders et reconstruire une partie des pipelines. Le dossier de cache reste en place.

## Fonctionnalités conservées

- Même menu du lanceur, mêmes profils et raccourcis clavier/manette, même détection automatique. Les réglages du lanceur, le fichier de commandes et les réglages du jeu continuent d’utiliser les emplacements habituels.
- Même plafond de base à 30 FPS, sélection d’écran, modes de résolution et de fenêtre, sensibilité et inversion de la souris. Intel XeSS Frame Generation (XeFG) et XeLL restent embarqués pour AMD et NVIDIA compatibles. Le DLSS et les modes 2×/3× des RTX 50 restent disponibles comme auparavant.
- Menyoo DX12 reste optionnel dans « ⋯ ». L’installateur qBittorrent embarqué, ses réglages et l’identité de reprise du téléchargement sont repris de la v1.0.9.

## Deux sauvegardes, uniquement sur demande

- Si tu joues déjà, ta sauvegarde actuelle reste la première, au même emplacement. Si tu débutes, tu joues directement comme avant. Aucune deuxième sauvegarde ni invite n’est créée automatiquement.
- Dans **⋯ → Gérer les sauvegardes…**, donne un nom à la deuxième, puis choisis **Créer une nouvelle partie** ou **Importer dans la 2e…** (ZIP ou dossier). Les deux noms peuvent être modifiés dans ce menu.
- Ferme le jeu pour changer d’emplacement, puis clique sur **Utiliser** à côté de la sauvegarde voulue. L’emplacement sélectionné est mémorisé. Les deux parties partagent les mêmes touches, réglages et caches.

## Vérification

Compilation, tests ciblés et contenu de l’EXE vérifiés sans lancer le jeu. La fluidité et la stabilité en jeu restent à confirmer sur les cartes concernées.
