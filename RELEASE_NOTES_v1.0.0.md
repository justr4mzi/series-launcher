# Grand Theft Auto VI — v1.0.0

## Installation rapide

1. Télécharge **Grand Theft Auto VI.exe** depuis cette release.
2. Place l’EXE où tu veux, par exemple sur le Bureau.
3. Ouvre-le et sélectionne le dossier local du jeu lorsqu’il est demandé.
4. Appuie sur **Jouer**.

Le fichier est autonome : il n’y a pas d’installation classique, pas de service en arrière-plan et pas besoin de droits administrateur pour le lanceur. Aucun fichier du jeu, aucune sauvegarde et aucune donnée personnelle de l’ordinateur de construction ne sont inclus dans la release.

Au premier démarrage, le lanceur crée automatiquement le raccourci **Grand Theft Auto 6 (GTA 6)** dans le menu Démarrer du compte Windows. Tu peux aussi ajouter l’EXE à Steam comme jeu non-Steam.

## Interface du lanceur

- Interface sombre avec accents rose/violet, centrée sur l’écran principal.
- Grand logo de lancement et bouton **Jouer** centré sous le logo.
- **Réduire** et **Fermer** en haut à droite.
- Trailer 1 local, sans écran ESRB, centré et recadré en conservant ses proportions, avec un volume réduit.
- Le trailer s’arrête immédiatement quand **Jouer** est utilisé.
- Une seule commande sonore avec pictogramme centré ; l’état muet est conservé entre les relances et les mises à jour.
- Le lanceur se ferme automatiquement lorsque la fenêtre du jeu s’ouvre.
- Une barre de progression est affichée pendant la préparation. Elle est animée lorsque le moteur ne fournit pas encore de total, puis affiche les compteurs réels de préparation des pipelines quand ils sont disponibles.
- Le bouton de mise à jour devient visible dès qu’une nouvelle release stable est détectée. Une fenêtre propose clairement **Installer** ou **Plus tard** à chaque démarrage concerné.

## Icône Windows

- Icône basée sur le PNG transparent fourni pour le VI coloré seul.
- Fond transparent et proportions conservés.
- ICO multitailles avec variantes 16, 20, 24, 32, 40, 48, 64, 96, 128 et 256 px.
- Utilisée par l’EXE, le Bureau, la barre des tâches, l’aperçu au survol, le raccourci du menu Démarrer et la fenêtre du jeu.
- L’Explorateur Windows est averti après une mise à jour afin de rafraîchir l’icône du fichier remplacé.

## Détection du matériel et affichage

- Détection des cartes AMD Radeon et NVIDIA GeForce présentes.
- Sélection automatique d’une carte compatible, avec reprise du choix enregistré si cette carte est toujours détectée.
- Sélection de l’écran avec son modèle lorsqu’il est fourni par Windows.
- Sorties disponibles : 1920 × 1080, 2560 × 1440 et 3840 × 2160.
- Mode plein écran sans bordure au lancement.
- **F11** remplace Alt+Entrée pour basculer le mode d’affichage.
- **Alt+F4** demande l’arrêt du moteur et quitte le jeu ; la pause habituelle est conservée.
- Le moteur est affiché sous le nom **Grand Theft Auto 6** dans le Gestionnaire des tâches.

## Moteur et rendu

- Profil Series S permanent.
- Rendu moteur plafonné à 30 FPS. La génération d’images peut augmenter le nombre d’images affichées sans accélérer la simulation.
- Mise à l’échelle : en sortie 1080p, FSR et DLSS utilisent Ultra Qualité ; en sortie 1440p ou 4K, le rendu interne est fixé à 1080p avant reconstruction vers la sortie choisie.
- XeFG 2× activé par défaut sur AMD et NVIDIA.
- AMD : moteur LARP 1.2.4 avec les correctifs locaux RDNA 2 et shader, FSR 4.1.2 et XeLL. Le diagnostic DirectX DRED est actif pour enrichir les journaux en cas de crash GPU.
- AMD sans XeFG : Anti-Lag 2 activé.
- NVIDIA : moteur LARP 1.2.6-rc.1 avec le port XeFG et DLSS Super Resolution 310.9.16.0, utilisable indépendamment de XeFG.
- NVIDIA avec XeFG : Reflex désactivé pour éviter un conflit de synchronisation.
- Intro restaurée.
- Préparation et chargement des pipelines suivis par la barre du lanceur lorsque les compteurs sont disponibles.
- Compteur FPS masqué au démarrage et accessible par **F8**.
- **F10**, les trainers et Menyoo ne sont pas activés par le lancement du moteur.
- Gamma réglé à 17.
- Flou de mouvement désactivé.
- Aucun changement automatique supplémentaire de l’image n’est appliqué.

## Réglages NVIDIA

- Détection de la VRAM dédiée de la carte NVIDIA choisie.
- Vérification automatique du shader heap NVIDIA au démarrage.
- Recommandation appliquée uniquement si nécessaire : 1024 Mio entre 8 et moins de 12 Go de VRAM, 2048 Mio à partir de 12 Go.
- Une élévation UAC est demandée uniquement lorsque Windows doit créer ou modifier la valeur du profil.
- Les profils NVIDIA partagés ou prédéfinis ne sont pas écrasés.
- Le shader heap est distinct du budget de streaming des textures.

## Clavier, souris et manettes

