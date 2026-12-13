## NVIDIA : VODKA 0.7.0 personnalisé pour Series Launcher

Le moteur NVIDIA passe de VODKA 0.6.3 à [VODKA 0.7.0](https://github.com/skuza-oss/vodka/releases/tag/v0.7.0). La mise à jour concerne le moteur et ses shaders. L’interface et les profils Series S et Series X restent ceux de Series Launcher.

- **Ombres et reflets** : corrections des colonnes et blocs dans les ombres locales, des reflets striés en éclairage indirect Ultra et de la couverture de l’éclairage indirect jusqu’en 4K native.
- **RTX 50** : variante de shader d’ombres moins gourmande en mémoire pendant la compilation. Réduction du travail répété lors de la préparation des pipelines et de l’enregistrement des commandes.
- **Mémoire et chargement** : ajustement de la compilation en arrière-plan selon la mémoire libre, réutilisation des tampons par taille et limitation des attentes lors des transferts.
- **Sauvegardes** : écritures en arrière-plan dans l’ordre des demandes, validation après écriture, meilleure prise en charge des anciens emplacements et des erreurs de migration.
- **Contrôles** : pressions partielles indépendantes des gâchettes au clavier, commandes de pilotage et indications de conduite adaptées aux touches configurées. Meilleure prise en charge des manettes PlayStation en présence d’une autre manette inactive et routage des vibrations vers une seule manette.
- **Intégration Series** : bascule automatique des icônes déjà affichées, modes manuels, sensibilité de visée, sélection de la carte, second emplacement de sauvegarde et préréglage « Graphismes maximaux » conservés.

**Conservez le cache NVIDIA** : certaines traductions de shaders seront refaites au premier lancement. Les pipelines compatibles du pilote peuvent être réutilisés.

## AMD : adaptations ciblées au moteur Series / LarpCity 1.3.1

La branche AMD conserve le traducteur Series, ses correctifs RX 6000, les shaders de la v1.4.5 et XeFG natif 2× avec composition automatique de l’interface.

- **Tampons temporaires** : réutilisation séparée des blocs de 256 Kio et 4 Mio, dans une réserve commune de 128 Mio. Restitution groupée et libération hors verrou.
- **Transferts simultanés** : un seul agrandissement du tas d’envoi à la fois, nouvelle recherche d’espace après attente et solution de repli après deux secondes.
- **Petites écritures** : traitement direct des paires et recherche limitée aux écritures utiles pour chaque portion de transfert. La dernière écriture reste prioritaire.
- **Textures** : choix de blocs de 32, 64 ou 128 Mio selon le budget vidéo et la marge disponible, sans baisser le détail des textures.
- **Descripteurs** : correction d’un faux manque de place lorsqu’une plage libre traverse le curseur de recherche.
- **Vues mémoire** : index par zones de 1 Mio pour cibler les vues touchées par une modification et stockage compact des emplacements partagés.
- **Copies** : traitement en une passe des zones mémoire occupées par des écritures GPU, au lieu de les recopier et de les trier pour chaque demande.
- **Files GPU** : moins d’allocations pour suivre les lectures et écritures, fusion sur place des plages et recherche plus rapide des conflits entre graphismes et calcul.
- **Synchronisation Radeon** : réaffectation des tuiles après les copies et signalement des retraits sur les tampons de géométrie encore utilisés.
- **Compilation** : pile Windows de 8 Mio par thread de compilation et adaptation du nombre de threads à la RAM libre au démarrage, avec un maximum automatique de huit sur AMD.
- **Manettes** : ajout de SDL 3.4.20 et de sa licence dans le paquet AMD pour éviter un repli involontaire sur XInput. XInput reste disponible si SDL ne peut pas démarrer.

Les références des adaptations sont dans `docs/kbm-port.md` après application du patch de l’archive AMD.

## Mesures et vérifications

RX 6700 XT, Ryzen 5 5600, Series S en 1920 × 1080 natif, limite de 30 FPS, sans génération d’images. Même copie de sauvegarde et mêmes mouvements de caméra. Fenêtre PresentMon de 75 secondes, de 110 à 185 secondes après le lancement.

| Version | FPS moyens | 1 % low | 0,1 % low | Temps d’image p99 | Intervalles > 50 ms |
|---|---:|---:|---:|---:|---:|
| 1.4.5, second passage | 25,01 | 19,86 | 18,54 | 48,80 ms | 8 |
| 1.4.6, paquet avec SDL | 25,98 | 20,70 | 18,03 | 45,98 ms | 5 |

Sur ces deux passages consécutifs à cache chaud : **+3,9 % en moyenne et +4,2 % en 1 % low**. Le 0,1 % low recule de 2,8 %. Le premier passage de la 1.4.5 donnait 22,22 FPS et 17,18 en 1 % low. Le cache de streaming a évolué entre les essais et la charge de la scène varie : ces chiffres ne garantissent pas un gain sur chaque configuration.

- Les deux passages comparés ont retrouvé 19 447 shaders en cache, sans échec de recherche. Le test D3D12 a confirmé que la conversion des textures sur GPU correspond octet pour octet au résultat CPU.
- Essai séparé avec XeFG : le SDK a confirmé deux images présentées pour un multiplicateur de deux. Le journal confirme le chargement de SDL 3.4.20. Le branchement de manettes physiques en cours de jeu reste à vérifier.
- Tests unitaires : 1 296 réussis sur la branche AMD et 1 000 sur la branche NVIDIA. Le moteur NVIDIA a été compilé et testé sans carte NVIDIA physique ; ses performances en jeu restent à mesurer.
