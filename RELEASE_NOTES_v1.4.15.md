## Series Launcher 1.4.15 — candidate locale

### AMD

- Navi 22 `1002:73DF` avec 12 processeurs logiques sous Windows : priorité temporaire des traducteurs dont la soumission attend la liste et du fil de réécriture des tables, inspirée de Bogdy 2.5.0. Les listes prêtes du même lot sont traduites en commençant par celles qui ont le plus de segments en attente. L’ordre de soumission au GPU reste celui du jeu.

- Synchronisation des descripteurs : répartition des accès sur 4 096 groupes au lieu de 64. Après une courte attente, un lecteur peut être réveillé par le dernier écrivain au lieu de dormir systématiquement 1 ms. La réécriture d'une table ne reprend plus son verrou sous celui d'un emplacement GPU. Adaptation de [VODKA RDNA #204, xoykor](https://github.com/VGLALALA/vodka-rdna/pull/204) et de la branche Series NVIDIA.
- DirectStorage : éviter le verrou de la file si aucune destination n'est active et les réveils inutiles lors des soumissions vides. Les requêtes identiques restent comptées séparément. Adapté de [LARP More Better 0.6.2](https://git.gtahub.st/larp-more-better/larp-more-better/releases/tag/v0.6.2), sources `a712fff998f9029250bffb238fffd5b35e00d79d`.
- Journal `Series: cache activity` : compteurs cumulés des créations de pipelines en partie avec données en cache, sans données en cache et des échecs de recherche dans le cache des shaders.

### AMD et NVIDIA

- [VODKA #3546](https://github.com/skuza-oss/vodka/pull/3546) : si le budget vidéo indiqué par Windows est nul, attendre un relevé valide avant de mémoriser le choix de partage des ressources. Sur AMD, la règle s’applique aussi au regroupement des petites copies.

- Conserver la phase de l'horloge lorsque le jeu redemande le même intervalle effectif. Effacer les tailles de vues expirées lors d'une nouvelle liaison de la même adresse.
- Sources : [VODKA #3584, andrewpozdnakov7-jpg](https://github.com/skuza-oss/vodka/pull/3584) et [#3547, amazedturnip](https://github.com/skuza-oss/vodka/pull/3547).

### NVIDIA

- Écarter les intervalles de transition lors du réglage automatique des listes différées. Revenir aux images réelles si le fil de cadence FSR n'a pas démarré. Préserver le manifeste lorsque seule la limitation de priorité du compilateur change.
- Sources : andrewpozdnakov7-jpg, [#3579](https://github.com/skuza-oss/vodka/pull/3579), [#3542](https://github.com/skuza-oss/vodka/pull/3542), [#3588](https://github.com/skuza-oss/vodka/pull/3588). Validation matérielle NVIDIA à faire.

Conservez vos caches. Le lanceur principal utilise toujours XeFG natif 2× sur AMD. Le prototype F6 est une compilation privée distincte.
