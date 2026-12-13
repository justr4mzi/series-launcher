## RX 7900 : compilation prudente après une erreur du pilote

Deux démarrages sur RX 7900 XT se sont terminés avec l’erreur interne du pilote `0x887A0020` alors que huit pipelines d’ombres étaient en préparation. XeFG attendait encore ses premières images.

Sur les Radeon Navi 31 (`1002:744C`), le lanceur active **Compilation prudente RX 7900** si la dernière erreur du journal local date de moins de sept jours et correspond à ce code. La préparation des pipelines utilise alors un seul thread de compilation avec une pile de 32 Mio. Le chargement peut prendre plus de temps. Aucun shader n’est exclu, le cache est conservé et XeFG 2× reste disponible.

Si le journal a été supprimé ou si le problème revient plus tard, la case est accessible dans les réglages graphiques sur ces cartes. Elle permet aussi de rétablir la compilation habituelle.

## Rapports automatiques

- Le rapport distingue le code de sortie du moteur de la raison DXGI du pilote, même quand Windows répartit son message sur deux lignes.
- Le superviseur recoupe le journal de la session avec le processus du jeu et distingue la compilation initiale de l’apparition de la fenêtre.
- Quand le moteur les indique, le rapport inclut le nombre de threads de compilation, la mémoire vidéo, la résolution, l’état de XeFG, les indices DRED et les identifiants des shaders de calcul en préparation ou refusés. Ces identifiants servent au diagnostic ; ils ne prouvent pas qu’un shader particulier est défectueux.
- Les journaux bruts, chemins, adresses mémoire et sauvegardes restent sur le PC. Les versions précédentes peuvent toujours envoyer leurs rapports.

Les deux journaux à l’origine du correctif ont été rejoués avec le nouveau lecteur. Sur RX 6700 XT, les huit pipelines concernés ont été reconstruits à partir d’une copie du cache dont ces huit entrées avaient été retirées. Un essai en jeu a également confirmé le fonctionnement de XeFG 2× avec le mode de compilation prudente. La résolution du plantage sur RX 7900 XT reste à confirmer sur la carte concernée.
