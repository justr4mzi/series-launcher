# Series Launcher 5.5.0

Pour une première installation, télécharge **Grand.Theft.Auto.VI.exe**. Depuis la 5.0.3, utilise le bouton de mise à jour. Le lanceur conserve tes réglages, tes sauvegardes et tes caches.

**Compatibilité :** cette version requiert une carte graphique AMD ou NVIDIA. Les processeurs Intel restent compatibles selon leur jeu d’instructions. Pour une carte graphique Intel seule, conserve la [5.0.3](https://github.com/justr4mzi/series-launcher/releases/tag/v5.0.3).

## Couleurs

Dans **Paramètres → Graphismes**, choisis **Vice Nights** pour les nuits violettes, **Vice City Neon** pour des couleurs éclatantes ou **Vice Hybride** pour passer du néon le jour au violet la nuit. Décoche ton choix pour revenir aux couleurs d’origine. Ces modes fonctionnent avec AMD et NVIDIA.

La radio et les couleurs utilisent VISE 0.9.5, téléchargé à la première utilisation. Si le téléchargement échoue pour les couleurs seules, le jeu peut démarrer avec ses couleurs d’origine. VI Emotes garde son propre chargeur : il suspend les couleurs et reste incompatible avec la radio.

## Radio 7

Dans le nouvel onglet **Radio**, sélectionne Spotify ou Spotifast, Apple Music, Deezer ou Pas de radio. Si l’appli manque, ton choix reste enregistré. Installe-la et connecte-toi avant de jouer. En voiture, appuie sur la croix gauche de la manette. **Titres likés** est disponible avec Spotify officiel. Les réglages et données personnelles de la radio sont conservés.

## Mémoire et affichage

Les Radeon utilisent automatiquement les optimisations de shaders et le partage de mémoire AMD. Le réglage expérimental a été retiré. Sur les PC équipés d’au moins 32 Go de RAM, le lanceur propose une fois les grandes pages mémoire. L’autorisation s’applique à tous les programmes de ton compte Windows. Tu peux revenir sur ce choix dans **Paramètres → Shaders et mémoire**. En cas de redémarrage nécessaire, enregistre ton travail avant de choisir **Redémarrer maintenant**.

Les compteurs, le panneau F8 et le titre avec les FPS portent la mention « by justr4mzi ». Les moteurs restent basés sur larp, VODKA et VODKA-RDNA. Merci à [xSavunBeyHD pour le correctif mémoire AMD, PR 35](https://github.com/VGLALALA/vodka-rdna/pull/35) (GPL-3.0-or-later). Les sources, licences et crédits sont fournis dans les archives jointes, dont `ambiance-vice-city-sources.zip` et `spotify-radio-sources.zip`.

## Validation

Les vérifications sont réalisées hors jeu. Le rendu des couleurs, les commandes en voiture et les gains de performances sur chaque carte restent à confirmer en jeu.

La suite AMD a réussi ses 2 330 tests exécutés. Sur NVIDIA, 4 663 tests ont réussi. La suite complète reproduit les trois écarts de la 5.0.3 : estimation mémoire du conseiller, comparaison du cache à VODKA 0.7.2 et conservation des indicateurs du processeur. La lecture du catalogue graphique et les dix tests des commandes manette sur les deux moteurs ont réussi.
