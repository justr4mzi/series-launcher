## Series Launcher 3.0

Téléchargez **Grand.Theft.Auto.VI.exe** ou utilisez la mise à jour du lanceur. Cette version Windows x64 nécessite une installation du jeu déjà présente sur le PC. Elle ne contient ni le jeu, ni les médias du jeu, ni un client de téléchargement.

### Avant la mise à jour

- **AMD Radeon :** le moteur 1441 nécessite un processeur x86-64-v3 (dont AVX2, BMI2 et FMA). En cas d’incompatibilité, conservez la [version 2.0.1](https://github.com/justr4mzi/series-launcher/releases/tag/v2.0.1).
- **NVIDIA GeForce :** moteur adapté à partir de VODKA 0.9.0. Les RTX 50 utilisent DLSS et Reflex. Les autres GeForce utilisent FSR et peuvent activer XeFG.
- **Intel :** moteur 0.7.5 et cache séparé. Le multiplicateur disponible dépend du matériel et du pilote.

### Réglages

- Choisissez Series S ou Series X et, en sortie 1920 × 1080, cochez **1080p natif** pour demander le rendu à cette résolution. Le moteur peut revenir au mode Qualité si les ressources nécessaires ne sont pas disponibles.
- Limitez les FPS réels à 20 ou 30 indépendamment de la génération d’images. Le 2× reste le choix par défaut ; le 3× est expérimental. **F8** affiche les performances. Le menu F10 est désactivé.
- Réglez la distance à 100 % ou 150 %. **Graphismes PS5 Pro** impose 150 %. Sur AMD, **Vice City Neon** est facultatif en SDR.
- La sensibilité par défaut passe à **0,30**. Les réglages personnalisés sont conservés. Pour adopter la nouvelle valeur, ouvrez les options de souris puis choisissez **Valeurs par défaut**.
- Le menu **⋯** propose Menyoo DX12 3.3.4 (**F7**) et VI Emotes 1.1. Ces modules facultatifs sont téléchargés séparément. Si Windows bloque un module, laissez-le désactivé.

### Validation

Les contrôles automatisés couvrent les réglages, les profils simulés, l’extraction des moteurs et l’installation isolée des modules. Le moteur AMD prépare des blocs mémoire au chargement pour limiter les allocations en conduite. Le gain en conduite reste à confirmer. Cette version n’a pas été testée en jeu sur une carte NVIDIA ou Intel.

Les archives de sources et `SHA256SUMS.txt` accompagnent l’exécutable.
