# Changelog

## [1.6.0] - 2027-01-02

- Éteindre la limite de FPS ferme aussi RTSS. La rallumer le relance. Si MSI Afterburner est ouvert, son affichage en jeu disparaît avec RTSS.
- « Afficher dans … » et « Passer devant le plein écran de … » sont retirés : QuickFPS reconnaît les jeux et gère le plein écran tout seul. Les anciens choix sont effacés.
- Première installation de RTSS : il n'est plus lancé avant la fin. Trop tôt, la limite n'agissait pas sur un jeu déjà ouvert.

## [1.5.0] - 2026-12-30

- Clic gauche sur l'icône : une fenêtre avec tous les réglages. Le clic droit garde les mêmes en raccourci.
- Limite de FPS, de 20 à 500, pour tous les jeux et en pleine partie. Elle vient de LenovoPowerSwitch : son réglage est repris.
- RTSS, le limiteur de MSI Afterburner, l'applique. S'il manque, QuickFPS le télécharge, l'installe et le lance tout seul quand tu actives la limite. Attention : certains jeux en ligne avec anti-triche peuvent le bloquer.
- Lancer QuickFPS depuis le menu Démarrer ouvre la fenêtre.

## [1.4.0] - 2026-12-28

- Le nombre reste sur le jeu quand tu passes à une autre fenêtre, tant que le jeu est visible. Il passe derrière les fenêtres posées devant le jeu, et disparaît avec un jeu réduit.
- Plusieurs jeux à l'écran : chacun a son nombre.
- Un jeu qui s'arrête un moment affiche 0 au lieu de perdre son nombre.

## [1.3.0] - 2026-12-28

- Jeux OpenGL et Vulkan : le plein écran, même « sans bordure », ne devrait plus cacher le nombre. La fenêtre du jeu est agrandie de 2 pixels, hors de l'écran. Les jeux DirectX ne sont pas touchés.
- « Passer devant le plein écran de … » pour désactiver cela dans un jeu.
- « Copier un diagnostic », pour signaler un jeu où le nombre manque.

## [1.2.0] - 2026-12-27

- Les mises à jour marchent comme dans les autres utilitaires BinaryRulez. Quand il y en a une, un clic sur la notification l'installe.
- Pas eu le temps de cliquer ? « Installer la mise à jour x.y.z » reste dans le menu du clic droit, à côté de « Rechercher une mise à jour ».
- Si la mise à jour a été retirée entre-temps, un message le dit et l'entrée disparaît du menu.

## [1.1.0] - 2026-12-27

- Températures du processeur (CPU) et de la carte graphique (GPU) à côté des FPS : clic droit, « Afficher les températures CPU et GPU ».
- Une couleur au choix pour chacun des trois nombres.

## [1.0.0] - 2026-12-27

- Le nombre d'images par seconde s'affiche tout seul dans les jeux, en haut à gauche, en petit.
- Clic droit sur l'icône : pause, taille, emplacement et couleur.
- « Afficher dans … » pour ajouter un programme non reconnu, ou en retirer un.
- Recherche de mise à jour. Français et anglais.
