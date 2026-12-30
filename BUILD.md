# Construire et publier une version

## Assemblage 6.3.1

Le lanceur embarque `moteurs.json`. Publier les ZIP indiqués dans ce manifeste avec la version GitHub avant de la rendre publique. Vérifier ensuite les tailles et les SHA-256 depuis les adresses du manifeste. Pour chaque moteur inchangé, conserver son adresse `v6.3.1` lors des versions suivantes. Les profils utilisent la taille et les 32 premiers caractères du SHA-256 comme en 6.3.0.

Tequila 1.0.0 (recompdev, GPL-3.0) : correctif `moteurs/nvidia/series-launcher.patch`, SHA-256 `465bfeba3e971406f11af445887b2e78d5f307891dfd617c64ff5590301ccb23`.

Extraire `tequila-sources.zip` (recompdev/tequila, tag `v1.0.0`, commit `e5ae11a553eb8b06925acf306d99958245f9bce5`). À la racine des sources extraites, appliquer `git apply chemin/tequila-series-launcher.patch`. Ce fichier est identique au correctif de `moteurs/nvidia`. Le fichier `series-launcher.patch` à la racine du dépôt concerne AMD.

VISE 1.2.2 (MIT) accompagne la radio, les couleurs, ExtendedShops 1.3.4 (iMex6K) et les textures de KZIOX Real 3.2 (Kziox). VI Emotes garde VISE 0.6.2. ExtendedShops se télécharge chez l’auteur et KZIOX s’installe depuis le ZIP du joueur. Exclure leurs archives et leurs fichiers des distributions et du dépôt.

Utiliser le SDK .NET 8 x64 sous Windows. Le moteur AMD fourni est basé sur Hustler AMD 1.1, compilé avec Rust 1.98.1, sans PGO. Le correctif GPL-3.0 se trouve dans `moteurs/amd/series-launcher.patch`. Pour consulter les sources modifiées, extraire `Hustler-AMD-1.1-Vice-source.zip` et appliquer le patch à la racine de `hustler-amd-1.1` avec `git apply -p1 --exclude="*.ico" --exclude="*.ttf" --exclude="*.dxil" chemin/series-launcher.patch`. Le patch décrit les différences binaires sans inclure leurs octets. Copier le contenu de `moteurs/amd/binaires/` de l’archive jointe à la racine de l’arborescence extraite (icône, polices et shader).

Crédits : CoinTosser et Macko (Hustler AMD), skuza (VODKA), Darner et Avngr001, PandaChanMan, relaymlg, Baphomet's agent, thelunt, RYUKI.

Garder `pipelines.bin` à côté de `make-pack.exe`. Le lanceur utilise directement le dossier du jeu. Conserver Radio 11 et utiliser Ambiance Vice City 6 (165 888 octets, SHA-256 `a2c5498b688b5a7338ea542e1d3e7443674c712be627d18f41fed6dbe3eb0568`). Ne recompiler ni les moteurs ni les ASI.

Utiliser sans recompression les archives fournies : `moteur-amd.zip` (82 254 506 octets, SHA-256 `ad803f9df49e58397c42d9d1705663f990dd41687036adfd66b03579784da18a`) et `moteur-nvidia.zip` (229 074 454 octets, `5e3db0071c4a8df5ae5732e17778e013e91c5e368828fe81b32361d2a41d1772`). Les correctifs GPL-3.0 et les polices sont dans `moteurs/amd` et `moteurs/nvidia`. Exclure les données de jeu, les mods, `hustler.exe` et les paquets de rendu générés. Pour XeFG 3×, fournir `SeriesNativeMfg.dll`, `SeriesVodkaMfg.dll`, `MinHook-LICENSE.txt` et `MFG-Unlocker-LICENSE.txt` sous `obj/native`.

