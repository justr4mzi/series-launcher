## Chargement, fluidité et ombres

**Conservez votre cache.** Sur AMD, le nouveau classificateur d’ombres peut nécessiter la reconstruction de quelques pipelines. Sur NVIDIA, le passage de VODKA 0.7.0 au nouveau format de shaders de la 0.7.3 peut allonger le premier lancement. Laissez cette préparation se terminer.

### Radeon

- **RX 6000** : reprise du [correctif LARP AMD 4.7.3](https://github.com/iceboerg00/larp-amd/releases/tag/amd-4.7.3) pour les ombres trop sombres. Sous Windows natif, le jeu utilise une file de calcul dédiée sur RDNA 2. Le shader qui classe les tuiles d’ombres solaires lit et écrit désormais des entiers, conformément au format du tampon.
- **XeFG 2×** : sur les Radeon `73BF` et `73DF`, avec la bibliothèque 1.3.1.78 vérifiée, une seconde file de calcul peut traiter l’interpolation en parallèle. Les autres cartes conservent la file graphique pour XeFG. FSR 4.1.2 et les résolutions natives restent disponibles.
- **Textures et mémoire** : lectures de textures en parallèle, regroupement des barrières de mipmaps et réutilisation de blocs mémoire. Le nombre de pipelines conservés au chargement du monde s’adapte à la RAM et à la mémoire que Windows peut encore engager. Changer les réglages de souris ou les icônes de manette n’invalide plus le manifeste du cache.
- **Nuages** : correction de l’ordre de lecture des niveaux de détail des textures 3D. Le moteur évite aussi de contrôler plusieurs fois par image la mémoire des textures inutilisées.
- **Cadence** : un thread en retard ne peut plus réinitialiser le temps d’attente des compilations pour l’image suivante. En cas de perte du périphérique, le moteur évite de relancer inutilement la création de pipelines avec un autre jeu de paramètres.
- **Stabilité** : sous pression mémoire, les threads de compilation attendent avant de prendre un pipeline. Si aucun pipeline ne se termine pendant trois minutes, le moteur libère l’entrée dans le jeu et journalise le blocage. Les copies qui se chevauchent et certains accès consécutifs aux textures sont séparés pour éviter des erreurs D3D12.

### NVIDIA

- Passage à [VODKA 0.7.3](https://github.com/skuza-oss/vodka/releases/tag/v0.7.3) avec les adaptations Series. Deux shaders utilisent le chemin de compatibilité prévu par VODKA pour les carrés sombres sur RTX 40. Le paquet comprend 182 fichiers, métadonnées des shaders incluses.
- Réduction des copies de constantes après les barrières : réutilisation uniquement si le GPU n’a pas réécrit la plage concernée. Optimisations du traitement des textures, des descripteurs, des copies de retour et de l’audio XMA.
- Le lanceur permet désormais d’ouvrir les réglages VODKA avec **F10**. Les profils Series S et Series X et le préréglage **Graphismes maximaux** conservent leur fonctionnement, sans ajout de ray tracing.

### Commandes et lanceur

- Sur AMD, les petits mouvements parasites de la souris ne reprennent plus les icônes après une action à la manette. Le filtre concerne les icônes, pas la visée. Meilleure prise en charge de la molette, de la carte ouverte à la manette et de la reprise des vibrations PlayStation. L’écran reste allumé pendant le jeu à la manette.
- Sur AMD, une sauvegarde temporairement verrouillée par Windows fait l’objet de nouvelles tentatives pendant deux secondes au maximum.
- Le lanceur prévient si la RAM et la taille maximale du fichier d’échange totalisent moins de 56 Gio avec une configuration fixe ou désactivée. Le bouton ouvre les options de performances de Windows. Le lanceur ne modifie aucun paramètre système.

### Comparaison avec la v1.4.10

Ryzen 5 5600, RX 6700 XT 12 Go, Adrenalin 26.11.2, Windows, Series S en **1080p natif, FSR 4.1.2, XeFG 2×** et plafond de 30 FPS rendus. Même sauvegarde et cinq rotations de caméra de 15 secondes, entre 110 et 185 secondes après le lancement. Chaque version utilise sa propre copie du même cache initial. Les captures d’écran ont été faites séparément.

Trois passages de 75 s par version, en ordre A–B–B–A–B–A (A : v1.4.10, B : v1.4.11). Les moyennes augmentent sur les cinq rotations de caméra. Les images les plus lentes donnent un résultat plus nuancé : le 1 % low baisse légèrement et le p99 augmente de 0,31 ms.

| Mesure | v1.4.10 | v1.4.11 |
|---|---:|---:|
| FPS rendus par le jeu | 25,43 | 25,98 |
| FPS affichés avec XeFG 2× | 50,86 | 51,95 |
| 1 % low à l’écran (FPS) | 36,09 | 35,65 |
| 0,1 % low à l’écran (FPS) | 31,74 | 32,10 |
| Intervalle p95 | 23,09 ms | 23,45 ms |
| Intervalle p99 | 26,05 ms | 26,36 ms |
| Plus long intervalle affiché | 36,43 ms | 33,93 ms |
| Préparation des pipelines, manifeste déjà disponible | 11,40 s | 10,93 s |
| Entrée dans le monde depuis le lancement | 66,38 s | 66,37 s |
| Pic de VRAM relevé | 8 590 Mo | 8 724 Mo |
| Mémoire engagée par le processus à la 3ᵉ minute, moyenne | 21 254 Mo | 21 571 Mo |

Le moteur a conservé 1 775 pipelines au chargement du monde contre 158. La préparation avec manifeste réutilisé est la moyenne des deux derniers lancements de chaque version. Au premier, chaque version a recréé son manifeste. Les six lancements ont réutilisé le cache de shaders, sans échec de recherche ni création de pipeline sans blob pendant la préparation.

Les FPS rendus sont estimés à partir des relevés du moteur toutes les cinq secondes, pondérés par leur durée dans la fenêtre de mesure. Pour l’affichage, les intervalles positifs entre changements d’image de la chaîne principale ont été regroupés par version dans PresentMon : 11 446 puis 11 688 intervalles. Aucune image abandonnée et aucun intervalle affiché supérieur à 50 ms pendant ces fenêtres. Le « 1 % low » est l’inverse de la durée moyenne des 1 % d’intervalles les plus longs. Le p99 est la durée sous laquelle se situent 99 % des intervalles. Les résultats concernent cette scène et cette configuration.

### Vérifications

Tests matériels D3D12 sur RX 6700 XT : détuilage, synchronisation entre files, copies de textures et de profondeur, et test des constantes VODKA. Sur six paires de captures de la même scène, la luminosité moyenne de la chaussée à l’ombre est passée de 87,28 à 91,02 sur 255, et celle de la partie au soleil de 148,31 à 152,08. Le défaut d’ombres n’était pas visible sur la référence : ces images ne permettent pas de conclure à sa disparition.

La résolution du crash signalé sur RX 7900 XT reste à confirmer sur cette carte. Aucune mesure sur GPU NVIDIA ni sous Linux/Proton. Les références et les crédits figurent dans [BUILD.md](https://github.com/justr4mzi/series-launcher/blob/v1.4.11/BUILD.md) et dans `docs/kbm-port.md` des sources AMD reconstituées.
