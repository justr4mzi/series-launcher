## Series Launcher 2.0.1 — Option 3× sur AMD, NVIDIA et Intel

La 2.0.0 limitait la case XeFG 3× aux Radeon identifiées `1002:73DF`. La 2.0.1 retire cette restriction dans le lanceur **et** le moteur. Le 3× reste facultatif et le 2× reste le choix par défaut.

### Activer le 3×

1. Installez la mise à jour et sélectionnez votre carte dans les réglages.
2. Sur Radeon, GeForce hors RTX 50 ou Intel, activez **XeFG** puis cochez **XeFG 3× natif (expérimental)**. Sur RTX 50, utilisez **Génération DLSS 3×**.
3. Enregistrez puis relancez le jeu. Aucun menu supplémentaire, aucune intervention sur Retour arrière. Pour revenir au 2×, décochez la case 3×.

### Ce qui change selon la carte

- **AMD Radeon** : le 3× n’est plus réservé à la RX 6700 XT. Les réglages de calcul parallèle et de mémoire spécifiques à certains GPU restent ciblés.
- **NVIDIA GeForce hors RTX 50** : le moteur VODKA demande deux images interpolées à XeFG et active l’adaptateur de cadence dans le profil 3×. Ce profil est séparé du 2×.
- **GeForce RTX 50** : le choix 2×/3× reste géré par DLSS avec Reflex, sans deuxième générateur.
- **Intel** : détection dans le lanceur, cache séparé et utilisation des capacités natives du SDK XeFG, sans adaptateur de déverrouillage.
- **PC avec plusieurs GPU** : le lanceur affiche les cartes détectées, y compris plusieurs modèles d’une même marque. VODKA utilise le même ordre de sélection DXGI que le lanceur.

### Compatibilité et performances

La présence de la case signifie que le lanceur peut demander le 3×. Le matériel, le pilote et le SDK doivent encore accepter la génération. Si seul le 2× est disponible, le moteur peut limiter le multiplicateur à 2×. Si XeFG lui-même ne démarre pas, le jeu peut fonctionner sans interpolation.

Utilisez **F8** pour comparer les FPS moteur et les images présentées. Avec 25 FPS moteur, environ 75 images présentées par seconde indiquent un rapport proche de 3×. Cela ne triple pas la fréquence de simulation. Le 2× peut rester préférable pour la réactivité ou en cas d’artefacts.

Le 3× de la 2.0.0 a été mesuré en jeu sur RX 6700 XT. L’activation sur les autres modèles est expérimentale : les contrôles du lanceur sur des profils simulés ne remplacent pas un essai matériel. Les [mesures de la 2.0.0](https://github.com/justr4mzi/series-launcher/releases/tag/v2.0.0) ne sont pas des prévisions pour les autres cartes.

### Mise à jour

Utilisez la mise à jour intégrée ou téléchargez **Grand.Theft.Auto.VI.exe**. Gardez vos sauvegardes, réglages et caches. Les archives de sources et `SHA256SUMS.txt` sont fournies séparément.
