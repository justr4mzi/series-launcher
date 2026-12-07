# Series Launcher — v1.0.0

La version publique repart à **1.0.0**. Télécharge **Grand Theft Auto VI.exe** et place-le où tu veux, par exemple sur le Bureau. Le lanceur autonome Windows x64 inclut le Trailer 1, l’habillage et les moteurs AMD et NVIDIA. Il utilise un dossier de jeu choisi localement : aucun fichier du jeu ni aucune sauvegarde n’est fourni.

## Interface et démarrage

- **Réduire** et **Fermer** sont en haut à droite. L’icône du VI seul est générée depuis le PNG transparent en dix tailles, jusqu’à 256 × 256, pour le Bureau, la barre des tâches et les fenêtres du lanceur et du jeu.
- À la première ouverture, le raccourci **Grand Theft Auto 6 (GTA 6)** est automatiquement ajouté au menu Démarrer du compte Windows.
- Le Trailer 1 est centré et recadré à ses proportions. Le son reste réglable et son état est mémorisé. Le trailer s’arrête dès **Jouer**.
- **Jouer** affiche une barre animée pendant la préparation, puis les compteurs réels lorsque le moteur fournit une file de pipelines. Une fois la fenêtre du jeu ouverte, elle prend le relais pour le chargement et le lanceur se ferme.
- Les modes de commandes manuels sont mémorisés. Le mode **Automatique** tient compte de la dernière famille de périphérique utilisée et des manettes connectées au démarrage. L’engrenage ouvre les réglages de la souris.

## Moteurs et sauvegardes

- Profil Series S à 30 FPS moteur, rendu interne 1920 × 1080, sorties 1080p, 1440p ou 4K. Plein écran au départ, F11 pour le mode fenêtré et F8 pour l’affichage FPS.
- XeFG 2× par défaut ; FSR sur AMD, DLSS sur NVIDIA indépendamment de XeFG. Vérification du shader heap NVIDIA et demande UAC uniquement si l’application de la valeur recommandée l’exige. Gamma 17 et flou de mouvement désactivé.
- Import de sauvegardes Xbox LARP depuis un ZIP ou un dossier, avec validation et sauvegarde de la copie remplacée. Les réglages, sauvegardes et caches restent dans le profil Windows.

## Mises à jour

- À chaque démarrage, une version stable plus récente sur GitHub déclenche une invitation **Installer** ou **Plus tard**. Le téléchargement affiche sa progression, vérifie le fichier, remplace le lanceur en place et le rouvre.
- Pour une installation sur le disque du profil Windows, tous les fichiers temporaires restent dans les données locales du lanceur. La copie de secours temporaire est supprimée après la réouverture réussie de la fenêtre.
- Si tu avais déjà installé **1.2.0** ou **1.2.1**, remplace une seule fois l’EXE manuellement par cette version : le numéro a été remis à zéro. Les réglages et sauvegardes sont repris automatiquement.
