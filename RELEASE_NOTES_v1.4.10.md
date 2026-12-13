## Radeon : correction de trois shaders d’ombres

Sur RX 7900 XT avec le pilote Windows `32.0.32029.2010`, la v1.4.9 a permis d’isoler une erreur `0x887A0020` alors que seul `1250dc0656b3c091` était encore en compilation. La sérialisation des tâches ne suffisait donc pas.

Cette version intègre le [correctif LarpCity #6475 de Nilo Silva](https://github.com/larpcity/larp/pull/6475), lié au [signalement #6442](https://github.com/larpcity/larp/issues/6442). Il retire 24 directives `[noinline]` de trois shaders d’ombres afin que le compilateur intègre les fonctions directement à leur point d’appel. Les trois programmes concernés sont `1250dc0656b3c091`, `fb515ca95d694c18` et `ffd9788ba9fec033`.

- Retour à la compilation parallèle habituelle, y compris pour les 64 variantes auparavant mises en attente.
- Conservation des calculs d’ombres, de Wave32, des opérations 16 bits, de FSR 4.1.2 et de XeFG 2×.
- Mise à jour automatique des shaders concernés sans suppression manuelle du cache. Aucun réglage à modifier.

## Vérifications

- 791 tests GPU et 505 tests HLE réussis, ainsi que les tests de shaders et le contrôle matériel D3D12.
- Vérification des six fichiers DXIL reconstruits (deux tailles de heap par shader) : aucune directive `noinline` restante et 36 requêtes de ray tracing par programme.
- RX 6700 XT, copie du cache existant : seuls les trois pipelines concernés ont été reconstruits. Au lancement suivant, réutilisation du cache avec huit threads, chargement du monde en 1080p natif, FSR 4.1.2 et XeFG 2× confirmés, sortie normale.

La correction reste à confirmer sur la RX 7900 XT qui a produit le rapport.
