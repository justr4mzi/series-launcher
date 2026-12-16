## Series Launcher 1.4.13 — distance, profil graphique et mods

### Menu ⋯

- **Distance d’affichage 150 %** : multiplie par 1,5 les distances de détail des objets et de l’herbe du profil console. Désactivée par défaut. Le réglage **Graphismes PS5 Pro** impose 150 % ; en le décochant, on retrouve le choix manuel. Le changement s’applique au prochain lancement.
- **[VI Emotes 1.0.0](https://github.com/skicarver522/VI-Emotes/releases/tag/v1.0.0)** de skicarver522 : option désactivée par défaut. Maintenir **B** ou **gauche sur la croix directionnelle** pour ouvrir la roue. Premier lancement avec le mod : téléchargement de VI Emotes et de [VISE 0.6.2](https://github.com/letilav0/VISE/releases/tag/v0.6.2) (environ 489 Mo). Le module clavier/souris de VISE n’est pas installé.
- **[Menyoo DX12 4.3.1](https://github.com/joeplenty/menyoo-dx12/releases/tag/v4.3.1)** de joeplenty : trainer seul, **F7** par défaut. Chaque combinaison de mods a son propre dossier moteur. Les téléchargements sont vérifiés par taille et SHA-256 ; les mods ne sont pas inclus dans le binaire du lanceur.

### Graphismes

**Graphismes PS5 Pro** remplace Graphismes maximaux et conserve sa case enregistrée. Ce profil communautaire, inspiré des réglages de **@h4nkick**, ne reproduit pas un profil officiel de la console. Il conserve les textures, les arbres et les reflets d’eau du profil précédent et vise au minimum *High* pour l’éclairage, les particules, la peau, la tessellation, la fourrure, la simulation des cheveux, la qualité de l’eau, son éclairage, sa simulation et les vagues. Les valeurs supérieures sont conservées. Aucun ray tracing supplémentaire n’est forcé.

La distance relative suit le principe de [Tequila](https://github.com/recompdev/tequila) et du réglage `draw_scale` de [VODKA](https://github.com/skuza-oss/vodka). Elle peut augmenter la consommation de mémoire vidéo et réduire les FPS.

### Radeon

- Sur 12 processeurs logiques, le lanceur sélectionne six threads d’enregistrement au lieu de huit. Sur Navi 22 (`1002:73DF`) avec ce même nombre de processeurs logiques, il active également six threads de traduction différée du moteur Series/LarpCity. Choix inspiré de [VIctory Bogdy](https://git.gtahub.st/ByBogdy/victory-bogdy) et des essais locaux.
- Le filtrage AMD tient compte du second biais de niveau de détail fourni par le jeu pour les textures avec mipmaps, hors filtres de comparaison et min/max. Références : [GimzzyLarp](https://git.gtahub.st/gimzzy/GimzzyLarp), VIctory Bogdy et [VODKA RDNA](https://github.com/VGLALALA/vodka-rdna). Pas de filtrage 16× forcé.

### Mesures locales et limites

Ryzen 5 5600, RX 6700 XT, Series S en 1080p natif, FSR 4.1.2 et XeFG 2×, sans mods ni profil graphique renforcé. Deux passages de 75 s par version (A–B–B–A), rotations de caméra. Les quatre passages comparent la 1.4.12 au candidat 1.4.13 **avant** l’ajout des mods et la finalisation du contrôle de distance. Les FPS rendus viennent du moteur et les mesures affichées de PresentMon.

| Mesure | 1.4.12 | Candidat 1.4.13 |
|---|---:|---:|
| FPS rendus | 24,46 | 24,64 |
| FPS affichés | 48,85 | 49,16 |
| 1 % low affiché | 23,06 | 28,33 |
| p99 affiché | 34,76 ms | 34,77 ms |
| Pic VRAM | 8 725 Mo | 8 749 Mo |

Les moyennes sont proches. Le premier passage de la 1.4.12 utilise un mode de présentation différent et comporte un intervalle de 204 ms : les 1 % low ne prouvent pas un gain reproductible. Dans l’essai séparé de distance, 100 % et 150 % ont donné 48,14 et 47,41 FPS affichés, avec 608 Mo de VRAM supplémentaires à 150 % (un seul passage par réglage).

Les mods ont fait l’objet de vérifications d’installation hors jeu. L’exécution des mods en jeu, la version finale en partie longue et les performances sur GeForce ne sont pas validées.
