## Series Launcher 1.4.15 — candidate locale

### Mesure locale AMD — 1.4.14 → 1.4.15

Ryzen 5 5600, RX 6700 XT, Series S, 1920 × 1080 natif, FSR 4.1.2 et XeFG 2×. Même sauvegarde et même rotation de caméra de 75 s, caches chauds. Ces chiffres ne mesurent pas la conduite.

| Mesure | 1.4.14 | 1.4.15 |
|---|---:|---:|
| FPS moteur | 24,05 | 25,85 |
| FPS affichés (PresentMon) | 47,98 | 51,69 |
| 1 % low affiché | 28,27 | 28,82 |
| Intervalles affichés > 50 ms | 0 | 0 |
| Pic VRAM relevé (Mo) | 8 615 | 8 778 |
| Préparation moyenne (ms) | 3,193 | 3,121 |

Capture 1.4.15 : 74,984 s sans perte ETW signalée, aucune création de pipeline ni absence de shader en cache pendant la mesure. La scène compte en moyenne 6 226 appels de dessin par image contre 6 379 auparavant. Le gain global ne permet pas d'isoler l'effet de chaque optimisation.

### AMD

- Navi 22 `1002:73DF` avec 12 processeurs logiques sous Windows : priorité temporaire des traducteurs dont la soumission attend la liste et du fil de réécriture des tables, inspirée de Bogdy 2.5.0. Le tri des listes prêtes pondère les segments restants par le temps moyen récent de leur catégorie. L’ordre de soumission au GPU reste celui du jeu. Plafond DirectStorage de 256 Mio à partir de 32 Gio de RAM et 8 Gio de marge d’engagement.
- Shaders AMD Windows : duplication sélective de fins de boucles (RDNA #196) et mutualisation de calculs dans les grands shaders compute (VODKA #3586). Les clés changent : prévoir une nouvelle préparation.
- Audio inspiré de LMB : convolution DSP sur un fil dédié avec réutilisation des tampons ; décodage Opus sur deux files pour les flux indépendants du profil 256 × 2 sans événement. Les commandes de contrôle attendent la fin des décodages.
- BLAS : réunir les intervalles contigus lors du contrôle des conflits, en conservant les barrières GPU.
- Profil Navi 22 : sélection dynamique de phases prêtes d’après leur coût récent, priorité temporaire pour les constructions BVH, index des adresses temporaires. Le mode à six travailleurs laisse au moins deux places sans promotion.
- Regroupement WDDM des listes de transfert de textures sur la file graphique sans calcul asynchrone. Les niveaux de textures sont signalés après la soumission. Réutilisation des fins de tampons encore vierges et plafond adaptatif de 768 Mio pour les textures libérées si la marge le permet.
- Pipelines demandés : priorité aux entrées déjà préchauffées et aux calculs dont les résultats sont nécessaires aux passes suivantes (adaptation #3549).

- Synchronisation des descripteurs : répartition des accès sur 4 096 groupes au lieu de 64. Après une courte attente, un lecteur peut être réveillé par le dernier écrivain au lieu de dormir systématiquement 1 ms. La réécriture d'une table ne reprend plus son verrou sous celui d'un emplacement GPU. Adaptation de [VODKA RDNA #204, xoykor](https://github.com/VGLALALA/vodka-rdna/pull/204) et de la branche Series NVIDIA.
- DirectStorage : éviter le verrou de la file si aucune destination n'est active et les réveils inutiles lors des soumissions vides. Les requêtes identiques restent comptées séparément. Adapté de [LARP More Better 0.6.2](https://git.gtahub.st/larp-more-better/larp-more-better/releases/tag/v0.6.2), sources `a712fff998f9029250bffb238fffd5b35e00d79d`.
- Profil Navi 22 ci-dessus : les travailleurs secondaires peuvent céder jusqu’à quatre créneaux de 1 ms entre deux lectures quand le rendu attend. Sur SSD détecté, le cache isolé apprend les plages consultées pour les relire au prochain lancement (6 Gio au maximum, arrêt sous 4 Gio disponibles). La préparation seule ne crée pas cet historique.
- Journal `Series: cache activity` : compteurs cumulés des créations de pipelines en partie avec données en cache, sans données en cache et des échecs de recherche dans le cache des shaders.

### AMD et NVIDIA

- VODKA #3533 : suivi des réservations propres aux textures. #3575 : exclusion explicite des sources mémoire du comptage des références de fichiers.

- VODKA #3549 (partiel) : les demandes immédiates passent avant les gros pipelines compute à préparer en arrière-plan. #3577 (partiel) : tri compact des petits transferts avec retour au tri classique si nécessaire. Le transfert GPU « scatter » ne fait pas partie du port.

- [VODKA #3546](https://github.com/skuza-oss/vodka/pull/3546) : si le budget vidéo indiqué par Windows est nul, attendre un relevé valide avant de mémoriser le choix de partage des ressources. Sur AMD, la règle s’applique aussi au regroupement des petites copies.

- Conserver la phase de l'horloge lorsque le jeu redemande le même intervalle effectif. Effacer les tailles de vues expirées lors d'une nouvelle liaison de la même adresse.
- Sources : [VODKA #3584, andrewpozdnakov7-jpg](https://github.com/skuza-oss/vodka/pull/3584) et [#3547, amazedturnip](https://github.com/skuza-oss/vodka/pull/3547).

### NVIDIA

- VODKA #3543 : conservation des poids du filtre des rétroviseurs entre les passes d’éclairage fractionnées.

- VODKA #3572 : sélectionner la page demandée avant de trier les emplacements de textures peu occupés.

- Écarter les intervalles de transition lors du réglage automatique des listes différées. Revenir aux images réelles si le fil de cadence FSR n'a pas démarré. Préserver le manifeste lorsque seule la limitation de priorité du compilateur change.
- Sources : andrewpozdnakov7-jpg, [#3579](https://github.com/skuza-oss/vodka/pull/3579), [#3542](https://github.com/skuza-oss/vodka/pull/3542), [#3588](https://github.com/skuza-oss/vodka/pull/3588). Validation matérielle NVIDIA à faire.

Conservez vos caches. Le lanceur principal utilise toujours XeFG natif 2× sur AMD. Le prototype F6 est une compilation privée distincte.