```powershell
$options = @('-c','Release','-r','win-x64','--self-contained','true','-m:2','-p:PublishSingleFile=true','-p:IncludeNativeLibrariesForSelfExtract=true','-p:EnableCompressionInSingleFile=true')
dotnet publish observer/CrashObserver.csproj @options -o obj/observer-windows
dotnet publish Launcher.csproj @options -p:NativeMfg=true "-p:CrashObserverBundle=$PWD\obj\observer-windows\SeriesLauncher.CrashObserver.exe" -o bin/series-6
$env:SERIES_TEST_PACKAGES = "C:\chemin\moteurs-6.3.1" # les deux ZIP et moteurs.json
dotnet run --project tests/packages -c Release -- $env:SERIES_TEST_PACKAGES "$env:TEMP\moteurs-$([Guid]::NewGuid())"
dotnet run --project tests/cache -c Release
dotnet run --project tests/hustler -c Release -- "bin/Release/net8.0-windows/win-x64/Grand Theft Auto VI.dll"
```

Le test hors jeu accepte les chemins des ASI radio 8 à 11 en arguments supplémentaires. Les ressources graphiques facultatives et les propriétés de l’installeur sont décrites plus bas. Utiliser `tools/make_delta.py` avec l’EXE 6.3.0, puis `tests/update` avec l’ancien EXE, le delta et le nouvel EXE.

## Assemblage 5.5.1 (historique)

