# Module XeFG de Series Launcher 1.4.2

Le mode natif est fixé à 2× par défaut. F6 est réservé au mode expérimental et ne modifie pas la capture de la souris. Le module publie le nombre d’images rapporté par XeFG dans la propriété de fenêtre `Series.XeFG.Frames` pour le compteur F8 de LarpCity. Utiliser les sources AMD et OptiScaler de la même release.

La version du 12 décembre 2026 modifie [OptiScaler a5add74b](https://github.com/optiscaler/OptiScaler/tree/a5add74b3cc6304d10138047d0d43ce38975d2a2) (GPLv3). `optiscaler-f6.patch` contient les modifications : rendu du menu désactivé, F6 sur la fenêtre du jeu et sélection volatile du nombre d’images interpolées sur le fil de présentation. Le raccourci n’écrit pas de fichier.

Extraire `optiscaler-f6-sources.zip` de la release (correctif déjà appliqué, en-têtes et dépendances de compilation inclus). Dans une invite développeur Visual Studio 2022 x64 avec MSVC v143 et le SDK Windows, depuis la racine extraite :

```bat
msbuild OptiScaler.sln /p:Configuration=Release /p:Platform=x64 /p:PreBuildEventUseInBuild=false /p:PostBuildEventUseInBuild=false /p:CL_MPCount=5
```

Ajouter `-p:SeriesOptiDll=C:\chemin\x64\Release\OptiScaler.dll` à la commande `dotnet publish` de `BUILD.md` avec les moteurs intégrés. Sans cette propriété, seul XeFG natif est proposé sur AMD. Les DLL DX12 FSR et XeFG proviennent du moteur AMD. Le lanceur récupère séparément le plugin MFG Unlocker au premier démarrage du profil F6.

Validation en partie : vérifier `Max supported interpolations` puis `Series XeFG: accepted 2x`, `3x`, `4x`, `2x` dans le journal OptiScaler et comparer les présentations réelles. Un retour positif de l’API ne mesure pas les FPS affichés.
