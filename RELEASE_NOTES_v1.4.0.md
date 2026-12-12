## AMD : XeFG avec F6 (expérimental)

Lorsque XeFG est activé, chaque session démarre en 2×. Appuyez sur **F6** pour demander 3×, puis 4×, puis revenir à 2×. Seuls les multiplicateurs annoncés par le moteur sont proposés. Maintenir la touche ne répète pas la commande. **Maj+F6** conserve la commande de capture de la souris dans ce mode.

Le module OptiScaler personnalisé fonctionne en arrière-plan, avec le rendu du menu désactivé. Au premier lancement, le lanceur télécharge [MFG Unlocker 1.7.3](https://github.com/dashdogy/MFG-Unlocker/releases/tag/v1.7.3) (5,4 Mo) et vérifie son SHA-256. Si la préparation échoue, le lanceur revient au 2× natif. Vous pouvez aussi sélectionner **2× fixe — LarpCity** pour retrouver la composition d’interface native et F6 pour la souris.

La génération d’images ne change pas la fréquence de simulation. Le fonctionnement du 3×/4×, la latence et la qualité du HUD restent à confirmer en partie sur RX 6700 XT. Les tests automatisés couvrent la logique F6 et la préparation des profils, avec et sans Menyoo.

Moteurs : LarpCity 1.3.1 personnalisé sur AMD et VODKA 0.6.3 personnalisé sur NVIDIA. Les sources du module modifié sont dans `optiscaler-f6-sources.zip` (GPLv3, voir `LICENSE`).
