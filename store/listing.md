# Fiche Microsoft Store — NexusWpp

Textes à coller dans Partner Center (Descriptions dans le Store). Chaque fonction citée existe dans l'application.
Captures : `.\scripts\store_screenshots.ps1` (rendu réel avec la télémétrie réelle du PC, sous des noms d'applications et de modes d'alimentation neutres ; rien n'est lu à l'écran) → `dist\store-screenshots\`. À refaire quand les cartes ou les réglages changent. Ordre : cockpit 4K, logo personnalisé, ultra-large, portrait, réglages. Regarder chaque image avant l'envoi.
Vidéo (« Trailer ») : `nexuswpp-2027-launch.mp4` de NexusCommunication, 1920 × 1080, choisie pour le haut de la fiche ; vignette PNG 1920 × 1080 tirée de la vidéo. « 16:9 Super hero art », obligatoire pour que la vidéo s'affiche en haut : une image dédiée, sans texte ni interface, tirée de `store/art.html` ; jamais une capture du cockpit, Microsoft interdit le texte sur cette image.
Logos Windows Store (affiche 9:16, zone 1:1, vignettes 300/150/71) : `dotnet run --project .\tools\ExportIcons` → `dist\store-logos\`.

---

## Français (fr-fr)

### Description courte

Votre PC en direct, en fond d'écran. CPU, GPU, NPU, RAM, SSD et réseau sur un cockpit animé derrière vos icônes, qui se met en pause tout seul quand vos fenêtres couvrent tous vos écrans.

### Description

NexusWpp transforme le bureau Windows en cockpit vivant. Derrière vos icônes, un tableau de bord animé affiche en continu l'état réel de votre machine : processeur, carte graphique, puce graphique intégrée, NPU, mémoire, disques internes et réseau.

Aucun réglage n'est nécessaire : installez, et votre fond d'écran prend vie. NexusWpp détecte votre matériel et n'affiche que ce que votre PC possède réellement, avec une carte par disque interne qui a une lettre de lecteur.

Chaque carte donne l'état global d'un composant en quatre informations claires, mesurées comme le Gestionnaire des tâches ; la carte centrale montre l'utilisation en direct de chacun par rapport à sa capacité réelle.

Conçu pour rester léger :
• le rendu se met en pause dès que vos fenêtres couvrent tous vos écrans, et reprend instantanément quand le bureau redevient visible ;
• la télémétrie utilise les compteurs natifs de Windows et le pilote graphique : quelques millisecondes par mesure ;
• les animations restent sobres (12 images/s) ;
• avec l'économiseur d'énergie de Windows, les anneaux du logo s'immobilisent pour économiser la batterie.

Au centre, un radar relie chaque composant au logo et fait circuler des paquets de données au rythme de l'activité réelle. Les alertes « Charge élevée » et « Mémoire très utilisée » n'apparaissent qu'après plusieurs secondes de charge réelle, sans clignotement.

Vous pouvez changer de mode d'alimentation Windows d'un clic, directement sur le fond d'écran. Depuis l'icône de la zone de notification, remplacez le logo central par votre propre image, ou quittez l'application.

Confidentialité : tout est mesuré localement. Pas de compte, pas de publicité. NexusWpp ne collecte et n'envoie aucune donnée ; il utilise seulement un ping vers 1.1.1.1 ou 8.8.8.8 pour mesurer la latence internet, ou vers votre routeur si aucun des deux ne répond. L'affichage repose sur WebView2, un composant de Microsoft : il se met à jour tout seul, envoie à Microsoft des données de diagnostic obligatoires, et les facultatives seulement si votre réglage Windows « Données de diagnostic » l'autorise.

### Fonctionnalités

- Fond d'écran animé avec cockpit système en temps réel, derrière les icônes du bureau
- CPU : charge, cœurs P / E (processeurs hybrides), fréquence en direct, zone thermique (ACPI, si Windows la donne), processus en tête
- Cartes NVIDIA : charge, fréquence en direct, température, ventilateurs, consommation et mémoire
- Cartes graphiques AMD et Intel : charge et mémoire, température et ventilateurs si le pilote les donne
- Puce graphique intégrée : charge, rendu hybride, moteurs vidéo et mémoire
- NPU : charge et mémoire
- RAM (utilisée, compressée, appli en tête sur 10 minutes), une carte par disque interne avec lettre de lecteur (espace, débits, latence, température) et réseau (débit, utilisation du lien, latence)
- Pause automatique quand vos fenêtres couvrent tous vos écrans, reprise instantanée
- Animations sobres à 12 images/s ; les anneaux du logo s'immobilisent avec l'économiseur d'énergie
- Changement du mode d'alimentation Windows d'un clic sur le fond d'écran
- Logo central personnalisable avec votre propre image
- S'adapte à toutes les résolutions, à la mise à l'échelle et au mode portrait
- Plusieurs écrans : cockpit sur l'écran principal, fond assorti sur les autres
- Démarre avec Windows ; pas de compte, pas de publicité, mesures faites sur votre PC
- Interface en français ou en anglais, selon la langue de Windows
- Historique des 60 dernières secondes en filigrane dans chaque carte

### Mots-clés (7 max)

fond d'écran animé, moniteur système, cockpit, CPU GPU, température, NPU, widget bureau

### Nouveautés de cette version (1.1.16.0)

- Corrigé : un clic dans une autre application placée au-dessus du panneau d'alimentation ne part plus vers le fond d'écran.
- Corrigé : après une déconnexion du Bureau à distance, le fond d'écran reste en pause jusqu'au retour.
- Corrigé : une mesure illisible est montrée comme telle (réseau, disque verrouillé), jamais comme un zéro ou un total partiel.
- Corrigé : la charge du GPU, de l'iGPU et du NPU additionne exactement les petites activités.
- Corrigé : le logo choisi s'affiche même si les réglages sont fermés pendant l'import.
- Plus clair : le capteur ACPI s'appelle « Zone thermique », et les cœurs P / E indiquent leur temps d'occupation.

---

## English (en-us)

### Short description

Your PC, live, as your wallpaper. CPU, GPU, NPU, RAM, SSD and network on an animated cockpit behind your desktop icons, which pauses itself whenever your windows cover all your screens.

### Description

NexusWpp turns the Windows desktop into a live cockpit. Behind your icons, an animated dashboard continuously shows the real state of your machine: processor, graphics card, integrated GPU, NPU, memory, internal disks and network.

No setup needed: install it and your wallpaper comes alive. NexusWpp detects your hardware and only shows what your PC actually has, with one card per internal disk that has a drive letter.

Each card gives the overall state of a component in four clear readings, measured like Task Manager; the center map shows the live use of each one against its real capacity.

Built to stay light:
• rendering pauses as soon as your windows cover all your screens, and resumes instantly when the desktop is visible again;
• telemetry uses native Windows performance counters and the graphics driver: a few milliseconds per reading;
• animations stay restrained (12 frames per second);
• with Windows energy saver on, the logo rings hold still to save battery.

In the center, a radar links every component to the logo, with data packets flowing at the pace of real activity. "High load" and "Memory nearly full" alerts only appear after several seconds of real load, without flickering.

Switch your Windows power mode with one click, right on the wallpaper. From the notification area icon, replace the center logo with your own image, or quit the app.

Privacy: everything is measured locally. No account, no ads. NexusWpp collects and sends no data; it only uses a ping to 1.1.1.1 or 8.8.8.8 to measure internet latency, or to your router if neither answers. The display relies on WebView2, a Microsoft component: it updates itself, sends Microsoft required diagnostic data, and optional data only if your Windows "Diagnostic data" setting allows it.

### Features

- Animated wallpaper with a real-time system cockpit, behind your desktop icons
- CPU: load, P/E cores (hybrid processors), live clock speed, thermal zone (ACPI, when Windows reports it), busiest process
- NVIDIA graphics cards: load, live clock, temperature, fans, power and memory
- AMD and Intel graphics cards: load and memory, plus temperature and fans when the driver reports them
- Integrated GPU: load, hybrid rendering, video engines and memory
- NPU: load and memory
- RAM (used, compressed, top app over 10 minutes), one card per internal disk with a drive letter (space, read, write, latency, temperature) and network (throughput, link use, latency)
- Automatic pause when your windows cover all your screens, instant resume
- Restrained animations at 12 frames per second; the logo rings hold still with energy saver
- Switch the Windows power mode with one click on the wallpaper
- Customizable center logo with your own image
- Adapts to every resolution, display scaling and portrait mode
- Several screens: cockpit on the main one, matching background on the others
- Starts with Windows; no account, no ads, measured on your PC
- English or French interface, following your Windows language
- History of the last 60 seconds drawn faintly in every card

### Keywords (7 max)

live wallpaper, system monitor, hardware monitor, CPU GPU, temperature, NPU, desktop dashboard

### What's new in this version (1.1.16.0)

- Fixed: a click in another application placed over the power panel no longer goes to the wallpaper.
- Fixed: after a Remote Desktop disconnection, the wallpaper stays paused until you are back.
- Fixed: a reading that cannot be made is shown as such (network, locked disk), never as zero or a partial total.
- Fixed: GPU, integrated GPU and NPU load add up small activities exactly.
- Fixed: the logo you pick is shown even if the settings are closed during the import.
- Clearer: the ACPI sensor is called "Thermal zone", and the P / E cores show the time they are busy.
