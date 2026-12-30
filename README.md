# QuickFPS

Affiche le nombre d'images par seconde (FPS) dans tous tes jeux Windows, en petit dans un coin de l'écran. Il n'y a rien à lancer : le nombre apparaît avec le jeu et disparaît avec lui. Il reste sur le jeu quand tu passes à une autre fenêtre.

**Clic gauche** sur l'icône verte près de l'horloge, la fenêtre avec tous les réglages :

![La fenêtre de QuickFPS](docs/window.png)

**Clic droit**, les mêmes réglages en raccourci :

![Le menu de QuickFPS](docs/menu.png)

- **Mettre en pause** : plus rien n'est affiché ni mesuré. La limite de FPS, elle, reste en place. La pause ne survit pas à un redémarrage.
- **Limite de FPS** : voir plus bas.
- **Taille, emplacement, couleur des FPS** : quatre tailles, six endroits, six couleurs ou celle de ton choix.
- **Températures CPU et GPU** : ajoute deux nombres après les FPS, d'abord le processeur, puis la carte graphique. Chacun a sa couleur.
- **Afficher dans …** : ajoute le dernier programme utilisé s'il n'a pas été reconnu comme un jeu, ou le retire.

Hors d'un jeu, chaque réglage est montré 3 secondes sur le bureau.

## Limite de FPS

Un interrupteur, et un nombre de 20 à 500. Elle vaut pour tous les jeux et s'active, change ou s'enlève en pleine partie. Moins de FPS que le PC ne peut en faire : il chauffe moins et fait moins de bruit.

C'est [RTSS](https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download) (RivaTuner Statistics Server), le limiteur de MSI Afterburner, qui l'applique. S'il manque, QuickFPS le télécharge depuis le miroir de Guru3D, vérifie le fichier, l'installe et le lance quand tu actives la limite. Si le site est en panne, il réessaie tout seul toutes les 5 minutes. RTSS doit rester ouvert. Il reste installé si tu retires QuickFPS, mais la limite est enlevée. C'est son profil global qui est réglé : un jeu qui a son propre profil dans RTSS garde sa limite.

**RTSS charge un petit module dans les jeux.** Certains jeux en ligne avec anti-triche peuvent le bloquer, ou refuser de se connecter : dans ce cas, éteins la limite et ferme RTSS. Sans limite de FPS, QuickFPS n'installe et ne lance jamais RTSS.

La limite était avant dans LenovoPowerSwitch. QuickFPS la reprend à son premier démarrage, et la suspend pendant que « Optimiser » de LenovoPowerSwitch fait ses mesures.

## Installer ou mettre à jour

Dans PowerShell :

```powershell
irm https://github.com/BinaryRulez/QuickFPS/releases/latest/download/install.ps1 | iex
```

Ou télécharger `QuickFPS.exe` depuis la [dernière version](https://github.com/BinaryRulez/QuickFPS/releases/latest) et le lancer. Windows demande les droits administrateur une seule fois. QuickFPS démarre ensuite avec Windows, et cherche une nouvelle version une fois par jour (désactivable).

Pour le retirer : Paramètres > Applications > Applications installées.

## Limites

- **Jeux OpenGL et Vulkan** : le pilote graphique donne parfois tout l'écran au jeu, même en « sans bordure », et cache le nombre. QuickFPS agrandit alors la fenêtre du jeu de 2 pixels, hors de l'écran. Si un jeu le supporte mal, décocher « Passer devant le plein écran de … ». Si le nombre reste caché, « Copier un diagnostic » donne de quoi le signaler.
- **Plein écran exclusif** : quelques jeux, surtout anciens, prennent seuls le contrôle de l'écran, et aucune fenêtre ne peut passer devant. Choisir « plein écran fenêtré » ou « sans bordure » dans le jeu.
- **Génération d'images** : les images ajoutées par le jeu (DLSS, FSR) peuvent être comptées, celles ajoutées par le pilote (AFMF, Smooth Motion) non.
- Comme tout affichage par-dessus un jeu, il peut empêcher Windows d'envoyer l'image directement à l'écran, ce qui ajoute un léger délai sur certains PC.

- **Températures** : processeur et carte graphique sur les PC de jeu Lenovo (Legion, LOQ, IdeaPad Gaming) ; ailleurs, carte graphique NVIDIA seulement. Un nombre illisible n'est pas affiché.

## Fonctionnement

Windows signale lui-même chaque image affichée par un programme (Event Tracing for Windows). QuickFPS écoute ces messages, comme [PresentMon](https://github.com/GameTechDev/PresentMon) d'Intel : DirectX 9 à 12 directement, Vulkan et OpenGL par le noyau graphique. Le nombre est une moyenne sur une seconde, rafraîchie deux fois par seconde.

**QuickFPS n'injecte rien dans le jeu** (la limite de FPS, si tu l'actives, passe par RTSS, qui le fait) et sa mémoire n'est jamais lue. Le nombre est une simple fenêtre transparente posée devant. Aucun éditeur d'anti-triche ne garantit pour autant d'accepter un outil donné.

Un programme est considéré comme un jeu s'il affiche des images et s'il est :

- installé par Steam, Epic, Xbox, GOG, Riot, EA, Ubisoft, Rockstar ou Battle.net,
- ou reconnu comme jeu par Windows,
- ou au premier plan, en plein écran, à plus de 10 images par seconde, sauf les navigateurs, lecteurs vidéo et logiciels courants.

Windows réserve l'écoute de ces messages aux administrateurs : l'exe est donc installé dans `Program Files` et lancé par une tâche planifiée.

## Compiler

```
dotnet build src -c Release
```

Une nouvelle version est publiée automatiquement quand `<Version>` change dans `src/QuickFPS.csproj` sur `main`.

Licence MIT.
