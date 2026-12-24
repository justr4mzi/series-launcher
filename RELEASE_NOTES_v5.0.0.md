# Series Launcher 5.0.0

**Sur Radeon RX 6000, 7000 et 9000, le premier lancement est plus long.** Les shaders sont retraduits dans un nouveau dossier. Le cache de la 4.8.1 reste disponible pour un retour à cette version. Les contrôles de carte, de pilote et de shaders sont conservés.

### Radio musicale

Correction du panneau qui ne se rouvrait plus en montant dans une voiture après un trajet à pied. La mise à jour s’applique à Spotify, Apple Music et Deezer à la prochaine activation de la radio.

### Mémoire et performances

- Sur les PC de plus de 16 Go de RAM, **⋯ → Grandes pages mémoire (2 Mo)** permet d’essayer les grandes pages sur AMD, NVIDIA et Intel. L’option est désactivée par défaut. Si nécessaire, Windows demande une autorisation administrateur pour le compte courant. Fermez puis rouvrez votre session Windows pour appliquer le changement. Le jeu et le lanceur s’utilisent sans élévation.
- Si le droit ou la mémoire manque, le moteur revient aux pages de 4 Ko. À la désactivation, le lanceur propose de retirer le droit qu’il a ajouté.
- Sur AMD : préparation de FSR en arrière-plan, réduction des calculs répétés dans les shaders, gestion des pipelines et de la mémoire vidéo, ordre des remous de l’eau et correctifs de textures, HDR et audio.
- Deux essais facultatifs dans **⋯** sur Radeon : **Shaders Radeon réécrits (essai)** et **Garder la distance d'affichage choisie**. Les deux sont désactivés par défaut. Les shaders expérimentaux ont leur propre cache ; maintenir la distance d’affichage peut réduire les FPS.

### Diagnostic volontaire

Après avoir fermé le jeu, ouvrez **⋯ → Envoyer mes 3 derniers logs…**. Vous pouvez enregistrer le ZIP pour le vérifier avant de confirmer. Il contient jusqu’à trois journaux bruts, sans masquage : ils peuvent inclure votre nom Windows, des chemins privés ou d’autres informations sensibles. Limites : 64 Mio au total, 8 Mio compressés. Aucun fichier n’est tronqué.

Après confirmation, l’équipe de Series Launcher peut récupérer l’envoi pendant sept jours sur Railway (États-Unis). Communiquez le code affiché à l’assistance. Les rapports de crash automatiques restent filtrés.

### Sources et crédits

Les archives de sources des trois moteurs, de la radio et du client de téléchargement sont jointes à la version. Grandes pages : [larp-more-better v0.8.1](https://github.com/larp-more-better/larp-more-better/commit/82a3657a). Adaptations AMD : [VODKA-RDNA v1.5.0-pre.4](https://github.com/VGLALALA/vodka-rdna/commit/1d2fbcffa9939dcb1b10f65b361c951e1e4b0cd5). Les deux projets sont sous GPL-3.0-or-later.
