# Series Launcher v1.2.0

## Lanceur Windows x64

- Nouveau lanceur WPF autonome .NET 8, distribué en un seul EXE Windows x64.
- Interface sombre avec accent rose/violet discret, centrée sur l’écran principal.
- Logo de lancement en grand et icône VI colorée sans texte blanc dans les petits formats Windows. Le moteur s’affiche sous le nom `Grand Theft Auto 6`.
- Trailer 1 local, sans carton ESRB, limité à la séquence prévue et avec volume réduit.
- Une seule commande sonore avec mémorisation de l’état muet entre les relances et les mises à jour.
- **Jouer** centré sous le logo, **Réduire** et **Fermer** dans le coin supérieur gauche, commande sonore à droite avec pictogramme centré.
- Arrêt du trailer dès **Jouer** et fermeture automatique du lanceur à l’ouverture de la fenêtre du jeu.

## Moteurs inclus

- Moteur AMD basé sur `15c6efc` avec les correctifs déjà préparés, sans AMD 4.6 ni nouvelles PR expérimentales.
- AMD : reprises XeFG #2422, XeSS 3.0.2, AMD Fix 4.5.1 et #2673 ; gestion des ressources avant le HUD, vecteurs/profondeur de l’image soumise, XeLL et repli pré-HUD. Compilation asynchrone, conservation des chargements monde et collecte DRED.
- Moteur NVIDIA basé sur LARP v1.2.4 Windows NVIDIA.
- Archives de moteurs séparées et déployées dans le profil local du lanceur.
- Licences, DLL redistribuables et sources de reconstruction correspondantes incluses dans les archives moteur.
- Aucun fichier du jeu original n’est inclus : le dossier du jeu est sélectionné localement par l’utilisateur.

## Rendu et performances

- Profil Series S permanent.
- Rendu moteur plafonné à 30 FPS. XeFG interpole les images affichées ; il ne rend pas la simulation plus rapide.
- Rendu interne exact en 1920 × 1080.
- Sorties 1920 × 1080, 2560 × 1440 et 3840 × 2160.
- Plein écran sans bordure au départ, avec F11 pour basculer.
- XeFG 2× activé par défaut sur AMD et NVIDIA.
- AMD : FSR 4.1.2 ; XeFG utilise XeLL sans Reflex ni Anti-Lag 2.
- AMD sans XeFG : Anti-Lag 2 activé.
- NVIDIA : bibliothèque DLSS Super Resolution 310.9.16.0 ; DLSS reste actif sans XeFG. Reflex est désactivé avec XeFG.
- Gamma 17 et flou de mouvement désactivé par défaut.
- Intro restaurée et compteur de pipelines limité à la préparation initiale et au chargement. Compteur FPS masqué au démarrage, accessible par F8.
- F10, trainers et Menyoo désactivés dans le lancement du moteur.

## NVIDIA

- Détection de la mémoire vidéo dédiée de la carte NVIDIA sélectionnée.
- Vérification automatique du shader heap du profil NVIDIA au démarrage.
- Recommandation appliquée automatiquement avec élévation UAC si nécessaire : 1024 MiB pour 8 à moins de 12 Go de VRAM, 2048 MiB à partir de 12 Go.
- Si la valeur recommandée est déjà présente, aucune modification n’est effectuée.
- Les profils NVIDIA partagés ou prédéfinis ne sont pas écrasés.
- Ce réglage concerne le shader heap du pilote ; il est distinct du budget de streaming des textures.

## Contrôles

- **Automatique** sélectionné par défaut ; choix explicites **Clavier-souris**, **Manette Xbox** et **Manette PlayStation**. En Automatique, les icônes sont choisies au démarrage.
- Sensibilité souris par défaut à 0,50.
- Lien **Souris** pour la sensibilité, le multiplicateur en visée, l’inversion verticale, l’inversion de la molette et le retour aux valeurs par défaut. Les réglages s’enregistrent via **Enregistrer** ou **Jouer**.
- Adaptation AZERTY locale AMD.
- Vibrations Xbox AMD limitées à 75 %.
- Comportement DualSense conservé.
- F11 remplace Alt+Entrée sur les deux moteurs ; Alt+F4 demande l’arrêt du moteur au lieu de simplement fermer sa fenêtre. Fonctionnement de la pause conservé.

## Sauvegardes et données locales

- Import de sauvegarde Xbox LARP depuis un ZIP ou un dossier.
- Validation avant installation, source conservée intacte.
- Sauvegarde remplacée conservée en copie de secours.
- Réglages, sauvegardes et caches séparés du dossier de l’EXE dans le profil local Windows.
- Menu **⋯** sombre pour ouvrir les dossiers cache et sauvegardes ou changer le dossier du jeu.
- Si le dossier du jeu manque, le lanceur affiche un message et un bouton de sélection.
- Message de préparation du premier lancement pour expliquer le temps de construction des shaders et caches.

## Mise à jour

- Vérification de la dernière release stable GitHub au démarrage.
- Bouton `Installer` affiché uniquement lorsqu’une version plus récente est disponible.
- Téléchargement avec contrôle de taille, SHA-256 GitHub et numéro de version PE.
- Remplacement après fermeture du processus courant, avec conservation de l’ancien EXE en `.previous`.
- Relance automatique du lanceur après l’installation.
- Conservation des réglages, sauvegardes, caches et médias locaux.
- Fonctionnement hors ligne conservé lorsque GitHub est indisponible.
- EXE de mise à jour hors ligne conservé ; le raccourci Bureau reste compatible avec l’ajout comme jeu non-Steam.

## Limites connues

- DLSS seul, DLSS + XeFG et la modification réelle du shader heap restent à vérifier sur GeForce. Les sorties physiques 1440p et 4K n’ont pas été testées.
- La validation complète du parcours de jeu, du HUD, du radar, des déplacements et de la pause nécessite un essai sur le matériel concerné.
- L’élévation UAC NVIDIA est nécessaire uniquement lorsque le profil doit être créé ou modifié.
