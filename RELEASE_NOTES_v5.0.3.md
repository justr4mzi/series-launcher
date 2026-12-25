# Series Launcher 5.0.3

## Installation

- **Depuis la 5.0.2** : utilise le bouton de mise à jour. Le lanceur applique automatiquement le correctif de 74,52 Mo et vérifie le résultat. Si le correctif ne convient pas, il télécharge la version complète.
- **Première installation ou version antérieure** : télécharge [Grand.Theft.Auto.VI.exe](https://github.com/justr4mzi/series-launcher/releases/download/v5.0.3/Grand.Theft.Auto.VI.exe) (653,94 Mo). Le fichier `.sld` est destiné au lanceur.

## Radio et manette

Radio 6 est disponible pour Spotify, Apple Music et Deezer sur AMD, NVIDIA et Intel. Pendant l’utilisation du panneau radio, le moteur filtre les commandes réservées au panneau pour éviter notamment que les flèches ouvrent le téléphone. Les réglages personnels et les données de la radio sont conservés.

## Préparation sur GeForce

Avant le lancement, le moteur NVIDIA utilise un catalogue de 91 165 combinaisons graphiques pour préparer celles qui sont disponibles sur le PC. Le premier passage peut prendre plusieurs minutes. Prévois 20 Gio libres sur le disque du cache.

Pour lancer la préparation séparément, ouvre **Paramètres → Shaders et mémoire → Précompiler les shaders et pipelines**. Les shaders distribués restent inchangés. Certaines combinaisons pourront encore être compilées en jeu.

## Validation

Les contrôles hors jeu couvrent les trois profils GPU, les six migrations radio, les commandes du panneau, la lecture du catalogue et la reconstruction depuis la 5.0.2. Le gain sur GeForce et le comportement de Steam Link restent à confirmer en jeu. Quatre tests historiques restent en échec : trois comparaisons aux références VODKA 0.7.2 et un test NVIDIA de conservation des indicateurs du processeur.

**SHA-256 du lanceur** : `ea27672daeb9a21168efe487ee3afcb8075fd688ad5c80b614a153286bacac8c`
