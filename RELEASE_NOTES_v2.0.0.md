## Series Launcher 2.0.0 — XeFG 3× natif et optimisations des moteurs AMD et NVIDIA

La 2.0.0 succède directement à la 1.4.14. Elle ajoute un mode **XeFG 3× expérimental** sur les cartes AMD identifiées `1002:73DF`, testé sur RX 6700 XT. Le mode **XeFG 2× reste le choix par défaut**. Les deux moteurs bénéficient aussi de changements dans la préparation du rendu, le chargement des données et la gestion de la mémoire.

### Installer la mise à jour

Utilisez la mise à jour du lanceur ou téléchargez **Grand.Theft.Auto.VI.exe** dans les fichiers de cette release. Les archives `*-sources.zip` sont destinées aux personnes qui veulent reconstruire les composants. `SHA256SUMS.txt` contient les empreintes des fichiers.

Le lanceur réutilise le profil existant. Il n’est pas nécessaire de réinstaller le jeu, de réimporter les sauvegardes ni de supprimer le cache. Une partie des shaders AMD a changé : la première préparation peut donc être plus longue. Les essais suivants avec le même pilote et les mêmes réglages sont plus représentatifs.

### Choisir entre 2× et 3×

1. Sélectionnez la carte AMD compatible, puis activez **XeFG**.
2. Cochez **XeFG 3× natif (expérimental)** et lancez le jeu. Aucun réglage supplémentaire en jeu.
3. Utilisez **F8** pour consulter les FPS du moteur et les images présentées. **F10** reste disponible pour les réglages. Le module n’ajoute ni notification, ni menu, ni touche F6 ; Retour arrière reste libre.
4. Pour revenir au mode 2×, décochez uniquement l’option 3× puis relancez le jeu. Si vous privilégiez la réactivité en conduite, commencez par le 2×.

En 3×, le moteur rend une image et XeFG peut en interpoler deux. Ainsi, 25 FPS réels peuvent donner environ 75 images présentées par seconde. La simulation et les commandes ne passent pas à 75 mises à jour par seconde. Le résultat varie avec le décor, les mouvements, le pilote et le mode de présentation Windows.

### Génération d’images et réactivité

