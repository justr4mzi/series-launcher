# Grand Theft Auto VI Launcher v1.1.13 — LarpCity 1.3.0

Windows x64. Cette version réunit les nouveautés locales des v1.1.11, v1.1.12 et v1.1.13 depuis la v1.0.10.

## v1.1.13 — Reprise BitTorrent et raccourci Bureau

- **Reprendre un téléchargement existant.** Sélectionne le dossier `.download` depuis **J’ai déjà le jeu / Reprendre…** ou **Changer le dossier…** dans l’installateur. Le lanceur retrouve la destination finale et ne crée plus de dossier d’installation à l’intérieur du dossier temporaire.
- **Vérification après interruption ou déplacement.** Si l’état BitTorrent n’est plus fiable, qBittorrent vérifie les morceaux déjà écrits et reprend sur les morceaux manquants. Les fichiers restent dans `.download` si le disque est plein ou si l’installation est interrompue.
- **Anti-veille pendant l’installation.** Le lanceur demande à Windows de suspendre la veille automatique du PC pendant le téléchargement et la vérification. La demande s’arrête à la pause, à la fin ou après une erreur ; l’écran peut toujours s’éteindre.
- **Raccourci Bureau.** Si aucun raccourci du lanceur n’existe, le lanceur propose d’en créer un. Si l’EXE est déjà sur le Bureau et que tu acceptes, il est copié et vérifié dans le profil local du lanceur, puis rouvert depuis son nouvel emplacement. L’original est retiré après la création du raccourci.

## v1.1.12 — Rapports de crash automatiques

- Envoi automatique vers le collecteur HTTPS du projet, sans compte joueur. Si Windows redémarre avec une partie interrompue, l’envoi reprend à l’ouverture de session quand le réseau répond.
- Le rapport contient les versions, le modèle et le pilote GPU s’ils sont identifiables, les réglages graphiques connus et les codes d’erreur utiles. Les sauvegardes et les journaux détaillés restent sur le PC. Les envois sont dédupliqués ; un rapport de session interrompue ne déduit pas la cause du redémarrage.

## v1.1.11 — Import des sauvegardes PS5

- **⋯ → Importer une sauvegarde PS5…** : le lanceur peut recevoir une sauvegarde, la convertir pour Xbox/LARP et l’installer. Le parcours non officiel nécessite GarlicSaves pour déchiffrer la sauvegarde et une confirmation sur la console. L’association et le transfert ont été testés sur des simulations ; le parcours complet n’a pas été validé avec une vraie PS5 et le service GarlicSaves.
- Sur un profil vide, l’import utilise l’emplacement 1. Sinon, il utilise le deuxième emplacement et demande confirmation avant de remplacer une sauvegarde qui s’y trouve, avec une copie de secours.

Les moteurs AMD et NVIDIA LarpCity 1.3.0, les réglages, Menyoo DX12 et les sauvegardes existantes sont conservés.

### Crédits

Based on Save Garage by NotHGM (https://github.com/NotHGM/save-garage)

Le module PS5 est un port C# modifié, indépendant de la version officielle de Save Garage. Voir [les notices et crédits du lanceur](https://github.com/justr4mzi/series-launcher/tree/v1.1.13/licenses). Les sources correspondantes de LarpCity AMD et NVIDIA, et de qBittorrent avec libtorrent, sont jointes à la release.
