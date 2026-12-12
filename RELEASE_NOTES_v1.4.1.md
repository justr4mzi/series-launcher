## AMD : retour au 2× natif et compteur en haut à gauche

XeFG utilise de nouveau le **2× natif LarpCity** par défaut, y compris après une mise à jour depuis la v1.4.0. Si vous aviez désactivé la génération d’images, elle reste désactivée. Le mode expérimental 2×/3×/4× reste disponible sur sélection explicite.

- **F8** : compteur compact, panneau détaillé, puis masquage.
- Exemple : **30 FPS · FG x2 · 60 FPS** signifie 30 images rendues par seconde et 60 envoyées à la présentation, génération incluse. `FG OFF` indique que la dernière image n’a pas bénéficié d’une interpolation signalée par le moteur, notamment pendant certains chargements.
- **Frame** : temps moyen entre deux images du jeu. **Present CPU** : durée lissée de l’étape de présentation côté processeur. Ces mesures ne permettent pas d’isoler la latence ajoutée par XeFG ni de mesurer le délai complet entre une commande et son affichage.
- **F6 en natif** : libérer le curseur, puis reprendre la caméra. En mode expérimental, **F6** change le multiplicateur et **Maj+F6** gère le curseur.

Le compteur utilise le panneau du moteur. Le menu OptiScaler reste désactivé. Les mesures en pleine partie, notamment en 3×/4×, restent à confirmer.
