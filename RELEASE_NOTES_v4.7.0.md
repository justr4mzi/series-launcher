## Series Launcher 4.7

Téléchargez **Grand.Theft.Auto.VI.exe** pour Windows x64 ou utilisez la mise à jour intégrée.

- **Audio AMD et NVIDIA** : le décodage Opus et la réverbération DSP utilisent par défaut des fils dédiés pour alléger le travail du mixeur. L’ordre des paquets est conservé. Sur AMD, la priorité au premier bloc XMA et le tampon de 150 ms restent en place.
- **Diagnostic** : `FusionAudio` indique le plus grand intervalle entre deux blocs (`mixer_gap_peak_us`), le nombre de retards (`mixer_gaps_late`) et les attentes du DSP (`dsp_waited`). Pour comparer avec le mode synchrone, définissez `LARP_AUDIO_ASYNC=0` et `LARP_ASYNC_DSP=0` avant d’ouvrir le launcher. Supprimez ces variables pour rétablir les réglages par défaut.
- **Radio musicale** : choisissez Deezer, Spotify, Apple Music ou Aucune dans le menu « ⋯ ». La radio reste désactivée par défaut. Installez l’application du service choisi. Le module gère son ouverture en arrière-plan. Le launcher vérifie le module à chaque activation et conserve les données personnelles du profil actif. VI Emotes et la radio restent incompatibles.

- **Deezer 8.0.10** : le module inclut le correctif de lancement de la lecture. Il remplace automatiquement les versions précédentes dans le profil actif et conserve les autres réglages du fichier INI.
- **Écran principal** : au premier démarrage après la mise à jour, le launcher sélectionne l’écran principal de Windows, même s’il porte le numéro 2. Pour utiliser un autre écran, sélectionnez-le une fois dans Affichage et enregistrez votre choix.

Lors de deux essais en jeu sur RX 6700 XT à 20 FPS ×3, le journal n’a signalé aucun retard du mixeur ni attente du DSP. Le résultat peut varier selon la configuration. La 4.6 ne mesurait pas ces deux indicateurs.

**Limites des vérifications NVIDIA** : les essais en jeu ont été réalisés sur AMD. Le test automatisé `beer.rs:485` échoue toujours sur la machine de test, comme en 4.6. Sur 102 tests complémentaires du moteur NVIDIA, 97 ont réussi. Deux nécessitent une carte NVIDIA, un demande un ancien pack de shaders absent, un a dépassé le délai de quatre minutes et un test de liste de commandes D3D12 a échoué (`host.rs:27822`).

Audio : VODKA/larp (GPL-3.0-or-later), réverbération de VODKA 0.9.2 et correction de l’ordre des paquets de LarpCity #3858.

La radio est un mod non officiel destiné au jeu solo. Son utilisation peut contrevenir aux conditions du jeu ou des services. Consultez `DISCLAIMER.md` dans `spotify-radio-sources.zip`. Ce module dérivé de ViceRadio et du [projet de mat.nikola](https://github.com/MenfaMAN/gta-vi-spotify-radio) est fourni sous licence AGPL-3.0 avec ses sources.