- **Automatique** sélectionné par défaut.
- Choix manuel conservé pour **Clavier-souris**, **Manette Xbox** ou **Manette PlayStation**.
- En mode automatique, la dernière famille de périphérique utilisée est mémorisée et les manettes détectées au démarrage sont prises en compte.
- Les pictogrammes sont choisis au démarrage du jeu.
- Le choix **Commandes** est enregistré immédiatement. Les réglages de la souris sont sauvegardés avec **Enregistrer** ou **Jouer**.
- Sensibilité souris par défaut : **0,50**.
- Réglages souris disponibles : sensibilité, multiplicateur en visée, inversion verticale, inversion de la molette et retour aux valeurs par défaut.
- Engrenage discret placé à côté de **Commandes** pour ouvrir les options souris.
- Adaptation AZERTY locale sur le moteur AMD.
- Vibrations Xbox AMD limitées à 75 %.
- Vibrations XInput suspendues pendant les attentes de pipelines sur AMD et NVIDIA, puis rétablies en jeu.
- Comportement des gâchettes et vibrations DualSense conservé.

## Sauvegardes et données locales

- Import d’une sauvegarde Xbox compatible depuis un ZIP ou un dossier, lorsque le jeu est fermé.
- Validation de la structure avant installation.
- La source importée reste intacte.
- La sauvegarde remplacée est conservée en copie de secours.
- Réglages, sauvegardes, caches et moteurs extraits sont séparés du dossier de l’EXE dans le profil local Windows.
- Le menu **⋯** ouvre les dossiers du cache, des sauvegardes et des logs, permet d’exporter le pack AMD/NVIDIA et de changer le dossier du jeu.
- L’ouverture du dossier des logs copie le dernier `crashes.log` lorsqu’il existe, après masquage des chemins connus et du nom du PC.
- Si le dossier du jeu est absent ou invalide, le lanceur affiche un message et le sélecteur correspondant.
- Le premier lancement indique que la préparation des shaders et des caches peut durer plusieurs minutes.

## Mise à jour depuis GitHub

- Vérification de la dernière release stable à chaque démarrage, avec fonctionnement hors ligne si GitHub est indisponible.
- Offre visible **Mise à jour disponible** avec choix **Installer** ou **Plus tard**.
- Téléchargement et copie de secours dans le dossier local du lanceur. Pour un EXE sur le même disque que le profil Windows, tous les fichiers temporaires restent dans ce dossier.
- Barre de progression du téléchargement.
- Vérification de la taille annoncée par GitHub, de l’empreinte SHA-256 fournie par GitHub et de la version PE du fichier.
- Fermeture contrôlée du lanceur avant remplacement.
- Remplacement atomique lorsque le système de fichiers le permet.
- Copie de secours de l’ancien EXE conservée pendant la relance.
- Relance automatique sur le même emplacement.
- Après l’affichage réussi de la nouvelle fenêtre, le téléchargement temporaire et la copie de secours sont supprimés.
- Si la nouvelle version ne se relance pas, la copie de secours reste disponible.
- Les réglages, sauvegardes et caches sont conservés pendant la mise à jour.
- Pour une mise à jour hors ligne, lance l’EXE de la nouvelle version avec `--update`. Le lanceur retrouve l’installation précédente ou te demande de la sélectionner.

### Passage depuis une ancienne release

Cette révision conserve le numéro **1.0.0**. Si tu as déjà le précédent EXE v1.0.0 ou une ancienne version 1.2.x, ferme le lanceur puis remplace l’EXE manuellement par celui de cette release. Les réglages, sauvegardes et caches sont repris depuis le profil local.

## Contenu de la release

- Un seul EXE Windows x64 autonome.
- Les moteurs AMD et NVIDIA intégrés dans l’EXE.
- Trailer, logo, poster et icône intégrés dans l’EXE.
- Archives moteur séparées à l’intérieur du bundle, avec les bibliothèques nécessaires, les licences et les sources de reconstruction correspondantes.
- Pack AMD/NVIDIA intégré : shaders de remplacement et descriptions de pipelines. Chaque PC compile les pipelines pour son GPU et son pilote.
- Aucun fichier du jeu original, aucune sauvegarde et aucune donnée personnelle inclus.

## Vérifications effectuées

- Compilation Release Windows x64 réussie sans erreur ni avertissement pour le lanceur.
- EXE autonome vérifié comme binaire Windows x64.
- Version du fichier vérifiée en 1.0.0.
- Ressources intégrées vérifiées : icône, poster, logo, trailer et deux archives moteur.
- Icône contrôlée dans les dix tailles Windows, jusqu’à 256 × 256 px.
- Tests de sélection et de mémorisation des périphériques réussis.
- Import ZIP et dossier avec validation, copie source intacte et secours vérifiés.
- Paramètres de lancement vérifiés pour FSR et DLSS aux trois résolutions. Export du pack vérifié octet par octet.
- Essai en jeu sur RX 6700 XT en 1080p avec FSR Ultra Qualité et XeFG, sans crash signalé pendant cet essai.

## Limites à connaître

- DLSS seul, DLSS avec XeFG et l’écriture réelle du shader heap n’ont pas pu être confirmés sur une carte NVIDIA physique dans l’environnement de validation.
- Les sorties physiques 1440p et 4K n’ont pas pu être testées sur des écrans correspondants.
- Les erreurs GPU `0x887A0005` et `0x887A0006` restent possibles ; le test RX 6700 XT ne valide pas toutes les cartes ni toutes les scènes.
