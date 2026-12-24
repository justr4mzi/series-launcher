# Series Launcher 5.0.2

## Depuis la 5.0.1 : correctif de 12,27 Mo

1. Télécharge [SeriesLauncher-5.0.1-to-5.0.2.exe](https://github.com/justr4mzi/series-launcher/releases/download/v5.0.2/SeriesLauncher-5.0.1-to-5.0.2.exe).
2. Glisse **l’EXE original du lanceur 5.0.1** sur le correctif et confirme. Utilise le fichier lui-même, pas un raccourci.
3. Ouvre `Series Launcher 5.0.2\Grand Theft Auto VI.exe` à côté de l’ancien fichier. Le correctif conserve l’original et vérifie le SHA-256 du résultat.

Pour une première installation, une autre version ou un fichier modifié, utilise [le lanceur complet](https://github.com/justr4mzi/series-launcher/releases/download/v5.0.2/Grand.Theft.Auto.VI.exe) (652,77 Mo). Le bouton de mise à jour de la 5.0.1 télécharge encore ce fichier complet. À partir de la 5.0.2, le lanceur sélectionne le correctif `.sld` correspondant lorsqu’il est disponible et revient au téléchargement complet si la reconstruction échoue.

## Shaders et pipelines

Au premier lancement avec cette version, la préparation commence avant l’ouverture du jeu. Prévois plusieurs minutes et 20 Gio libres sur le disque du cache. Les profils et caches de la 5.0.1 sont réutilisés. Tu peux aussi choisir **Paramètres → Shaders et mémoire → Précompiler les shaders et pipelines** sans démarrer le jeu.

Sur AMD, le catalogue contient **93 847 descriptions distinctes** et 599 références de variantes. Les shaders sont lus dans les fichiers locaux du jeu. Sur une RX 6700 XT, le test hors jeu a donné 107 571 résultats de pipelines réutilisables, variantes comprises, et 25 706 shaders préparés sur 25 904. Le moteur a écarté 12 pipelines et ignoré 198 shaders. Des combinaisons supplémentaires peuvent encore apparaître en jeu.

NVIDIA et Intel utilisent la préparation hors jeu de leur propre moteur. Le nombre de pipelines AMD ne s’applique pas à ces cartes.

## Paramètres

Le bouton **Paramètres** remplace les trois points. Les six rubriques regroupent les graphismes, les shaders et la mémoire, les mods et la radio, les contenus possédés, les sauvegardes et les dossiers. Les réglages s’enregistrent sans fermer le panneau.
