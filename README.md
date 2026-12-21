# BelAir OS

**BelAir OS** est un launcher sur mesure pour une TV **Samsung S95H (Tizen 10)** rootée : il remplace l'accueil Samsung par une interface rapide, en français, qui réunit la TV, l'Apple TV, Plex, la maison connectée (Home Assistant), les transports, la météo, l'actualité, la bourse, l'électricité et les recettes de la maison. Un **Centre de contrôle** façon Apple TV, un **panneau rapide** par-dessus n'importe quelle source, un **assistant vocal** 100 % local, des **raccourcis de télécommande**, des **interrupteurs vie privée** et un **garde-fou contre les mises à niveau Samsung** complètent l'ensemble.

Il est construit sur [Quiet Tizen](docs/quiet-tizen.md) (launcher natif NUI/C#, outils de nettoyage et de restauration) et en garde les principes : tout est réversible, rien ne tourne en root en permanence, et la TV reste une TV (HDMI, son, réseau, Bluetooth intacts).

![Accueil](docs/screenshots/accueil.jpg)

---

## Sommaire

- [Pages](#pages)
- [Centre de contrôle](#centre-de-contrôle)
- [Panneau rapide](#panneau-rapide)
- [Assistant vocal](#assistant-vocal)
- [Recettes](#recettes)
- [Actualités](#actualités)
- [Maison connectée](#maison-connectée)
- [Divertissement](#divertissement)
- [Infos du quotidien](#infos-du-quotidien)
- [Réglages et apparence](#réglages-et-apparence)
- [Télécommande et vie privée](#télécommande-et-vie-privée)
- [Mises à niveau Samsung bloquées](#mises-à-niveau-samsung-bloquées)
- [Architecture](#architecture)
- [Installer et déployer](#installer-et-déployer)
- [Données personnelles](#données-personnelles)
- [Crédits](#crédits)

## Pages

| Onglet | Contenu |
|---|---|
| **Accueil** | En grand, ce qui est en lecture sur l'Apple TV (titre, progression, affiche et image plein écran en fond), puis les rangées « Regarder » et « Infos » en tuiles de verre : Bourse CAC 40, « Le saviez-vous ? », métro 6 en temps réel, météo, températures intérieures, électricité, heure de Paris et de Buenos Aires, dock d'applis qui s'ouvrent directement sur l'Apple TV (dont **France 2 en direct**) |
| **Applis** | Toutes les applis installées, avec leurs vraies icônes, triées par usage |
| **Plex** | Ce qui joue sur l'Apple TV, « Reprendre » (Continuer à regarder, À suivre) et « Ajoutés récemment », lancement direct dans Plex |
| **Maison** | Scènes, volets (remplissage selon l'ouverture), lumières façon Centre de contrôle, lampes Govee avec scènes, mode cinéma automatique |
| **Recettes** | Le livre de recettes de la maison : grille de photos, puis la recette en grand (ingrédients, puis une étape par page) |
| **Félix** | Robot aspirateur : carte en direct, état, entretien, nettoyage par pièce et programmes |
| **Vélos** | Les 4 stations Vélib' les plus proches (vélos mécaniques, électriques, places) et les Lime disponibles sur un plan des rues (Plan IGN) centré sur le domicile ; les flèches parcourent le plan (autonomie de chaque Lime) |
| **Localiser** | Protégée par un code PIN : les appareils et objets de Localiser (intégration iCloud de Home Assistant) avec lieu, distance, batterie et dernière localisation, sur un plan des rues ; OK centre la carte sur un appareil, un appui long le fait sonner après confirmation |
| **Énergie** | Consommation électrique quotidienne sur 30 jours (Linky / Octopus) |

Pages ouvertes depuis l'accueil : **Météo** (prévisions horaires et 7 jours), **Information trafic** (métro et RER) et **Actualités** (Paris, France, Monde, Bourse). **Réglages** et **Système** s'ouvrent depuis le [Centre de contrôle](#centre-de-contrôle).

## Centre de contrôle

Le bouton réglages, en haut à droite, ouvre un panneau qui glisse depuis la droite, comme sur l'Apple TV : verre translucide qui floute l'accueil derrière, heure et date, et des tuiles qui grossissent au focus.

![Centre de contrôle](docs/screenshots/centre-controle.jpg)

- **Curseurs** volume et luminosité, réglés avec ←/→ et mis à jour en direct.
- **Interrupteurs** : son, mode jeu, minuterie, thème (auto, clair, sombre), écran de veille.
- **Raccourcis** vers le mode d'image, le rétroéclairage, la [Configuration](#télécommande-et-vie-privée), les pages **Réglages** et **Système**, les paramètres Samsung et le réseau.

## Panneau rapide

Un raccourci de la télécommande (action « Panneau Maison » dans la [Configuration](#télécommande-et-vie-privée)) ouvre en haut à droite un panneau **par-dessus n'importe quelle source**, Apple TV comprise : verre translucide avec flou de l'image derrière, heure et date, et six onglets parcourus avec ←/→. Pendant qu'il est ouvert, il ne garde que les flèches, OK et Retour ; il se ferme tout seul après un moment sans touche. Le bouton réglages de l'accueil l'ouvre directement sur Réglages.

| | |
|---|---|
| ![Panneau · Maison](docs/screenshots/panneau-maison.jpg) **Maison** — scènes (dont « Tamisé »), pièces en cartes avec leurs lampes et volets, interrupteur par pièce ; OK long allume ou éteint. | ![Panneau · Métro](docs/screenshots/panneau-metro.jpg) **Métro** — prochains passages à Bel-Air dans les deux sens. |
| ![Panneau · Météo](docs/screenshots/panneau-meteo.jpg) **Météo** — maintenant, min/max et prochaines heures. | ![Panneau · Bourse](docs/screenshots/panneau-bourse.jpg) **Bourse** — les cours suivis, avec une fiche détaillée et ses périodes. |
| ![Panneau · Recettes](docs/screenshots/panneau-recettes.jpg) **Recettes** — le livre de recettes en liste avec photos. | ![Panneau · Réglages](docs/screenshots/panneau-reglages.jpg) **Réglages** — volume, luminosité, son, mode jeu, minuterie et raccourcis vers les pages de BelAir OS. |

Choisir une recette **élargit le panneau** (1400 px) pour la suivre depuis la cuisine sans quitter le film : photo et infos à gauche, les ingrédients d'abord, puis une grande étape par page ; ◀ ▶ pour avancer ou reculer, Retour pour revenir à la liste.

| | |
|---|---|
| ![Recette dans le panneau · ingrédients](docs/screenshots/panneau-recette-ingredients.jpg) | ![Recette dans le panneau · étape](docs/screenshots/panneau-recette.jpg) |

## Assistant vocal

Le bouton micro de la télécommande se tient enfoncé comme un talkie-walkie. Le son part vers un Mac de la maison : **Whisper** le transcrit et **Qwen** (via Ollama) répond, **sans aucun service cloud** ; si le Mac est en veille, la carte le dit. La réponse s'écrit au fil de l'eau dans une carte en haut de l'écran, par-dessus n'importe quelle source.

- **Météo** du jour, de demain, du week-end ou de la semaine, ici ou dans n'importe quelle ville.
- **Métro** : prochains passages, et **itinéraires** depuis Bel-Air (ou entre deux lieux) avec heures de départ et d'arrivée, correspondances et plan du trajet.
- **Films et séries** : suggestions avec affiches, **note IMDb**, plateformes de streaming françaises et disponibilité dans **Plex** ; le bandeau défile avec ◀ ▶ et OK ouvre un menu des applis qui l'ont. Netflix s'ouvre simplement (l'appli ignore les liens directs depuis 2025).
- **Apple TV** : « mets YouTube », « cherche … sur YouTube ».
- **[Recettes](#recettes)** : « la recette du chili », « qu'est-ce qu'on mange ce soir ? ».
- Et aussi : maison (lumières, températures), programme télé, actualités, football, Wikipédia, agenda, minuteurs, volume et entrées de la TV, recherche web.
- **Mémoire** : les questions des 15 dernières minutes (« et demain ? », « et à Lyon ? ») et les notes « Souviens-toi que… ».

![Carte de l'assistant : « Je mange quoi ce soir ? »](docs/screenshots/assistant-recette.jpg)

Une fois un film ou une recette choisi, la carte se réduit en vignette en haut à droite et y reste (jusqu'à « Fermer ») ; la touche IA la rouvre.

## Recettes

L'onglet **Recettes** affiche le livre de recettes de la maison (un site perso, lu avec une clé en lecture seule configurée uniquement sur la TV dans `config/cuisine.txt`) : une grille de photos, puis la recette en grand, les ingrédients en colonnes puis une étape par page en gros caractères, avec un aperçu de l'étape suivante (« Ensuite »). ◀ ▶ tournent les pages, Retour revient à la grille. Les mêmes recettes s'ouvrent depuis le [panneau](#panneau-rapide) et l'[assistant](#assistant-vocal).

![Recettes](docs/screenshots/recettes.jpg)

![Recette · une étape](docs/screenshots/recette-etape.jpg)

## Actualités

Une édition plein écran inspirée d'Apple News : l'article à la une en grand avec sa photo et son titre, les quatre titres suivants à côté avec la source et l'heure relative (« il y a 2 h », « hier, 15:09 »). Les rubriques Paris, France, Monde et Bourse sont des pastilles à la couleur d'accent ; les titres s'affichent en entier.

| | |
|---|---|
| ![Actualités](docs/screenshots/actualites.jpg) | ![Article](docs/screenshots/article.jpg) |

L'article s'ouvre comme une double page de magazine : la photo (zoom lent), le titre et la progression à gauche, le texte à droite dans une colonne d'environ 70 caractères ; les pages glissent quand on les tourne. Le tout suit le thème clair ou sombre.

## Maison connectée

Tout passe par **Home Assistant** (local en priorité, accès distant en secours).

![Maison](docs/screenshots/maison.jpg)

- **Scènes** Bonjour, Bonne nuit, Film, Pause en un clic.
- **Volets** réglables finement (fermé, 25, 50, 75 %, ouvert), avec la position réelle affichée.

  ![Volets](docs/screenshots/volets.jpg)

- **Lampes** allumées/éteintes en un clic, groupe cuisine compris.
- **Lampes Govee** (néon du salon, lanterne du bureau, lampadaire, rétroéclairage TV et groupe de spots de la cuisine, allumables un par un) : un panneau façon app Govee avec luminosité, **mode musique** (styles Govee), options (DreamView, zones de lumière), **scènes Govee** (les plus populaires en premier, puis tout le catalogue par catégorie : 362 pour le néon, 107 pour la lanterne, noms en français), ambiances prêtes à l'emploi, couleurs et blancs. Allumage, luminosité et couleurs passent par le réseau local (instantané), seules les scènes passent par le cloud Govee.

  ![Panneau Govee](docs/screenshots/govee-panel.jpg)
  ![Catalogue de scènes Govee](docs/screenshots/govee-catalogue.jpg)

- **Mode cinéma automatique** : quand Plex ou Netflix joue sur l'Apple TV (ou Plex sur la TV), les lumières s'éteignent, le néon passe à 5 % et les volets se ferment ; à la pause, les lampes se rallument sans toucher aux volets, et à l'arrêt le néon retrouve son état d'avant le film.
- **Lampes IKEA** : OK allume ou éteint, un appui long ouvre le réglage de luminosité.
- **Félix**, le robot aspirateur : carte de l'appartement rafraîchie toutes les 8 s pendant le ménage, batterie, pièce en cours, entretien des brosses et filtres, **nettoyage sur mesure** (choix des pièces, aspirer / laver / les deux) et programmes enregistrés.

  ![Félix (carte floutée)](docs/screenshots/felix.jpg)

## Notifications sur la TV

Des popups s'affichent en haut à droite de l'écran **par-dessus n'importe quelle source**, Apple TV comprise, sans quitter le film : seules les touches OK et Retour sont réservées pendant qu'une popup est visible. OK la ferme, tout comme un clic central sur la télécommande de l'Apple TV (la lecture reste comme elle était).

![Popup sur la TV](docs/screenshots/popup.jpg)

- **Depuis Home Assistant** : le script « BelAir OS · Message à la TV » (titre, message, icône ou image d'une entité, durée) émet l'événement `belair_notify` ; la TV, abonnée en direct, l'affiche en une seconde. Un tableau de bord « BelAir OS » permet d'écrire un message ou d'envoyer des messages rapides.
- **Automatiques** : Félix a fini son ménage (avec sa carte) ou a besoin d'aide, pluie attendue dans l'heure.

## Vélos et Localiser

![Vélos](docs/screenshots/velos.jpg)

- **Vélos** : les 4 stations Vélib' les plus proches, numérotées comme sur le plan, et les vélos Lime disponibles à moins de 400 m ; → entre dans le plan pour voir l'autonomie de chaque Lime.

![Localiser](docs/screenshots/localiser.jpg)

- **Localiser** : les appareils de Localiser (intégration iCloud de Home Assistant) avec batterie et dernière localisation. OK centre la carte sur un appareil, CH +/− ou les boutons + et − règlent le zoom, de la rue au monde entier, et le bouton Déplacer permet de parcourir la carte avec les flèches, un appui long propose de le faire sonner (Annuler sélectionné par défaut).

| | |
|---|---|
| ![Appareil centré](docs/screenshots/localiser-appareil.jpg) | ![Code PIN](docs/screenshots/localiser-code.jpg) |

La page est protégée par un code à 4 chiffres choisi sur la TV (stocké haché sur la TV seulement) ; le clavier part toujours du 1 et n'affiche aucune sélection, pour que personne ne puisse lire le code.

## Divertissement

- **Apple TV** : la tuile d'accueil montre en direct ce qui est en lecture (titre, appli, illustration dans l'écran dessiné, progression).
- **Plex** : « Reprendre » (Continuer à regarder, À suivre) et « Ajoutés récemment » avec affiches, lus via le lecteur Plex de l'Apple TV ou de la TV ; OK ouvre Plex et lance le titre choisi.

  ![Plex](docs/screenshots/plex.jpg)

- **France 2 en direct** : une tuile du dock passe la TV sur l'Apple TV et lance le direct dans CANAL+ (≈ 4 s).

## Infos du quotidien

| | |
|---|---|
| ![Brief du matin](docs/screenshots/brief.jpg) **Brief du matin** — au premier allumage entre 5 h et 11 h : météo, métro, maison, électricité, Félix, Plex. | ![Météo](docs/screenshots/meteo.jpg) **Météo** — heure par heure (température, ressenti, pluie, vent) et 7 jours, avec source de secours. |
| ![Trafic](docs/screenshots/metro.jpg) **Information trafic** — passages en temps réel à Bel-Air dans les deux sens, état des 16 lignes de métro et 5 RER. | ![Bourse](docs/screenshots/bourse.jpg) **Bourse** (rubrique des Actualités) — CAC 40, Euro Stoxx 50, S&P 500, QQQ, NVIDIA, AMD, Micron, SanDisk, Alphabet, Apple, or, cuivre, EUR/USD ; graphique Jour à Max. |
| ![Énergie](docs/screenshots/energie.jpg) **Énergie** — 30 derniers jours, coût, moyenne, mois en cours. | ![Système](docs/screenshots/systeme.jpg) **Système** — santé de la TV en direct. |

La tuile météo annonce la **pluie dans l'heure** (prévision par quart d'heure). « Le saviez-vous ? » puise dans les anecdotes de la page d'accueil de Wikipédia (actuelles et archives), renouvelées chaque jour.

## Réglages et apparence

![Réglages](docs/screenshots/reglages.jpg)

- Volume, **luminosité et contraste par paliers de 5**, **mode d'image** (Dynamique, Standard, Éco, Cinéma…) choisi directement, mode jeu, son, minuterie.

  ![Mode d'image](docs/screenshots/mode-image.jpg)

- **Apparence** : une feuille dédiée pour choisir le thème (automatique, clair, sombre), le fond d'écran avec aperçus et la couleur d'accent (7 couleurs) ; fonds d'écran Classique, Météo, Affiche Plex, Aurore ou **Années 70** (soleil rétro rayé, crème et rouille).
- **Économiseur d'écran** pour l'OLED : horloge qui se déplace, météo, températures intérieures, métro.
- **Mouvement façon tvOS** : la tuile au focus se soulève avec un léger rebond et un reflet la balaie, OK l'enfonce, les pages s'enchaînent en fondu ; les panneaux de verre ont un reflet discret.
- L'image du programme en cours ne sert de fond à l'accueil que si elle est assez grande (pas d'image pixelisée).

![Applis](docs/screenshots/applis.jpg)

## Télécommande et vie privée

La tuile **Configuration** (Réglages, ou Centre de contrôle) ouvre une feuille en deux parties.

| | |
|---|---|
| ![Configuration](docs/screenshots/configuration.jpg) | ![Choix d'un raccourci](docs/screenshots/raccourcis.jpg) |

- **Raccourcis de la télécommande** : les boutons Netflix, Prime Video, Disney+, Samsung TV Plus, YouTube et IA peuvent ouvrir une appli de la TV, une **appli de l'Apple TV** (passage sur HDMI 1 puis lancement par Home Assistant), une entrée, l'accueil BelAir OS, ou ne rien faire. OK ouvre la liste, qui suggère l'appli équivalente en tête. Les touches sont capturées par le routeur de touches de la TV : elles fonctionnent par-dessus n'importe quelle appli et après un redémarrage.
- **Vie privée** : bloquer la publicité ciblée, l'analyse du visionnage, le suivi publicitaire, les assistants vocaux et l'IA. Chaque ligne affiche « Bloqué » ou « Autorisé ». Les services sont coupés par les fichiers d'arrêt prévus par Samsung (ils ne démarrent plus, même après un redémarrage) ; supprimer le fichier les rétablit. Une seule fois, une session root donne à BelAir OS l'accès à ce dossier (`recipes/privacy-access.sh`, avec sauvegarde et script de retour arrière). La reconnaissance du contenu à l'écran (ACR) n'a pas de tel fichier et n'est pas couverte.

## Mises à niveau Samsung bloquées

La TV tourne sous Tizen 10 (le root a été retrouvé après la mise à niveau). Une nouvelle mise à niveau du système pourrait fermer le root et effacer BelAir OS. Elle est bloquée sur la TV : applis de mise à jour désactivées, mise à jour automatique et mise à jour « autonome » coupées, recherche en arrière-plan masquée. Une automatisation Home Assistant remet ce blocage dès que la TV s'allume puis toutes les 2 h, BelAir OS remet ses propres réglages à chaque lancement et affiche un **bandeau rouge** si le blocage saute (par exemple après une coupure de courant). La seule barrière vraiment permanente reste un blocage sur la box des serveurs de mise à jour Samsung (`osb-v2.samsungqbe.com`, `osb.samsungqbe.com`, `otn2.samsungcloudcdn.com`, `qoe.samsungcloud.tv`).

## Architecture

```
┌───────────────────────────┐   app-control    ┌──────────────────────────────┐
│ Home (BixbyPromotion.dll) │ ───────────────▶ │ QuickLaunch (helper, réseau) │
│ interface NUI, pas d'accès│ ◀─────────────── │ Home Assistant, météo, IDFM, │
│ internet                  │   données JSON   │ franceinfo, Yahoo, Wikipédia │
└───────────────────────────┘                  └──────────────────────────────┘
```

- `launcher/src/Home.cs` — l'interface (pages, navigation télécommande, panneaux).
- `launcher/src/QuickLaunch.cs` — l'assistant réseau : il interroge les services, met les images en cache et répond à l'interface. Il capture aussi les touches de la télécommande pour les raccourcis et gère les fichiers d'arrêt des interrupteurs vie privée. Il reste actif 10 minutes et ouvre la connexion Home Assistant dès son démarrage ; les commandes ont leur propre file et ne patientent jamais derrière une lecture des états.
- Home Assistant pilote lampes, volets, scènes, Apple TV, Plex, Govee et Félix ; l'automatisation du mode cinéma vit dans Home Assistant.

## Installer et déployer

La préparation de la TV (accès root, sauvegardes, nettoyage, installation du launcher, restauration) suit la documentation de Quiet Tizen : [docs/quiet-tizen.md](docs/quiet-tizen.md), puis `docs/01-inventory.md` à `docs/09-recovery.md`.

Compilation :

```bash
python3 tools/build.py launcher --dotnet <dotnet6> --framework <assemblies Tizen extraites de la TV>
```

Le déploiement remplace `BixbyPromotion.dll` et `QuickLaunch.dll` sur la TV (copie, puis redémarrage vérifié du processus). La configuration Home Assistant (URL, jeton) se place sur la TV dans `res/ha-config.json` de QuickLaunch et **n'est jamais versionnée**.

## Données personnelles

Ce dépôt ne contient ni jeton, ni adresse, ni identifiant d'appareil :

- les fichiers propres à la maison (configuration Home Assistant, catalogues Govee avec adresses, captures brutes, sauvegardes) restent dans des chemins ignorés (`.local/`, `*.local.json`) ;
- les logos d'éditeurs extraits de la TV ne sont pas inclus ;
- les captures d'écran ci-dessus ont la carte, les prénoms et les adresses réseau floutés ;
- la position du domicile (centre du plan Vélos) est lue au démarrage dans Home Assistant (`zone.home`) et n'apparaît nulle part dans le code.

## Crédits

- [Quiet Tizen / Free My TV](docs/quiet-tizen.md) pour le launcher de base, les outils et la méthode — voir [NOTICE.md](NOTICE.md) et [docs/provenance.md](docs/provenance.md).
- Données : Home Assistant, Open-Meteo et MET Norway, Île-de-France Mobilités, Transitous, JustWatch, geo.api.gouv.fr et la Base Adresse Nationale, Vélib' Métropole et Lime (flux GBFS publics), fonds de carte © les contributeurs d'OpenStreetMap, franceinfo, Yahoo Finance, Wikipédia, bibliothèque de scènes Govee.
- Licence : voir [LICENSE](LICENSE).
