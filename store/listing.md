# Fiche Microsoft Store — NexusWpp

Textes à coller dans Partner Center (Descriptions dans le Store). Chaque fonction citée existe dans l'application.
Captures : `.\scripts\store_screenshots.ps1` (rendu réel avec la télémétrie réelle du PC) → `dist\store-screenshots\`. Ordre conseillé : cockpit 4K, réglages, logo personnalisé, ultra-large, portrait.
Logos Windows Store (affiche 9:16, zone 1:1, vignettes 300/150/71) : `dotnet run --project .\tools\ExportIcons` → `dist\store-logos\`.

---

## Français (fr-fr)

### Description courte

Votre PC en direct, en fond d'écran. CPU, GPU, NPU, RAM, SSD et réseau sur un cockpit animé derrière vos icônes, qui se met en pause tout seul quand une fenêtre le couvre.

### Description

NexusWpp transforme le bureau Windows en cockpit vivant. Derrière vos icônes, un tableau de bord animé affiche en continu l'état réel de votre machine : processeur, carte graphique, puce graphique intégrée, NPU, mémoire, chaque disque et réseau.

Aucun réglage n'est nécessaire : installez, et votre fond d'écran prend vie. NexusWpp détecte votre matériel et n'affiche que ce que votre PC possède réellement, avec une carte par disque.

Chaque carte donne l'état global d'un composant en quatre informations claires, mesurées comme le Gestionnaire des tâches ; la carte centrale montre l'utilisation en direct de chacun par rapport à sa capacité réelle.

Conçu pour rester léger :
• le rendu se met en pause dès qu'une fenêtre couvre le bureau, et reprend instantanément quand il redevient visible ;
• la télémétrie utilise les compteurs natifs de Windows et le pilote graphique : quelques millisecondes par mesure ;
• les animations restent sobres (12 images/s) ;
• avec l'économiseur d'énergie de Windows, les anneaux du logo s'immobilisent pour économiser la batterie.

Au centre, un radar relie chaque composant au logo et fait circuler des paquets de données au rythme de l'activité réelle. Les alertes « Charge élevée » et « Mémoire très utilisée » n'apparaissent qu'après plusieurs secondes de charge réelle, sans clignotement.

Vous pouvez changer de mode d'alimentation Windows d'un clic, directement sur le fond d'écran. Depuis l'icône de la zone de notification, remplacez le logo central par votre propre image, ou quittez l'application.

Confidentialité : tout est mesuré localement. Pas de compte, pas de publicité. NexusWpp ne collecte et n'envoie aucune donnée ; il utilise seulement un ping vers 1.1.1.1 ou 8.8.8.8 pour mesurer la latence internet. L'affichage repose sur WebView2, un composant de Microsoft : il se met à jour tout seul, envoie à Microsoft des données de diagnostic obligatoires, et les facultatives seulement si votre réglage Windows « Données de diagnostic » l'autorise.

### Fonctionnalités

- Fond d'écran animé avec cockpit système en temps réel, derrière les icônes du bureau
- CPU : charge, fréquence réelle, zone thermique, processus le plus gourmand
- Cartes NVIDIA : charge, fréquence en direct, température, ventilateurs, consommation et mémoire
- Puce graphique intégrée et NPU (Intel AI Boost et autres) : charge et mémoire
- RAM, SSD (activité, espace, débits, temps de réponse) et réseau (débit, type, ping)
- Pause automatique quand une fenêtre couvre le bureau, reprise instantanée
- Animations sobres à 12 images/s ; les anneaux du logo s'immobilisent avec l'économiseur d'énergie
- Changement du mode d'alimentation Windows d'un clic sur le fond d'écran
- Logo central personnalisable avec votre propre image
- Historique des 60 dernières secondes en filigrane dans chaque carte
- S'adapte à toutes les résolutions, à la mise à l'échelle et au mode portrait
- Démarre avec Windows ; pas de compte, pas de publicité, mesures faites sur votre PC
- Interface en français ou en anglais, selon la langue de Windows

### Mots-clés (7 max)

fond d'écran animé, moniteur système, cockpit, CPU GPU, température, NPU, widget bureau

### Nouveautés de cette version (1.1.12.0)

- Corrigé : un nom de disque très long ne déborde plus sur les mesures, et la température reste affichée.
- Corrigé : avec plusieurs disques sur un petit écran, les cartes affichent de nouveau toutes les mesures qui tiennent.
- Réglages : le texte sur le démarrage tient compte du démarrage prioritaire, et le message d'une image refusée donne ses deux limites (25 Mo et 40 mégapixels).
- Rappel de la 1.1.9.0 : confidentialité renforcée dans WebView2, réseau Hyper-V, cinq disques et plus, date dans la langue de l'interface.

---

## English (en-us)

### Short description

Your PC, live, as your wallpaper. CPU, GPU, NPU, RAM, SSD and network on an animated cockpit behind your desktop icons, which pauses itself whenever a window covers it.

### Description

NexusWpp turns the Windows desktop into a live cockpit. Behind your icons, an animated dashboard continuously shows the real state of your machine: processor, graphics card, integrated GPU, NPU, memory, every disk and network.

No setup needed: install it and your wallpaper comes alive. NexusWpp detects your hardware and only shows what your PC actually has, with one card per disk.

Each card gives the overall state of a component in four clear readings, measured like Task Manager; the center map shows the live use of each one against its real capacity.

Built to stay light:
• rendering pauses as soon as a window covers the desktop, and resumes instantly when it is visible again;
• telemetry uses native Windows performance counters and the graphics driver: a few milliseconds per reading;
• animations stay restrained (12 frames per second);
• with Windows energy saver on, the logo rings hold still to save battery.

In the center, a radar links every component to the logo, with data packets flowing at the pace of real activity. "High load" and "Memory nearly full" alerts only appear after several seconds of real load, without flickering.

Switch your Windows power mode with one click, right on the wallpaper. From the notification area icon, replace the center logo with your own image, or quit the app.

Privacy: everything is measured locally. No account, no ads. NexusWpp collects and sends no data; it only uses a ping to 1.1.1.1 or 8.8.8.8 to measure internet latency. The display relies on WebView2, a Microsoft component: it updates itself, sends Microsoft required diagnostic data, and optional data only if your Windows "Diagnostic data" setting allows it.

### Features

- Animated wallpaper with a real-time system cockpit, behind your desktop icons
- CPU: load, real clock speed, thermal zone, top process
- NVIDIA graphics cards: load, live clock, temperature, fans, power and memory
- Integrated GPU and NPU (Intel AI Boost and others): load and memory
- RAM, SSD (activity, space, throughput, response time) and network (throughput, type, ping)
- Automatic pause when a window covers the desktop, instant resume
- Restrained animations at 12 frames per second; the logo rings hold still with energy saver
- Switch the Windows power mode with one click on the wallpaper
- Customizable center logo with your own image
- Last 60 seconds of history drawn faintly in every card
- Adapts to every resolution, display scaling and portrait mode
- Starts with Windows; no account, no ads, measured on your PC
- English or French interface, following your Windows language

### Keywords (7 max)

live wallpaper, system monitor, hardware monitor, CPU GPU, temperature, NPU, desktop dashboard

### What's new in this version (1.1.12.0)

- Fixed: a very long disk name no longer runs over the readings, and the temperature stays visible.
- Fixed: with several disks on a small screen, the cards show every reading that fits again.
- Settings: the startup text takes Priority startup into account, and the message for a refused image names both limits (25 MB and 40 megapixels).
- Also in 1.1.9.0: more privacy in WebView2, Hyper-V network, five disks and more, date in the language of the interface.
