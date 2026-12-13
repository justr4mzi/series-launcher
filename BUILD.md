# Construire et publier une version

Suivre les `BUILD.txt` des archives de sources de la version à compiler. Utiliser des chemins absolus pour les scripts d’empaquetage.

- AMD : partir du commit `87f901788e88df0760a3dc486fed022a2755e2e5` de LarpCity, appliquer `changes.patch` de `larp-amd-sources.zip`, enregistrer les changements dans un commit puis compiler. Lancer `Package-Amd131.ps1 -Source <clone> -RuntimeZip <ancien-amd.zip> -SdlDirectory <runtimes>` avec les redistribuables de la v1.2.0 et les fichiers SDL 3.4.20 vérifiés à l’étape NVIDIA. Le script remplace le moteur et les shaders, et produit aussi l’archive des sources.
- NVIDIA : compiler [VODKA v0.7.0](https://github.com/skuza-oss/vodka/releases/tag/v0.7.0) avec `git apply --index vodka-v0.7.0.patch` et `VODKA_BUILD_ID=v0.7.0-series-max`. Préparer les dépendances avec `.\scripts\get-runtimes.ps1 -Destination <runtimes> -Components D3D12,DLSS,Streamline,FSR,XeSS,SDL3`. Appeler `Package-Vodka.ps1` avec le clone (`-Source`), le dossier contenant `vodka-win64.zip` et ses runtimes installés dans `runtimes` (`-Upstream`) et le dossier redistribuable `x64/Microsoft.VC143.CRT` de Visual Studio (`-VisualCppRuntime`). Joindre `vodka-nvidia-sources.zip` avec les sources AMD et qBittorrent.

Depuis la v1.4.5, `changes.patch` AMD comprend les adaptations de [LARP AMD 4.7.2](https://github.com/iceboerg00/larp-amd/releases/tag/amd-4.7.2) et de [LarpCity](https://github.com/larpcity/larp/tree/4be145aa9e9d46584297523860a56adea0e145de). L’inventaire figure dans `docs/kbm-port.md` après application du patch. Compiler dans un dossier de sortie propre avec DXC compatible avec les types 16 bits natifs. Distribuer tout `target/shader-replace` avec l’EXE issu de cette compilation, y compris les sous-dossiers de variantes.

Le patch NVIDIA intègre le correctif [LarpCity #5365 de HolyRoses](https://github.com/larpcity/larp/commit/30f036e2a1d9263d3e7afdb8fedd99990ddf17ce) pour les icônes déjà affichées, adapté aux indications de conduite de VODKA 0.7.0. Ce correctif est déjà présent côté AMD.

La v1.4.6 adapte aussi au moteur AMD la gestion des tampons temporaires, des transferts, des blocs de textures et des descripteurs de VODKA 0.7.0. Voir `docs/kbm-port.md` dans les sources AMD pour les références.

La v1.4.7 ajoute au moteur AMD une file protégée pour huit variantes d’ombres (`LARP_AMD_SHADOW_GUARD=1`, activée par défaut sur `1002:744C`). La limite de threads habituelle reste indépendante de cette option. Le test `shadow_guard_keeps_other_workers_busy_and_recovers_after_a_lost_worker` vérifie les demandes prioritaires, le travail parallèle et la récupération après perte d’un worker.

En v1.4.8, utiliser les sources AMD de cette version : le mode automatique Navi 31 diffère les variantes d’ombres jusqu’à la fin des autres travaux des workers et conserve `LARP_FSR_VERSION=4.1.2`. Le superviseur produit des rapports v3. Déployer un collecteur compatible v1 à v3 avant de publier le lanceur.

En v1.4.9, `crates/larp-gpu/build.rs` génère la liste de protection à partir des fichiers `shaders/replace/*.compute.views` (64 dans cette version). Conserver le répertoire des sources de shaders pendant la compilation. Le test `navi31_second_failure_group_drains_after_ordinary_work` reproduit le groupe du rapport v1.4.8.

La v1.4.10 remplace les contournements de compilation des v1.4.7 à v1.4.9 par [LarpCity #6475](https://github.com/larpcity/larp/pull/6475) (`a449c0611b857428fc4e7e7ec988f04b74d5b713`, Nilo Silva). Recompiler dans un dossier de sortie propre les deux tailles de heap des trois shaders concernés. Vérifier `no_replacement_keeps_a_function_out_of_line`, `shadow_queries_preserve_inline_walks_and_site_arguments` et `shadow_replacements_keep_wave32_on_both_host_profiles`. Ne pas réutiliser les anciens DXIL.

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
