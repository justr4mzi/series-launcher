# Construire et publier une version

Utiliser le SDK .NET 8 sur Windows. Préparer les moteurs AMD et NVIDIA avec leurs sources correspondantes et `Package-Engines.ps1` pour produire `amd.zip` et `nvidia.zip`. Les paquets incluent les licences et les instructions de reconstruction. Les fichiers d’habillage `gta.ico`, `logo-download.png`, `poster.jpg` et `trailer.mp4` sont fournis localement et ne sont pas suivis par Git.

```powershell
dotnet publish Launcher.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:PrivateAssets=true -o publish
```

Incrémenter `Version` dans `Launcher.csproj` à chaque nouvelle publication. Distribuer l’EXE produit sous le nom `Grand Theft Auto VI.exe` dans une release stable `vX.Y.Z`. Le tag doit correspondre à la version du fichier. Le lanceur accepte aussi les noms avec points ou tirets et vérifie l’URL, la taille et l’empreinte indiqués par GitHub, ainsi que la version du binaire téléchargé.
