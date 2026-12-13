## RX 7900 : protection étendue aux variantes de ray tracing

Sur RX 7900 XT, la v1.4.8 a de nouveau rencontré une erreur interne du pilote (`0x887A0020`) pendant la préparation des shaders. Le rapport automatique montre que les huit compilations actives concernaient des variantes d’ombres différentes des huit protégées jusque-là. Aucun démarrage de FSR ni aucune présentation XeFG n’apparaît avant cette erreur.

Sur les Radeon Navi 31 (`1002:744C`), le moteur identifie désormais les remplacements de calcul qui déclarent des structures de ray tracing à partir des fichiers `.compute.views`. Les 64 programmes concernés, dont les variantes distantes et par tuiles, passent par la file protégée. Les autres compilations restent parallèles, avec jusqu’à huit threads selon la configuration.

Le réglage est automatique. FSR 4.1.2, XeFG 2×, les résolutions et les réglages graphiques sont conservés. Aucun shader n’est supprimé et il n’est pas nécessaire de vider le cache.

## Vérifications

- 794 tests GPU et 505 tests HLE réussis, ainsi que les tests de shaders et le contrôle matériel D3D12.
- Sur RX 6700 XT avec la protection activée, les 64 variantes ont été préparées sans chevauchement après retrait de leurs 61 entrées distinctes dans une copie du cache. Les 16 identifiants relevés dans les deux groupes de crashs sont couverts. Les fichiers de shaders restent identiques à ceux de la v1.4.8.
- Chargement du monde et sortie normale en 1080p natif avec FSR 4.1.2 et XeFG 2×. La disparition du crash reste à confirmer sur la RX 7900 XT concernée.
