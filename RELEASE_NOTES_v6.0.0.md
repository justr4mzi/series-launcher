# Series Launcher 6.0.0

**Téléchargement : [Grand.Theft.Auto.VI.exe](https://github.com/justr4mzi/series-launcher/releases/download/v6.0.0/Grand.Theft.Auto.VI.exe)** · La mise à jour depuis la 5.5.1 peut aussi utiliser le correctif différentiel.

- **AMD** : Hustler réutilise la collecte et le paquet `render-series-3.pack` quand seul le moteur change.
- **NVIDIA** : Tequila démarre par défaut. L’ancien moteur reste disponible dans **Paramètres → Graphismes** et prend le relais en cas de sortie 76. Les contrôles NVIDIA ont été effectués en simulation ; la validation en jeu sur GeForce reste à faire.
- **Manette** : correctif des vibrations en voiture sur les deux nouveaux moteurs, avec une intensité Xbox de 45 %.
- **Mods** : Radio 11, Ambiance Vice City 4 et reprise des réglages.

Prévois **9 Gio sur AMD** ou **11 Gio sur NVIDIA**. Les sauvegardes sont copiées avant le premier démarrage du nouveau moteur.

## Comparatif historique : 5.5.0 et première version de Hustler

Ces relevés précèdent le remplacement de la DLL AMD et du paquet de rendu. Ils ne mesurent pas les performances de la version actuelle.

**Sur ce trajet manuel, la 5.5.0 affiche 4,51 images par seconde de plus. Hustler réduit les longues saccades : 12 intervalles de plus de 50 ms contre 32, aucun au-delà de 70 ms.** Les deux sessions se sont terminées normalement.

| Mesure à l’écran sur 180 s | AMD 5.5.0 | Hustler 6.0.0 | Écart Hustler |
|---|---:|---:|---:|
| Images par seconde, génération comprise | 61,30 | 56,79 | −7,36 % |
| Temps moyen entre images | 16,31 ms | 17,61 ms | +7,94 % |
| 95e centile | 25,31 ms | 29,58 ms | +16,87 % |
| 99e centile (seuil du pire 1 %) | 35,80 ms | 37,55 ms | +4,89 % |
| Intervalle maximal | 153,26 ms | 69,44 ms | −54,69 % |
| Plus de 30 ms | 222 | 485 | +118,47 % |
| Plus de 40 ms | 78 | 62 | −20,51 % |
| Plus de 50 ms | 32 | 12 | −62,5 % |
| Plus de 70 ms | 7 | 0 | −100 % |
| Plus de 100 ms | 1 | 0 | −100 % |

**Conditions.** Radeon RX 6700 XT, Ryzen 5 5600, plein écran 1080p natif, Series X, Maximal, distance 150 %, FSR 4.1.2, 30 FPS natifs et XeFG 3× (cible 90 FPS), sans Menyoo. Deux copies de la même sauvegarde, une conduite manuelle par moteur sur des trajets approximativement similaires. La référence est la 5.5.0, pas la 5.5.1.

**Méthode.** Capture des horodatages des images du bureau Windows par FFmpeg `ddagrab`, doublons désactivés. Les FPS correspondent à 1 000 divisé par le temps moyen en millisecondes. Même fenêtre centrale de 1 min 30 à 4 min 30 après chaque lancement pour écarter le démarrage et la fermeture. Tous les intervalles positifs de cette fenêtre sont inclus, même les plus longs. Le relevé du premier plan était peu fiable sur la 5.5.0 ; les horodatages seuls ne permettent pas d’identifier chaque menu éventuel. En élargissant à 1 min–4 min 40, la tendance reste la même : 60,91 contre 56,06 FPS. L’écart moyen de 1,30 ms dépasse le seuil d’égalité fixé à 0,7 ms. Un seul passage par moteur ne permet pas de généraliser.

**Régularité et latence.** Le 3× est actif dans les deux journaux. Les intervalles de plus de 30 ms sont plus fréquents sur Hustler (4,75 % contre 2,01 %), surtout sur la dernière minute. Les intervalles de plus de 50 ms sont moins fréquents. Les relevés du moteur indiquent environ 20,6 FPS natifs sur la 5.5.0 et 20,1 sur Hustler. Les horodatages du bureau ne mesurent ni le délai entre la manette et l’écran, ni la qualité visuelle des images interpolées.

**Limite de stabilité.** Le test automatisé distinct, sans génération d’images, n’a pas abouti sur Hustler : des erreurs d’accès mémoire `0xc0000005` sont apparues pendant le trajet. La cause reste à déterminer. Aucune mesure interrompue n’entre dans le tableau.

## AMD : premier lancement de Hustler

Prévois **15 à 25 minutes**, une connexion Internet, 6 Gio libres pour le cache et 3 Gio pour le moteur. Utilise un processeur AVX2, le runtime Visual C++ x64 et Windows 11 24H2 ou plus récent. Sur les systèmes plus anciens, vérifie les prérequis du mode développeur. Le lanceur ne modifie pas ces paramètres Windows.

1. Clique sur **Jouer**. Le lanceur copie les deux emplacements de sauvegarde dans `auto-backups/avant-hustler`, construit le programme local à partir de ton jeu et télécharge l’archive CoinToss (682 Mo, reprise et contrôle SHA-256). Il en extrait uniquement les deux fichiers de rendu.
2. Dans la petite fenêtre 1280 × 720, **charge ta partie**. La collecte utilise une copie de tes données et se ferme automatiquement. Le lanceur optimise ensuite le rendu pour ta Radeon. Si cette optimisation échoue, il te prévient et utilise les fichiers de base.
3. Laisse la compilation terminer. Une relance automatique est normale. Les lancements suivants réutilisent le paquet préparé. Les vidéos de démarrage sont conservées.

F8 affiche le panneau à gauche. F7 reste disponible pour Menyoo. F9 et F10 sont inactifs sur AMD. L’option grandes pages reste disponible sur NVIDIA.

Hustler et Tequila intègrent le correctif des vibrations en voiture. Les vibrations Xbox via XInput restent à 45 %. Les manettes PlayStation conservent leurs réglages. Sur AMD, le lanceur attend la fin du processus, environ trois secondes après la fermeture de la fenêtre, avant d’autoriser une relance.

## NVIDIA, couleurs et radio

Tequila prépare ses fichiers localement (11 Gio libres, 30 minutes ou plus). En cas d’incompatibilité signalée par le code 76, l’ancien moteur prend le relais. Il reste sélectionnable dans les réglages et sert pour le 3× hors RTX 50. Le nouveau moteur utilise DLSS sur RTX et FSR sur GTX. Test sur carte NVIDIA en attente.

Ambiance Vice City 4 reprend le choix de couleurs enregistré. Radio 11 migre les réglages des versions 8, 9 et 10. VI Emotes garde son propre profil VISE 0.6.2 sans radio ni couleurs. Sur les nouveaux moteurs, F8 ouvre le panneau à gauche et F7 reste libre pour Menyoo.

Crédits : Bogdy 3.2.0 Deluxe pour AMD ; Tequila et Darner pour NVIDIA. Les correctifs et les polices accompagnent les sources dans `moteurs/`.

## Nettoyage

Examine la liste et les tailles avant de confirmer. Elle inclut les anciens moteurs, caches, rapporteurs et téléchargements de mods. Les anciens éléments AMD restent protégés jusqu’à la fermeture normale d’une première session Hustler. Les profils actifs et les migrations encore nécessaires sont conservés.

## Téléchargement et sources

Télécharge `Grand.Theft.Auto.VI.exe` ou utilise la mise à jour depuis la 5.5.1. `from-5.5.1.sld` est destiné au lanceur. Vérifie les fichiers avec `SHA256SUMS.txt`. Les sources Hustler AMD beta 7.1 et le correctif `series-launcher.patch` sont fournis sous GPL-3.0. Les instructions figurent dans [BUILD.md](https://github.com/justr4mzi/series-launcher/blob/v6.0.0/BUILD.md).
