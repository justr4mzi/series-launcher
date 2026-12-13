## RX 7900 : protection ciblée pendant la compilation des ombres

Deux démarrages sur RX 7900 XT se sont terminés avec l’erreur interne du pilote `0x887A0020` alors que huit pipelines d’ombres étaient en préparation. XeFG attendait encore ses premières images.

Sur les Radeon Navi 31 (`1002:744C`), **Compilation prudente RX 7900** est activée par défaut dès le premier démarrage. Seules les huit variantes d’ombres concernées sont préparées une par une. Les autres pipelines continuent à se compiler en parallèle, avec jusqu’à huit threads selon le processeur et la mémoire disponible. Aucun shader n’est exclu, le cache est conservé et XeFG 2× reste disponible.

Pour retrouver l’ordonnancement de la v1.4.6 sur ces cartes, décochez la case dans les réglages graphiques. Les autres cartes conservent leur mode de compilation habituel.

## Rapports automatiques

- Le rapport distingue le code de sortie du moteur de la raison DXGI du pilote, même quand Windows répartit son message sur deux lignes.
- Le superviseur recoupe le journal de la session avec le processus du jeu et distingue la compilation initiale de l’apparition de la fenêtre.
- Le lanceur interroge directement l’adaptateur graphique pour obtenir la version du pilote. Le rapport indique aussi, quand ces données sont disponibles, la durée de la session, les résolutions de rendu et de sortie, la mémoire vidéo, le nombre de threads, l’état de la protection des ombres, du cache et de XeFG, ainsi que les indices DRED.
- Les identifiants des shaders de calcul en préparation sont distingués de celui que le pilote a refusé. Ils servent au diagnostic et ne prouvent pas qu’un shader particulier est défectueux.
- Les journaux bruts, chemins, adresses mémoire et sauvegardes restent sur le PC. Les versions précédentes peuvent toujours envoyer leurs rapports.

## Vérifications

- Les deux journaux ont été rejoués avec le nouveau superviseur et un collecteur local. Les deux rapports ont retrouvé le code `0x887A0020` et la même signature.
- Sur RX 6700 XT, avec une copie du cache dont seules les huit entrées concernées avaient été retirées, la préparation a pris **10,4 s** avec la protection ciblée contre **37,3 s** avec le prototype à un seul thread. Mesure du démarrage des threads à la fin de la file, un essai par configuration. Ce n’est pas une comparaison avec la v1.4.6 ni un premier démarrage à cache vide.
- Essai en jeu sur RX 6700 XT, Series S en 1080p natif, protection activée et XeFG 2× confirmé : chargement du monde après 66,4 s (66,6 s avec le prototype). Sur la fenêtre de 110 à 185 s, PresentMon a mesuré 47,2 FPS en moyenne et 18,5 FPS en 1 % low, images générées comprises. Sortie normale du jeu.
- 793 tests GPU et 505 tests HLE réussis, ainsi que les tests des shaders et le contrôle matériel D3D12 du décodage des textures. La résolution du plantage sur RX 7900 XT reste à confirmer sur la carte concernée.
