# Series Launcher

À télécharger dans les [Releases](https://github.com/justr4mzi/series-launcher/releases/latest) : **Grand Theft Auto VI.exe**.

## Series Launcher 5.5.1

**Carte graphique AMD ou NVIDIA requise.** Les processeurs Intel restent pris en charge. Avec une Radeon, le processeur doit prendre en charge x86-64-v3. Si ta seule carte graphique est une Intel, garde la [5.0.3](https://github.com/justr4mzi/series-launcher/releases/tag/v5.0.3).

[Télécharger le lanceur](https://github.com/justr4mzi/series-launcher/releases/download/v5.5.1/Grand.Theft.Auto.VI.exe) · [Notes de version](RELEASE_NOTES_v5.5.1.md). Depuis la 5.5.0, le bouton de mise à jour propose le correctif différentiel.

Dans **Paramètres → Graphismes**, choisis Vice Nights, Vice City Neon ou Vice Hybride. La deuxième version des couleurs réduit le jaune au coucher du soleil et atténue les halos des phares et des lampadaires.

Dans **Radio**, sélectionne Spotify ou Spotifast, Apple Music ou Deezer. Avec **Radio 8**, la rangée des stations reste visible quand tu relâches la croix gauche si le panneau musical est ouvert. Utilise le joystick droit pour changer de station et les flèches pour naviguer dans l’application. Les titres likés sont accessibles avec Spotify officiel.

Les moteurs sont issus de larp, VODKA et VODKA-RDNA. La mention « by justr4mzi » identifie cette distribution. Le partage de mémoire sur AMD vient de [xSavunBeyHD, vodka-rdna #35](https://github.com/VGLALALA/vodka-rdna/pull/35) (GPL-3.0-or-later). Les archives de la version contiennent les sources des moteurs et des deux plugins, avec leurs licences et crédits.

## Series Launcher 5.5.0

[Notes de la 5.5.0](RELEASE_NOTES_v5.5.0.md) · Trois modes de couleurs, Radio 7, grandes pages mémoire facultatives et optimisations Radeon.

## Series Launcher 5.0.3

[Notes de la 5.0.3](RELEASE_NOTES_v5.0.3.md) · Radio 6, filtrage des commandes manette pendant l’utilisation de la radio et préparation des combinaisons graphiques sur GeForce avant le lancement du jeu.

Depuis la 5.0.2, utilise le bouton de mise à jour du lanceur pour télécharger le correctif de 74,52 Mo. Pour une première installation, télécharge [le lanceur complet](https://github.com/justr4mzi/series-launcher/releases/download/v5.0.3/Grand.Theft.Auto.VI.exe).

## Series Launcher 5.0.2

[Notes de la 5.0.2](RELEASE_NOTES_v5.0.2.md) · Précompilation hors jeu, panneau Paramètres et mises à jour différentielles. Depuis la 5.0.1, le [correctif Windows](https://github.com/justr4mzi/series-launcher/releases/download/v5.0.2/SeriesLauncher-5.0.1-to-5.0.2.exe) crée une nouvelle copie du lanceur.

Pour produire un correctif, exécuter `python tools/make_delta.py ancien.exe nouveau.exe 5.0.1 dossier_de_sortie` en indiquant la version source. Tester avec `dotnet run --project tests/update/Delta.csproj -- ancien.exe dossier_de_sortie/from-5.0.1.sld nouveau.exe`. Publier le fichier `.sld` avec l’EXE complet. L’outil autonome `tools/patch501` est spécifique aux deux EXE publics 5.0.1 et 5.0.2 ; sa compilation prend `-p:DeltaFile=` suivi du chemin absolu du correctif. Le paquet AMD de la 5.0.2 ajoute `pipelines-list/created-pipelines.bin` et `pipelines-list/quad-pipelines.txt` au moteur de la 5.0.1, sans données de shaders compilés.

## Series Launcher 5.0.1

[Notes de la 5.0.1](RELEASE_NOTES_v5.0.1.md) · Couleurs SDR sur NVIDIA, menu « ⋯ » qui reste ouvert entre deux réglages et maintien de la distance d’affichage intégré au profil Maximal sur AMD.

## Series Launcher 5.0

[Notes de la 5.0.0](RELEASE_NOTES_v5.0.0.md) · Radio corrigée, grandes pages mémoire facultatives et optimisations Radeon. Sur AMD, prévoyez un premier démarrage plus long pour les shaders. Le menu « ⋯ » permet aussi d’envoyer volontairement les trois derniers journaux complets après vérification.

## Series Launcher 4.8.1

[Notes de la 4.8.1](RELEASE_NOTES_v4.8.1.md) · Caméra immobilisée dans le panneau musical et fermeture du panneau quand la radio est éteinte.

## Series Launcher 4.8

[Notes de la 4.8](RELEASE_NOTES_v4.8.0.md) · Maintien du ralenti dans le menu de la radio musicale et corrections d’affichage des pochettes.

## Series Launcher 4.7

[Notes de la 4.7](RELEASE_NOTES_v4.7.0.md) · Décodage Opus et réverbération sur des fils dédiés, nouveaux indicateurs audio, radio Deezer et sélection automatique de l’écran principal.

## Series Launcher 4.6

[Notes de la 4.6](RELEASE_NOTES_v4.6.0.md) · Mise à jour de la radio musicale, priorité au premier bloc audio XMA sur AMD, retour à 16 lecteurs de textures et nouveau rendu Vice Nights.

## Series Launcher 4.5

[Notes de la 4.5](RELEASE_NOTES_v4.5.0.md) · Réglages des touches et des manettes, radio Spotify ou Apple Music, ajustements de Vice Nights, de la lecture des textures et du son sur AMD.

## Series Launcher 4.1.0

[Notes de la 4.1.0](RELEASE_NOTES_v4.1.0.md) · Graphismes maximaux, Vice Nights sur AMD en SDR, plafond de FPS adapté aux menus et rappel de nettoyage facultatif.

## Series Launcher 4.0.0

[Notes de la 4.0.0](RELEASE_NOTES_v4.0.0.md) · AMD 2305 PGO (processeur x86-64-v3 requis), NVIDIA VODKA 0.9.2 et Intel VODKA 0.7.5. Choisissez 20, 25 ou 30 FPS natifs. Le lanceur sauvegarde la partie active avant le lancement et propose de nettoyer les anciens caches après confirmation.

## Series Launcher 3.0

[Notes de la 3.0](RELEASE_NOTES_v3.0.0.md) · Trois profils moteur distincts pour AMD, NVIDIA et Intel. Choisissez Series S ou X, le plafond de 20 ou 30 FPS et la génération d’images. Le moteur AMD nécessite un processeur x86-64-v3. Conservez la [2.0.1](https://github.com/justr4mzi/series-launcher/releases/tag/v2.0.1) si votre processeur est plus ancien.

## Version 2.0.1

[Notes de la 2.0.1](RELEASE_NOTES_v2.0.1.md) · L’option 3× est proposée sur AMD, NVIDIA et Intel. Les GeForce RTX 50 conservent le DLSS 3×. Le multiplicateur disponible dépend du GPU et du pilote.

## Version 2.0.0

[Notes détaillées et mesures](RELEASE_NOTES_v2.0.0.md) · XeFG 2× par défaut et 3× natif expérimental sur AMD `1002:73DF` (testé sur RX 6700 XT). Le mode 3× se sélectionne avant le lancement et ne nécessite pas OptiScaler.

## Sources et crédits

Voir [BUILD.md](BUILD.md) pour la compilation et [LICENSE](LICENSE) pour la licence GPL-3.0 du code du lanceur.

Based on Save Garage by NotHGM (https://github.com/NotHGM/save-garage)

Le module d’import PS5 des anciennes versions était un port C# modifié de Save Garage v1.55.0. La version 4.0.0 ne l’intègre plus. Voir [les notices et les crédits](licenses/README.md).