Partir du tag `v5.5.1` et des deux archives moteur AMD et NVIDIA de cette version. Suivre leurs instructions de compilation et conserver les catalogues, shaders de remplacement et identifiants de compatibilité de la 5.5.0. Vérifier les exports `series_pad_read`, `series_pad_hold` et `series_pad_press` avec `dumpbin /exports` sur les deux moteurs. Le correctif AMD de [xSavunBeyHD, PR 35](https://github.com/VGLALALA/vodka-rdna/pull/35), GPL-3.0-or-later, est déjà appliqué dans `poolheap.rs` et `pipeline/manifest.rs`.

Intégrer tels quels les deux ASI à la racine du projet. Vérifier avant et après publication :

| Fichier | Octets | SHA-256 | Sources |
|---|---:|---|---|
| `ambiance_vice_city.asi` | 161 792 | `c1e7650e0f582a8b380bc43b786cca729e7a701c15cd4e63620750887686414f` | `ambiance-vice-city-sources.zip` (GPL-3.0-or-later) |
| `spotify_radio.asi` | 3 607 040 | `57596688d01853dd4a9a96a92048b8145a34b161be2e8239ef188c0066d0671d` | `spotify-radio-sources.zip` |

VISE 0.9.5 est installé à la demande. Le profil réservé aux couleurs est distinct du profil radio. Vérifier `plugins/ambiance_vice_city.ini` : `mode=0` (origine), `1` (Nights), `2` (Neon), `3` (Hybride). Pour le correctif différentiel, utiliser l’EXE public 5.5.0 comme base et vérifier la reconstruction intégrale avec `tests/update`.

## Assemblage 5.0.3

Utiliser les sources 5.0.3 des trois moteurs. Pour AMD et NVIDIA, conserver dans chaque ZIP le dossier `pipelines-list` du paquet AMD 5.0.2 (`created-pipelines.bin` et `quad-pipelines.txt`). Il contient les descriptions de rendu communes, sans les shaders du jeu ni les résultats compilés du pilote. Pour tester la lecture avec le moteur NVIDIA, définir `SERIES_CATALOG_TEST` sur ce dossier puis exécuter `cargo test --release --locked -p larp-gpu --lib series_catalog`.

Sur NVIDIA, le lanceur passe `LARP_SERIES_GRAPHICS_CATALOG` uniquement à `prepare-shaders --pipelines`. La préparation conserve les traductions existantes et ajoute une passe de création des combinaisons graphiques sur le matériel local. Le changement de catalogue invalide le marqueur de préparation de la 5.0.2 pour ce profil.

Le fichier `spotify_radio.asi` fourni fait 3 598 848 octets (SHA-256 `d0add66db053c8a12e7193f29c1893ced039e5d4d376769a01aa59b6c8c95a61`). Les sources et la licence figurent dans `spotify-radio-sources.zip`. Les moteurs AMD, NVIDIA et Intel doivent chacun exporter `series_pad_read` et `series_pad_hold`.

## Series Launcher 5.0.0

Utiliser le tag `v5.0.0`, les trois archives de moteurs de cette version et leurs instructions `BUILD.txt` ou `SERIES-BUILD.txt`. La procédure d’assemblage reste celle de la 4.0.0. Les neuf shaders Radeon facultatifs sont intégrés dans le binaire AMD. Conserver les six fichiers `shaders/series-481` et le contenu du dossier `shader-replace` de la distribution. Les identifiants de compatibilité des pipelines ne s’appliquent qu’aux sources et dépendances correspondantes. Retirer ces identifiants pour une version modifiant les entrées graphiques.

## Series Launcher 4.1.0

Utiliser le tag v4.1.0 et les trois archives de sources de la même version. Les noms des paquets et les étapes d’assemblage restent ceux de la 4.0.0 ci-dessous. Le moteur AMD fourni est compilé avec le profil PGO existant. Laisser `SERIES_COMPATIBLE_PIPELINE_BLAKE3` non défini : les correctifs de rendu changent la traduction des shaders.

## Series Launcher 4.0.0

Utiliser les outils et l’adaptateur décrits ci-dessous avec les sources du tag v4.0.0. Les archives AMD et Intel contiennent `BUILD.txt`, celle de NVIDIA `SERIES-BUILD.txt`. La compilation AMD accepte un profil LLVM local ; le profil privé de la version distribuée est exclu.

Placer les paquets `amd2305.zip`, `nvidia092.zip` et `intel25.zip` à la racine du projet. Respecter les noms internes de l’étape 3 ci-dessous. Copier le même exécutable AMD dans `obj/native/SeriesNativeX3.exe`. Utiliser la commande de l’étape 4 avec un dossier de sortie distinct. Pour l’installation, ajouter les propriétés `GameInstallManifest`, `GameInstallTorrent` et `TorrentEngineBundle` avec les chemins absolus des ressources correspondantes. Les sources du client sont dans `qbittorrent-nox-sources.zip`. Les médias facultatifs (`PrivateAssets=true`) sont à fournir séparément : `gta.ico`, `poster.jpg`, `logo-download.png`, `trailer.mp4`.

## Series Launcher 3.0 (v3.0.0)

Les instructions suivantes s’appliquent à la 3.0. Les sections antérieures décrivent les anciennes versions.

1. Utiliser .NET 8, Rust 1.98.1 avec la cible MSVC x64 et Visual Studio Build Tools 2022. Construire l’adaptateur selon l’étape 2 de la 2.0.0 avec le `NativeMfg.cpp` du tag **v3.0.0**. Copier aussi `obj/native/SeriesNativeMfg.dll` vers `obj/native/SeriesVodkaMfg.dll`.
2. Décompresser les trois archives de sources dans des dossiers séparés. Suivre leurs fichiers `BUILD.txt`. Utiliser l’empreinte BLAKE3 de la DLL construite à l’étape 1 pour `SERIES_ADAPTER_BUILD_HASH`. Copier le binaire AMD dans `obj/native/SeriesNativeX3.exe`.
3. Créer `amd.zip`, `nvidia.zip` et `intel.zip` à la racine du projet. Placer l’exécutable AMD sous `Grand Theft Auto 6.exe`, les deux autres sous `SeriesLauncher.Vodka.exe`. Conserver les dépendances, notices et shaders de chaque moteur selon `runtime-sha256.txt` dans son archive source. Les deux modes AMD emploient le même binaire. Les fichiers de la distribution Windows peuvent être extraits des ressources de l’assembly du lanceur. Les anciens scripts `Package-*.ps1` ne ciblent pas la 3.0.
4. Depuis la racine du projet, en PowerShell :

```powershell
$options = @('-c','Release','-r','win-x64','--self-contained','true','-p:PublishSingleFile=true','-p:IncludeNativeLibrariesForSelfExtract=true','-p:EnableCompressionInSingleFile=true')
dotnet publish observer/CrashObserver.csproj @options -o obj/observer-windows
dotnet publish Launcher.csproj @options -p:BundleEngines=true -p:NativeMfg=true "-p:CrashObserverBundle=$PWD\obj\observer-windows\SeriesLauncher.CrashObserver.exe" -o bin/series-3
```

Le numéro de fichier est `3.0.0.0` et le tag `v3.0.0`. Le nom de téléchargement `Grand.Theft.Auto.VI.exe` est reconnu par le lanceur précédent. Les médias privés, listes de pipelines personnelles, profils et données de téléchargement sont exclus.

## Historique

Suivre les `BUILD.txt` des archives de sources de la version à compiler. Utiliser des chemins absolus pour les scripts d’empaquetage.

- AMD : partir du commit `87f901788e88df0760a3dc486fed022a2755e2e5` de LarpCity, appliquer `changes.patch` de `larp-amd-sources.zip`, enregistrer les changements dans un commit puis compiler. Lancer `Package-Amd131.ps1 -Source <clone> -RuntimeZip <ancien-amd.zip> -SdlDirectory <runtimes>` avec les redistribuables de la v1.2.0 et les fichiers SDL 3.4.20 vérifiés à l’étape NVIDIA. Le script remplace le moteur et les shaders, et produit aussi l’archive des sources.
- NVIDIA : compiler [VODKA v0.7.5](https://github.com/skuza-oss/vodka/releases/tag/v0.7.5) avec `git apply --index vodka-v0.7.5.patch` et `VODKA_BUILD_ID=v0.7.5-series-max`. Préparer les dépendances avec `.\scripts\get-runtimes.ps1 -Destination <runtimes> -Components D3D12,DLSS,Streamline,FSR,XeSS,SDL3`. Appeler `Package-Vodka.ps1` avec le clone (`-Source`), le dossier contenant `vodka-win64.zip` et ses runtimes installés dans `runtimes` (`-Upstream`) et le dossier redistribuable `x64/Microsoft.VC143.CRT` de Visual Studio (`-VisualCppRuntime`). Joindre `vodka-nvidia-sources.zip` avec les sources AMD et qBittorrent.

Depuis la v1.4.5, `changes.patch` AMD comprend les adaptations de [LARP AMD 4.7.2](https://github.com/iceboerg00/larp-amd/releases/tag/amd-4.7.2) et de [LarpCity](https://github.com/larpcity/larp/tree/4be145aa9e9d46584297523860a56adea0e145de). L’inventaire figure dans `docs/kbm-port.md` après application du patch. Compiler dans un dossier de sortie propre avec DXC compatible avec les types 16 bits natifs. Distribuer tout `target/shader-replace` avec l’EXE issu de cette compilation, y compris les sous-dossiers de variantes.

Le patch NVIDIA intègre le correctif [LarpCity #5365 de HolyRoses](https://github.com/larpcity/larp/commit/30f036e2a1d9263d3e7afdb8fedd99990ddf17ce) pour les icônes déjà affichées, adapté aux indications de conduite de VODKA 0.7.5. Ce correctif est déjà présent côté AMD.

La v1.4.6 adapte aussi au moteur AMD la gestion des tampons temporaires, des transferts, des blocs de textures et des descripteurs de VODKA 0.7.0. Voir `docs/kbm-port.md` dans les sources AMD pour les références.

La v1.4.7 ajoute au moteur AMD une file protégée pour huit variantes d’ombres (`LARP_AMD_SHADOW_GUARD=1`, activée par défaut sur `1002:744C`). La limite de threads habituelle reste indépendante de cette option. Le test `shadow_guard_keeps_other_workers_busy_and_recovers_after_a_lost_worker` vérifie les demandes prioritaires, le travail parallèle et la récupération après perte d’un worker.

En v1.4.8, utiliser les sources AMD de cette version : le mode automatique Navi 31 diffère les variantes d’ombres jusqu’à la fin des autres travaux des workers et conserve `LARP_FSR_VERSION=4.1.2`. Le superviseur produit des rapports v3. Déployer un collecteur compatible v1 à v3 avant de publier le lanceur.

En v1.4.9, `crates/larp-gpu/build.rs` génère la liste de protection à partir des fichiers `shaders/replace/*.compute.views` (64 dans cette version). Conserver le répertoire des sources de shaders pendant la compilation. Le test `navi31_second_failure_group_drains_after_ordinary_work` reproduit le groupe du rapport v1.4.8.

La v1.4.10 remplace les contournements de compilation des v1.4.7 à v1.4.9 par [LarpCity #6475](https://github.com/larpcity/larp/pull/6475) (`a449c0611b857428fc4e7e7ec988f04b74d5b713`, Nilo Silva). Recompiler dans un dossier de sortie propre les deux tailles de heap des trois shaders concernés. Vérifier `no_replacement_keeps_a_function_out_of_line`, `shadow_queries_preserve_inline_walks_and_site_arguments` et `shadow_replacements_keep_wave32_on_both_host_profiles`. Ne pas réutiliser les anciens DXIL.

## v2.0.1

Suivre les étapes de la 2.0.0 avec les sources et les correctifs du tag **v2.0.1**. Construire l’adaptateur une fois avant les deux moteurs 3× et conserver la même variable `SERIES_ADAPTER_BUILD_HASH` pour les deux compilations. Le code de l’adaptateur et les licences figurent aussi dans `native-x3` de l’archive des sources AMD.

- AMD : arbre 2× inchangé. Après `amd-xefg-3x.patch`, arbre `dc2205347e5c3819fa9a38ecc92a98e43e61abb7`.
- VODKA : appliquer `vodka-v0.7.5.patch` à la révision `926b76cb0a931daeb6f8bf04cd99907f4ff2f1cf`. Arbre attendu `395cec24a72cb1e6c55e64d0be6cbabbb59d64e9`. Le même moteur sert à NVIDIA et Intel. Utiliser `Package-Vodka.ps1` et publier le lanceur avec `-p:NativeMfg=true`.

## v2.0.0

1. AMD : utiliser `larp-amd-sources.zip` de la 2.0.0 et son `BUILD.txt` pour le 2×. Autre point de départ : appliquer `amd-2.0.0.patch` à l’arbre AMD **déjà modifié** de la 1.4.14 (`3db71167dcb68c8d51be3a178a657577d9bf58f2`). L’arbre 2× attendu est `055e777f78bb2331bb1c1586d33bfbd309a8b356`. Construire et empaqueter `amd.zip` avant l’étape 3×.
2. Récupérer [MFG Unlocker v1.7.3](https://codeload.github.com/dashdogy/MFG-Unlocker/zip/refs/tags/v1.7.3) (SHA-256 `6b62e7c70a065a2fd9e0eacd144f675715f8600a7a3fc98e34cfaac9ff084506`) et les en-têtes XeSS SDK 3.0.2. Lancer `BuildNativeMfg.cmd <racine-absolue-MFG-Unlocker> <racine-absolue-XeSS>` avec Visual Studio 2022 Build Tools x64. La DLL et les deux licences sont produites dans `obj/native`.
3. Dans une copie des sources AMD 2×, appliquer `git apply <chemin-absolu-vers-amd-xefg-3x.patch>`. Définir `SERIES_ADAPTER_BUILD_HASH` à l’empreinte BLAKE3 hexadécimale minuscule de `obj/native/SeriesNativeMfg.dll` (par exemple `b3sum` sans le nom de fichier). Recompiler avec les options du 2× puis copier `target/release/larp.exe` sous `obj/native/SeriesNativeX3.exe` du lanceur. Ne pas remplacer le moteur de `amd.zip`.
4. NVIDIA : même base que la 1.4.14, patch `vodka-v0.7.5.patch` de cette version, arbre attendu `eda47a70f93d20e312c41aa5b79ab4881e1216e6`.
5. Ajouter `-p:NativeMfg=true` à la publication Windows x64 du lanceur avec les deux moteurs embarqués. Sans cette propriété, l’option 3× est masquée. Les bibliothèques XeLL/XeFG et l’adaptateur doivent correspondre aux empreintes vérifiées par le moteur.

## v1.4.14

- Bases identiques à la v1.4.13. Arbres attendus : AMD `3db71167dcb68c8d51be3a178a657577d9bf58f2`, NVIDIA `106be9b8fd2c38adb5f9d3ba0516267357e272d2`. SHA-256 du patch NVIDIA : `1b015cc1a3cc1d6f13b0caab565b40cd8b28dec7988bcf78a1a50f8815eefbea`.
- Vérifier notamment `own_read_tests`, `waiting_snapshot_replaces_stale_queues_and_reuses_overflow` et `linger_bounds_never_release_early_or_hide_a_changed_hold` en série (`--test-threads=1`). Tester les quatre profils de mods par moteur avec VI Emotes 1.1.

## v1.4.13

- Mêmes bases AMD et NVIDIA qu’en 1.4.12. Arbres reconstitués attendus : AMD `3ba27a7d1ea7381e1e375a0ec160c8cec2f8bbe6`, NVIDIA `4ada467c1e7999dc71ab949203e423bcd4c00e8f`. SHA-256 du patch NVIDIA : `bc4c3b96c26860d4ba29ec83cfd684b6f1f1e6f9e74b0d0d26380c13a2490127`.
- Vérifier les tests `settings::maximum` des deux moteurs, `secondary_lod_bias_respects_the_console_range` sur AMD et les profils du menu ⋯ avec et sans Graphismes PS5 Pro. Les modules facultatifs ne sont pas nécessaires à la compilation. Les versions, chemins et empreintes des archives sont définis dans `Menyoo.cs` et `ViEmotes.cs`.

## v1.4.12

- AMD : même base 1.3.1, arbre `ad777903dcbba31b86c11aee7f48e3933f16f4be`, SHA-256 de `changes.patch` : `fc655a9c276c474ce3a0dc708716ea305383110bdc68581bdcca0a71f74bfef4`. Les ports de LarpCity, LARP AMD, VODKA et VODKA RDNA sont détaillés dans `docs/kbm-port.md`. Ajouter `thread_exit_returns_only_unused_slots_after_the_last_mine_reference` aux tests matériels isolés de la v1.4.11. Vérifier également `cargo +1.98.1 test --release --locked -p larp-shader --features host --lib -- --test-threads=1`. Cache : FULL (traduction et manifeste).
- Distribuer toutes les variantes AMD. Le lanceur utilise `LARP_NATIVE_SHADERS` pour les sept programmes de parcours de rayons concernés par [LARP AMD 4.7.4](https://github.com/iceboerg00/larp-amd/releases/tag/amd-4.7.4) sur `1002:73f0`, `744c`, `747e`, `7480`, `7550` et `7590`. Le moteur inclut la sélection dans la clé du cache.
- NVIDIA : VODKA 0.7.5 `926b76cb0a931daeb6f8bf04cd99907f4ff2f1cf`, arbre `07e277dccca1fdfd359bfdf97134b651050d1d61`, SHA-256 de `vodka-v0.7.5.patch` : `92b0669164fb46e3919e580cd7332f659d7970a45124d6a7b96693eb74519b4e`. Le profil d’extraction devient `nvidia-vodka-075`. Les 182 fichiers de remplacement et métadonnées sont identiques à ceux de la v1.4.11.
- Révision VODKA : pipelines et rendu (#1779, #2946, #3033), mémoire graphique (#2224, #2327, #2800, #2886, #2892, #3009), DirectStorage et zlib (#2826, #2947, #2967).
- [PR VODKA](https://github.com/skuza-oss/vodka/pulls) : #2701 (v8816), #2710 et #2712 (a8h), #2745, #2874, #2879, #2954 et #3020 (fantastic-candy). Garde sur les géométries sans indices : [LARP AMD #1403](https://github.com/iceboerg00/larp-amd/pull/1403), Triv89. Le composant facultatif DLSSLATEWARP ne fait pas partie du profil.

## v1.4.11

Utiliser les bases indiquées en tête de ce fichier et les **deux** correctifs de cette version. Les références ci-dessous indiquent les sources des adaptations, pas des correctifs supplémentaires à appliquer.

- AMD : [LARP AMD 4.7.3](https://github.com/iceboerg00/larp-amd/commit/3b762b79156dc5cef91aef785ef18b902bef998b) et [LarpCity](https://github.com/larpcity/larp) ; voir `docs/kbm-port.md` dans les sources reconstituées. Le moteur de jeu et XeFG utilisent deux mécanismes de sélection de file indépendants.
- Arbre AMD attendu après application : `0eb8ff91e06c9776ec8dfd6565262c8840f5c2a8`. SHA-256 de `changes.patch` : `40a05b64c81cd0c81a8a7fc2288d5baa141540b51dad62b3d72a598b5fe6b0be`. Conserver les 261 fichiers générés. Seules les quatre variantes du classificateur `191ecaed66eea3b1` diffèrent par rapport à la v1.4.10. Pour les tests de barrières D3D12, activer `LARP_D3D12_DEBUG=1` et exécuter séparément `generated_copyback_scopes_on_hardware` et `terminal_depth_uav_twin_copy_on_hardware` avec `cargo +1.98.1 test --release --locked -p larp-gpu --lib <nom> -- --ignored --test-threads=1 --nocapture`. Retirer la variable avant les mesures.
- NVIDIA : VODKA 0.7.3 `8ae22b02f19c15bf0da60a8f0d4fb076004e88f7` ; patch Series `3f6dde96dd70a50eb653e1f87fba97b396cb1073611232226a7cfaea9adc38cb` (SHA-256). Arbre Git attendu après application : `a366280c65701680ece059a6bb4bc38e2b19bc07`. [PR VODKA](https://github.com/skuza-oss/vodka/pulls) : #1474 et #1475 (borxR, textures), #441 (mpea3, préparation des soumissions), #1294 (marquezinii, recherche d’espaces libres), #1761 (hodenbaer, réveils ciblés), #1758 (v8816, réutilisation de l’analyse uniquement à forme de shader identique) ; [LarpCity #6555](https://github.com/larpcity/larp/pull/6555) (vanya890, lectures AVX2). Les fonctions couvertes par #1521 et #1754 (hodenbaer) utilisent les implémentations de la base 0.7.3.
- Compléments VODKA : #2037, #2149 et #2193 (fantastic-candy : extraction audio XMA, hachage des descripteurs et préparation des copies de retour), #2454 (Anon0ne : parcours des mipmaps), #2455 et #2469 (hodenbaer : file de traduction et réutilisation conditionnelle des constantes). Le test D3D12 `promoted_constants_after_unrelated_barrier_reuse_cpu_scratch` vérifie la réutilisation après une écriture adjacente, puis l’invalidation après une écriture sur les quatre derniers octets. Conserver les 182 fichiers de `shader-replace`, y compris les métadonnées et le sous-dossier `nvidia-od`.
- Lanceur : diagnostic de mémoire virtuelle adapté à WPF et au journal local. `PagingFiles` est lu sans écriture ; `0 0` sur un volume indique une taille gérée par Windows. Les réglages non identifiables n’engendrent pas d’alerte. L’export donne les compteurs au moment de l’export, sans chemin de fichier d’échange.
- Vérifier le chargement du même profil aux deux résolutions natives, les quatre modes d’entrée et les bibliothèques extraites. Comparer les sources reconstituées depuis les archives à l’arbre compilé. Pour la cadence avec génération d’images, mesurer les intervalles positifs `msBetweenDisplayChange` de la chaîne principale dans PresentMon, hors captures et chargements. Distinguer les FPS rendus relevés dans le journal du moteur.

Utiliser le SDK .NET 8 sur Windows. Les paquets des moteurs incluent leurs licences. Les fichiers d'habillage `gta.ico`, `logo-download.png`, `poster.jpg` et `trailer.mp4` sont fournis localement et ne sont pas suivis par Git.

```powershell
dotnet publish Launcher.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:PrivateAssets=true -o publish
```

Pour vérifier la lecture des erreurs GPU et le filtrage des rapports sans connexion au service, exécuter `dotnet run --project observer/tests/Replay.csproj -c Release`.

Pour inclure le superviseur de crash, compiler d’abord `observer/CrashObserver.csproj` et passer son EXE au projet principal :

```powershell
dotnet publish observer/CrashObserver.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -o observer/publish
```

Ajouter `-p:CrashObserverBundle="C:\chemin\SeriesLauncher.CrashObserver.exe"` à la commande du lanceur. La compilation sans `PrivateAssets`, sans moteur et sans manifeste utilise l’habillage neutre et n’embarque pas l’installation BitTorrent. Pour embarquer les moteurs avec l’habillage neutre, utiliser `-p:BundleEngines=true` et placer `amd.zip` et `nvidia.zip` à la racine du projet.

Pour activer l’installation via BitTorrent, ajouter `-p:GameInstallManifest="C:\chemin\game-install.json"` et `-p:TorrentEngineBundle="C:\chemin\qbittorrent-nox.zip"`. Le paquet Windows x64 contient `qbittorrent-nox.exe` à la racine, ses bibliothèques et licences. Le compiler avec `GUI=OFF`, `WEBUI=ON` et libtorrent 1.2.20 ; publier la source correspondante et les instructions de reconstruction sur la même release que l’EXE. Le processus embarqué utilise un profil distinct par téléchargement et une API authentifiée sur `127.0.0.1`.

Ajouter `-p:GameInstallTorrent="C:\chemin\source.torrent"` pour embarquer les métadonnées et éviter leur récupération auprès des pairs au premier téléchargement. Le `.torrent` doit correspondre à l’infohash du magnet et à l’inventaire du manifeste, et inclure les trackers de la source s’il y en a. S’il est omis, le lanceur récupère les métadonnées par BitTorrent comme avant.

Dans le manifeste :

- `Magnet` : le lien `magnet:?xt=urn:btih:…` complet du torrent v1, trackers compris s’il y en a.
- `ExecutableUrl` : le lien public du fichier exécutable sur Google Drive (`/file/d/…/view`) ou une URL HTTPS directe.
- `ExecutableSize` et `ExecutableSha256` : la taille en octets et le SHA-256 de l’exécutable (`Get-FileHash -Algorithm SHA256`).
- `Files` : les chemins relatifs et tailles en octets de l’installation complète, dont `game_scarlett_master.exe` à la racine. Le torrent doit contenir les autres fichiers de cette liste et ne doit pas contenir l’EXE. Le lanceur accepte un dossier englobant dans le torrent.

Le manifeste est embarqué dans le lanceur : les deux liens sont accessibles aux destinataires. Sans manifeste valide, le bouton d’installation intégrée est masqué.

Distribuer l’EXE dans une release stable `vX.Y.Z`, avec un tag qui correspond à la version du fichier. Utiliser `Grand.Theft.Auto.VI.exe` comme nom de fichier sur GitHub pour conserver le lien existant. Le lanceur vérifie l’URL, la taille, l’empreinte et la version du fichier téléchargé.

Incrémenter `Version` dans `Launcher.csproj` pour proposer la mise à jour automatique. Un dépôt public ne demande pas de connexion. Pour un dépôt privé, le lanceur v1.0.1 ou ultérieur utilise une session `gh auth login` existante ayant accès au dépôt. Il est aussi possible de télécharger l’EXE depuis GitHub et de le lancer avec `--update` pour mettre à jour une installation existante.
