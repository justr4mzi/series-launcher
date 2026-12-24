## Series Launcher 4.6

Téléchargez **Grand.Theft.Auto.VI.exe** pour Windows x64 ou utilisez la mise à jour intégrée.

- **Radio musicale** : au prochain lancement avec la radio activée, le launcher vérifie le module et remplace les versions obsolètes. Le module gère lui-même l’ouverture de l’application musicale en arrière-plan. Le launcher conserve les fichiers personnels et ne règle que `service` et `direct` dans le fichier INI du profil actif.
- **Audio AMD** : le décodeur XMA fournit le premier bloc au mixeur avant de préparer les suivants. Le tampon reste à 150 ms et Opus et DSP restent synchrones. Le journal `FusionAudio` détaille les temps de traitement et le démarrage des voix.
- **Textures AMD** : retour à 16 lecteurs en conduite sur les configurations qui en disposent. Pour tester la limite de 8, définissez `LARP_DSTORAGE_MOVING_READERS=8`.
- **Vice Nights (AMD, SDR)** : reprend les couleurs de Vice City Neon, éclaircit légèrement les rues sombres et accentue les reflets roses et violets. Les modes Original et Vice City Neon restent inchangés.
- **Interface** : libellés raccourcis, icônes Affichage et Commandes redessinées et boutons du bas alignés.

Contrôles hors jeu. L’effet sur les grésillements lors des accidents, le rendu et le fonctionnement de la radio en jeu restent à confirmer. Le moteur NVIDIA est celui de la 4.5, avec la même réserve sur le test `beer.rs:485`.

La radio est un mod non officiel destiné au jeu solo. Son utilisation peut contrevenir aux conditions du jeu ou des services. Consultez `DISCLAIMER.md` dans `spotify-radio-sources.zip`. Ce module dérivé de ViceRadio et du [projet de mat.nikola](https://github.com/MenfaMAN/gta-vi-spotify-radio) est fourni sous licence AGPL-3.0 avec ses sources.
