## RX 7900 : démarrage automatique

Sur la RX 7900 XT concernée, la v1.4.7 s’est arrêtée avec `0xC0000409`. Le journal indique une panique Rust (`panic in a function that cannot unwind`). À cet instant, une variante d’ombres était en préparation et FSR 4.1.2 commençait à créer son contexte. Le journal ne permet pas de désigner l’un des deux comme cause certaine.

- Les Radeon Navi 31 (`1002:744C`) utilisent automatiquement le profil de compatibilité. La case de la v1.4.7 disparaît, y compris si elle avait été décochée.
- Les tâches ordinaires de préchargement restent parallèles, avec jusqu’à huit threads. Le moteur réserve les huit variantes d’ombres pour la fin de la file. Si le jeu en demande une plus tôt, elle attend que les autres compilations des workers se terminent. Aucune variante n’est supprimée.
- FSR 4.1.2 et XeFG 2× sont conservés. Aucun nettoyage du cache n’est nécessaire.

## Rapports automatiques

En cas d’arrêt anormal, le superviseur croise le journal du moteur et `crashes.log` avec l’heure et le processus de la session. Il peut ainsi remonter une panique Rust même sans erreur DXGI, les exceptions, les étapes de FSR et les shaders encore en préparation. Le moteur AMD enregistre aussi la pile d’appels lors d’une panique.

Le rapport transmet une chronologie filtrée des 72 derniers événements techniques reconnus, les types d’erreurs, jusqu’à 32 positions relatives dans des modules connus et la famille du module signalé par Windows si disponible. Les fichiers bruts, chemins locaux, adresses mémoire absolues et sauvegardes restent sur le PC.

## Vérifications

- 793 tests GPU et 505 tests HLE réussis, ainsi que les tests des shaders et le contrôle matériel D3D12. Les 261 fichiers de shaders AMD et le paquet NVIDIA sont identiques à ceux de la v1.4.7.
- Rejeu des trois sessions avec le superviseur et un collecteur local : les deux erreurs `0x887A0020` sont regroupées ; la panique Rust est distinguée et conserve le contexte de compilation.
- La disparition du crash sur la RX 7900 XT reste à confirmer sur cette carte.
