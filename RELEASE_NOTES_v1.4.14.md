## Series Launcher 1.4.14 — CPU, mémoire et VI Emotes 1.1

### AMD et NVIDIA

- Les lectures de mémoire du jeu utilisent un emplacement par thread quand la zone est stable. En cas de changement de mappage ou de saturation, le moteur revient au verrou partagé.
- Le moteur réutilise la liste des files d’attente et évite de parcourir les textures en attente tant qu’aucune ne peut être libérée.

### NVIDIA

- Le moteur peut ramener le budget de streaming vers sa cible même si de nouvelles demandes restent refusées. Sous pression RAM, il restitue progressivement les tampons de lecture inutilisés.
- Moins d’allocations temporaires lors des transferts et des lectures du cache. Les conversions simultanées sous Windows conservent le premier résultat complet.
- Accès groupés aux descripteurs et correction du préchargement de certaines variantes d’ombres.

### [VI Emotes 1.1](https://github.com/skicarver522/VI-Emotes/releases/tag/v1.1) — facultatif

118 emotes, dont BIRDBRAIN, Miku Miku et Peko Rap. La musique et les animations se mettent en pause ensemble. Maintenir **B** au clavier ou **gauche sur la croix directionnelle** pour ouvrir la roue, puis **R**, **Carré** ou **X** pour se débloquer. Le mode Party peut solliciter fortement le CPU avec beaucoup de PNJ.

L’option reste désactivée par défaut. Premier téléchargement avec VISE 0.6.2 : environ 507 Mo. Menyoo reste indépendant.

### Origine et validation

Ports sélectifs de propositions ouvertes sur [VODKA](https://github.com/skuza-oss/vodka/pulls), adaptés aux moteurs Series :

- AMD et NVIDIA : KurepaBoss [#3431](https://github.com/skuza-oss/vodka/pull/3431), hodenbaer [#3434](https://github.com/skuza-oss/vodka/pull/3434) et [#3477](https://github.com/skuza-oss/vodka/pull/3477).
- NVIDIA : fantastic-candy [#3405](https://github.com/skuza-oss/vodka/pull/3405), [#3411](https://github.com/skuza-oss/vodka/pull/3411), [#3427](https://github.com/skuza-oss/vodka/pull/3427) ; KurepaBoss [#3432](https://github.com/skuza-oss/vodka/pull/3432) ; hodenbaer [#3457](https://github.com/skuza-oss/vodka/pull/3457), [#3461](https://github.com/skuza-oss/vodka/pull/3461), [#3471](https://github.com/skuza-oss/vodka/pull/3471), [#3486](https://github.com/skuza-oss/vodka/pull/3486) ; HombaGay420 [#3521](https://github.com/skuza-oss/vodka/pull/3521).

Validation logicielle hors jeu. Aucun benchmark de cette version ni essai sur carte NVIDIA. Les gains en FPS et en fluidité restent à mesurer.