- XeFG reste intégré au moteur AMD. Un adaptateur construit à partir de [MFG Unlocker 1.7.3](https://github.com/dashdogy/MFG-Unlocker/tree/v1.7.3) gère les deux images supplémentaires et leur espacement. Aucun OptiScaler, plugin ASI de génération ou second générateur n'est requis.
- Multiplicateur fixe, données de caméra et de mouvement natives, mini-carte interpolée avec la scène. La composition séparée de l’interface reste désactivée. Les rotations rapides et les éléments fins peuvent encore présenter des artefacts.
- Sur la configuration testée, l’interpolation utilise une file de calcul parallèle. XeLL intervient avant la simulation lorsque les images sont correctement associées. L’attente adaptative tient compte du rythme des présentations. La file de présentation supplémentaire testée pendant le développement n’est pas activée.
- Le lanceur sépare les fichiers moteur du 2× et du 3×. Le moteur vérifie l’adaptateur et les bibliothèques XeLL/XeFG avant activation. Si le module est incompatible ou si l’espacement supplémentaire est indisponible, le chemin 2× est privilégié.

### Mesures du 3× sur RX 6700 XT

Ryzen 5 5600, RX 6700 XT 12 Go, écran 144 Hz, Series S en 1080p natif, FSR 4.1.2, plafond de 30 FPS moteur. Mesures de développement sur une séquence de caméra de 75 s, hors menus et chargement, cache chaud. Les trois captures ci-dessous utilisent majoritairement le mode Windows *Hardware: Independent Flip*. Les scènes peuvent varier légèrement d'un passage à l'autre.

| Mesure | Natif 2× | Référence OptiScaler 3× | Natif 3× retenu |
|---|---:|---:|---:|
| FPS réels | 26,49 | 24,69 | 25,55 |
| FPS affichés (PresentMon) | 53,06 | 74,19 | 76,63 |
| 1 % low affiché | 36,94 | 57,24 | 54,92 |
| Intervalles > 50 ms | 0 | 0 | 0 |
| Délai moteur médian (ms) | 92,83 | 107,70 | 104,28 |
| Délai moteur au 95e centile (ms) | 100,16 | 113,97 | 112,86 |
| Pic VRAM relevé (Mo) | 8 705 | 8 866 | 8 781 |

Sur ces passages, le 3× natif affiche **44 % d’images de plus que le 2×**, avec environ 3,5 % de FPS réels en moins et **11,45 ms de délai moteur supplémentaire**. Face à la référence OptiScaler, il gagne 2,45 FPS affichés mais perd 2,31 FPS sur le 1 % low. L’objectif est une animation plus régulière, pas une réduction garantie de la latence.

Sur le passage 3× retenu, 5 748 images ont été présentées sans perte signalée. L’intervalle médian était de 12,95 ms. Le 1 % low est calculé à partir de la moyenne des 1 % d’intervalles affichés les plus longs. Le délai moteur va du début de la simulation à la fin de l’appel de présentation : il ne mesure pas le délai complet manette-écran. Ces résultats ne sont pas un test de conduite, d’endurance ou de toutes les cartes graphiques.

**Contrôle du moteur distribué, sans instrumentation de latence :** sur un nouveau passage de 74,992 s, 24,65 FPS réels, 73,94 FPS affichés (ratio 3,00×), 42,11 FPS en 1 % low, un intervalle supérieur à 50 ms et 8 794 Mo de VRAM. Aucune compilation de pipeline ni erreur de cache relevée pendant la capture. Ce second passage montre notamment que les images les plus lentes varient d’un essai à l’autre.

### Évolution du rendu 2× depuis la 1.4.14

Ryzen 5 5600, RX 6700 XT, Series S, 1920 × 1080 natif, FSR 4.1.2 et XeFG 2×. Même sauvegarde et même rotation de caméra de 75 s, caches chauds. Ces chiffres ne mesurent pas la conduite.

| Mesure | 1.4.14 | Moteur intermédiaire 2× |
|---|---:|---:|
| FPS moteur | 24,05 | 25,85 |
| FPS affichés (PresentMon) | 47,98 | 51,69 |
| 1 % low affiché | 28,27 | 28,82 |
| Intervalles affichés > 50 ms | 0 | 0 |
| Pic VRAM relevé (Mo) | 8 615 | 8 778 |
| Préparation moyenne (ms) | 3,193 | 3,121 |

Cette comparaison a été faite avant la correction audio finale. Capture de 74,984 s sans perte ETW signalée, aucune création de pipeline ni absence de shader en cache pendant la mesure. La scène compte en moyenne 6 226 appels de dessin par image contre 6 379 auparavant. Le gain global ne permet pas d'isoler l'effet de chaque optimisation.

### AMD

- Navi 22 `1002:73DF` avec 12 processeurs logiques sous Windows : priorité temporaire des traducteurs dont la soumission attend la liste et du fil de réécriture des tables, inspirée de Bogdy 2.5.0. Le tri des listes prêtes pondère les segments restants par le temps moyen récent de leur catégorie. L’ordre de soumission au GPU reste celui du jeu. Plafond DirectStorage de 256 Mio à partir de 32 Gio de RAM et 8 Gio de marge d’engagement.
- Shaders AMD Windows : duplication sélective de fins de boucles (RDNA #196) et mutualisation de calculs dans les grands shaders compute (VODKA #3586). Les clés changent : prévoir une nouvelle préparation.
- Audio : convolution DSP sur un fil dédié avec réutilisation des tampons. Le décodage Opus reste synchrone comme en 1.4.14 : cette combinaison a supprimé les grésillements rencontrés pendant les essais de décodage parallèle.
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

### Compatibilité et réglages conservés

- Profils Series S et Series X, résolution native, FSR 4.1.2 sur AMD. Le 3× ne force pas de baisse de résolution ni de densité du décor.
- La distance d’affichage à 150 % reste disponible séparément et s’applique automatiquement avec Graphismes PS5 Pro.
- Clavier-souris, Xbox et PlayStation : bascule automatique ou sélection manuelle, indications adaptées, SDL3, vibrations et réglages de `controls-auto.ini`.
- VI Emotes et Menyoo restent facultatifs et indépendants. Aucun de ces modules n’est requis pour utiliser XeFG.
- NVIDIA conserve son moteur VODKA 0.7.5 personnalisé et ses réglages de génération propres. Le nouveau sélecteur AMD 3× n’y apparaît pas.

### Si vous constatez des saccades

Laissez terminer la préparation des shaders. Comparez ensuite le 2× et le 3× sur le même trajet, avec le jeu au premier plan. Si le compteur monte mais que les commandes vous semblent plus lourdes, repassez en 2×. Pour signaler un problème, indiquez la carte, le pilote, la résolution, le profil Series S/X, le mode XeFG et les deux compteurs F8.

Merci aux projets LarpCity, VODKA, VODKA RDNA, LARP AMD, LARP More Better, MFG Unlocker et MinHook, ainsi qu’aux auteurs des contributions référencées ci-dessus. Les sources et instructions de reconstruction sont jointes à la release.
