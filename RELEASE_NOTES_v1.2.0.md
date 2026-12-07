# Series Launcher v1.2.0

## Lanceur Windows x64

- Nouveau lanceur WPF autonome .NET 8, distribué en un seul EXE Windows x64.
- Interface sombre avec accent rose/violet discret, centrée sur l’écran principal.
- Affichage du logo VI, de l’icône Windows et du titre `Grand Theft Auto 6`.
- Trailer 1 local, sans carton ESRB, limité à la séquence prévue et avec volume réduit.
- Une seule commande sonore avec mémorisation de l’état muet entre les relances et les mises à jour.
- Boutons Jouer, Réduire et Fermer ; Alt+F4 ferme réellement le lanceur.
- Fermeture automatique du lanceur à l’ouverture de la fenêtre du jeu.

## Moteurs inclus

- Moteur AMD basé sur la version LARP AMD préparée précédemment, sans les changements AMD 4.6 différés.
- Moteur NVIDIA basé sur LARP v1.2.4 Windows NVIDIA.
- Archives de moteurs séparées et déployées dans le profil local du lanceur.
- Licences, DLL redistribuables et sources de reconstruction correspondantes incluses dans les archives moteur.
- Aucun fichier du jeu original n’est inclus : le dossier du jeu est sélectionné localement par l’utilisateur.

## Rendu et performances

- Profil Series S permanent.
- Simulation plafonnée à 30 FPS.
- Rendu interne exact en 1920 × 1080.
- Sorties 1920 × 1080, 2560 × 1440 et 3840 × 2160.
- Plein écran sans bordure au départ, avec F11 pour basculer.
- XeFG 2× activé par défaut sur AMD et NVIDIA.
- AMD : FSR ; XeFG utilise XeLL sans Reflex ni Anti-Lag 2.
- AMD sans XeFG : Anti-Lag 2 activé.
- NVIDIA : DLSS indépendant de XeFG ; Reflex désactivé lorsque XeFG est actif.
- Gamma 17 et flou de mouvement désactivé par défaut.
- Compteur de pipelines limité à la préparation initiale et au chargement ; affichage FPS accessible par F8.
- F10, trainers et Menyoo désactivés dans le lancement du moteur.

## NVIDIA

- Détection de la mémoire vidéo dédiée de la carte NVIDIA sélectionnée.
- Vérification automatique du shader heap du profil NVIDIA au démarrage.
- Recommandation appliquée automatiquement avec élévation UAC si nécessaire : 1024 MiB pour 8 à moins de 12 Go de VRAM, 2048 MiB à partir de 12 Go.
- Si la valeur recommandée est déjà présente, aucune modification n’est effectuée.
- Les profils NVIDIA partagés ou prédéfinis ne sont pas écrasés.
- Ce réglage concerne le shader heap du pilote ; il est distinct du budget de streaming des textures.

## Contrôles

- Détection et choix Automatique, clavier-souris, Xbox ou PlayStation avec les prompts correspondants.
- Sensibilité souris par défaut à 0,50.
- Sensibilité de visée, inversions et réglages persistants via le bouton discret à côté de Clavier-souris.
- Adaptation AZERTY locale AMD.
- Vibrations Xbox AMD limitées à 75 %.
- Comportement DualSense conservé.
- F11 remplace Alt+Entrée pour le mode d’affichage.

## Sauvegardes et données locales

- Import de sauvegarde Xbox LARP depuis un ZIP ou un dossier.
- Validation avant installation, source conservée intacte.
- Sauvegarde remplacée conservée en copie de secours.
- Réglages, sauvegardes et caches séparés du dossier de l’EXE dans le profil local Windows.
- Accès discret aux dossiers cache et sauvegardes.
- Message de préparation du premier lancement pour expliquer le temps de construction des shaders et caches.

## Mise à jour

- Vérification de la dernière release stable GitHub au démarrage.
- Bouton `Installer` affiché uniquement lorsqu’une version plus récente est disponible.
- Téléchargement avec contrôle de taille, SHA-256 GitHub et numéro de version PE.
- Remplacement après fermeture du processus courant, avec conservation de l’ancien EXE en `.previous`.
- Relance automatique du lanceur après l’installation.
- Conservation des réglages, sauvegardes, caches et médias locaux.
- Fonctionnement hors ligne conservé lorsque GitHub est indisponible.

## Limites connues

- Le fonctionnement DLSS + XeFG et les sorties physiques 1440p/4K n’ont pas été validés sur une carte GeForce disponible dans l’environnement de préparation.
- La validation complète du parcours de jeu, du HUD, du radar, des déplacements et de la pause nécessite un essai sur le matériel concerné.
- L’élévation UAC NVIDIA est nécessaire uniquement lorsque le profil doit être créé ou modifié.
