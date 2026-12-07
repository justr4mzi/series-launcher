# Series Launcher

Lanceur Windows x64 indépendant pour les moteurs de compatibilité LarpCity. Il utilise un dossier de jeu fourni par l’utilisateur. La release contient le lanceur, ses moteurs et l’habillage avec le Trailer 1 de Grand Theft Auto VI. Aucun fichier du jeu et aucune sauvegarde ne sont inclus. Ce projet n’est affilié ni à Rockstar Games ni à LarpCity.

Télécharger `SeriesLauncher-win-x64.exe` dans les [Releases](https://github.com/justr4mzi/series-launcher/releases/latest), puis sélectionner le dossier du jeu. L’EXE de la release est autonome et inclut les deux moteurs. Les réglages, sauvegardes et caches sont conservés dans le profil Windows, indépendamment de l’EXE.

## Construire et publier une version

Le projet de lanceur se compile avec le SDK .NET 8 sur Windows. Pour un EXE distribué, préparer les paquets `amd.zip` et `nvidia.zip` avec `Package-Engines.ps1` et les sources correspondantes. Les archives distribuées comprennent la licence de LarpCity et les sources exactes sous forme d’archive de base et de correctifs, avec les instructions de compilation ; elles conservent aussi la licence Intel XeSS.

```powershell
dotnet publish Launcher.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:PrivateAssets=true -o publish
```

Pour reproduire l’habillage, la compilation utilise aussi les fichiers locaux `gta.ico`, `logo-download.png`, `poster.jpg` et `trailer.mp4`, qui ne sont pas suivis dans le dépôt. Incrémenter `Version` dans `Launcher.csproj`, puis publier le binaire sous le nom exact `SeriesLauncher-win-x64.exe` dans une nouvelle release stable `vX.Y.Z`. Le lanceur vérifie uniquement la dernière release stable de ce dépôt et demande un clic sur **Installer**. Il vérifie la taille, l’empreinte fournie par GitHub et la version du fichier avant de remplacer l’ancien EXE. Les nouvelles versions de LarpCity peuvent servir de base à des versions suivantes de ce lanceur.
