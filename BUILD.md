# Construire et publier une version

Utiliser le SDK .NET 8 sur Windows. Préparer les moteurs AMD et NVIDIA avec leurs sources correspondantes et `Package-Engines.ps1` pour produire `amd.zip` et `nvidia.zip`. Les paquets incluent les licences et les instructions de reconstruction. Les fichiers d’habillage `gta.ico`, `logo-download.png`, `poster.jpg` et `trailer.mp4` sont fournis localement et ne sont pas suivis par Git.

```powershell
dotnet publish Launcher.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:PrivateAssets=true -o publish
```

Ajouter `-p:CachePackPath="C:\chemin\Pack-cache-LARP-AMD-NVIDIA.zip"` pour intégrer le pack partageable et activer son export dans le menu `⋯`.

Pour une distribution privée, ajouter `-p:GameInstallManifest="C:\chemin\game-install.json"`. Ce fichier contient `Source` (le dossier Drive) et `Files` (les chemins relatifs et leurs tailles en octets). L'EXE contient le manifeste, donc le lien est accessible aux destinataires de l'EXE. Publier cette édition dans une release du dépôt privé uniquement.

Distribuer l’EXE dans une release stable `vX.Y.Z`, avec un tag qui correspond à la version du fichier. Utiliser `Grand.Theft.Auto.VI.exe` comme nom de fichier sur GitHub pour conserver le lien existant. Le lanceur vérifie l’URL, la taille, l’empreinte et la version du fichier téléchargé.

Incrémenter `Version` dans `Launcher.csproj` pour proposer la mise à jour automatique. Pour un dépôt privé, le lanceur v1.0.1 ou ultérieur utilise une session `gh auth login` existante ayant accès au dépôt. Sinon, télécharger l’EXE depuis GitHub avec un compte invité et le lancer avec `--update` pour mettre à jour une installation existante. Il faut utiliser cette méthode une fois pour migrer de la v1.0.0 du dépôt devenu privé.
