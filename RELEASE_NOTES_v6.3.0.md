# Series Launcher 6.3.0

**Le moteur NVIDIA et les mods sur NVIDIA n’ont pas été essayés sur une carte NVIDIA.** Les vérifications ont été faites hors jeu.

Télécharge **Grand.Theft.Auto.VI.exe** ou utilise la mise à jour intégrée du lanceur. Les fichiers `.sld` sont réservés à cette mise à jour.

Si tu viens de la 6.1.0 sur AMD, cette version inclut aussi Hustler 1.1 et Ambiance Vice City 6. La première préparation AMD est automatique et peut prendre 20 minutes ou plus. Prévois 10 Gio libres. Le lanceur décharge ses médias pendant la partie.

Sur NVIDIA, Tequila 1.0.0 recrée ses fichiers de rendu lors de la première préparation. Prévois 11 Gio et 30 minutes ou plus. À la deuxième étape, quand **Jouer maintenant** apparaît, tu peux démarrer la partie. La préparation restante reprendra à la fermeture du jeu. Le moteur AMD reste celui de la 6.2.0.

Après un démarrage réussi du nouveau moteur, le lanceur nettoie les anciens fichiers en arrière-plan quand le jeu est fermé. Le journal `logs/nettoyage.log` indique les éléments supprimés et l’espace libéré.

### Options du menu « ⋯ »

Les trois options sont désactivées par défaut et incompatibles avec VI Emotes.

- **Plus de vêtements et de coiffures** : le lanceur sauvegarde la partie avant la première activation. Dans les magasins, utilise R3 + croix droite ou Ctrl+M. Une tenue enregistrée peut parfois se perdre.
- **Textures au sol KZIOX** : 440 textures de routes et de sols. Prévois 1,5 Go libres à l’installation. Tu peux conserver tes couleurs, y compris Vice City Neon.
- **KZIOX Real (lumière réaliste)** : ce choix remplace les autres modes de couleurs. Maj+K ouvre les réglages, Maj+O permet de comparer. Les textures restent facultatives.

Pour KZIOX, place le ZIP original dans Téléchargements ou sélectionne-le quand le lanceur le propose. Il reste sur ton disque. ExtendedShops se télécharge directement chez son auteur.

### Crédits

- Tequila 1.0.0 : recompdev, GPL-3.0. Correctif joint : `moteurs/nvidia/series-launcher.patch`.
- [VISE 1.2.2](https://github.com/letilav0/VISE/releases/tag/v1.2.2) : MIT. VI Emotes utilise toujours VISE 0.6.2.
- [ExtendedShops 1.3.4](https://github.com/iMex6K/ExtendedShops/releases/tag/v1.3.4) : iMex6K.
- [KZIOX Real 3.2](https://libertycity.net/files/gta-6/252065-kziox-real-3-2.html) : Kziox.
