# Changelog

All notable changes to this project are documented in this file.
The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions are the four-part Store
versions of the `VERSION` file. Entries before 1.0.65.0 are kept as they were published (in French), and the oldest
ones, from before version numbers, carry their date only. Versions without a Git tag have no comparison link.

## [Unreleased]

## [1.1.16.0] - 2026-12-29

### Changed
- CPU card of hybrid processors: the label reads "P / E BUSY" ("P / E OCCUPÉS" in French) instead of "P / E CORES". Both figures are
  the time the cores are busy, while the total follows Task Manager and counts the turbo clock: it can be higher than both.
- The Microsoft Store page says more exactly what NexusWpp does: the pause needs all screens covered, the cockpit is on the main
  screen, one card per internal disk with a drive letter, AMD and Intel graphics cards, the iGPU and the NPU apart, and an ACPI thermal zone on the CPU card. Its pictures no longer show the names of the processes of the PC they are made on, nor its user's own logo.

### Fixed
- CPU card: the sensor read through ACPI is named for what it is, "THERMAL ZONE (ACPI)" ("ZONE THERMIQUE (ACPI)" in French). It was
  called "TEMPERATURE (ACPI)" on the processor's card, although Windows does not say what a zone measures, and it stays at 28 °C on
  some desktops whatever the load.
- The privacy statement (README and Store page) names the ping to the router, used when neither 1.1.1.1 nor 8.8.8.8 answers.
- A click on a list of another application (7-Zip, for example) placed over the power panel no longer goes to the wallpaper, where it
  could change the Windows power mode without being seen.
- After a Remote Desktop disconnection, the wallpaper stays paused until the return. Windows recreates its window at that moment, and
  it went on working for nobody.
- Network card: when the rates cannot be read, it gets the same "stale" badge as the other cards, and a screen reader hears
  "unavailable" instead of 0 % when they never were. With two network cards, a total never misses the traffic of one: until both can
  be read, the rate is unknown.
- Desktop version: an update that stops while copying its files (disk full, file kept in use) puts the installed version back, with
  its uninstaller, instead of leaving a mix of both. When a file cannot be put back, or the installer is killed meanwhile, NexusWpp
  does not start on the mix: running the installer again first puts the previous files back.
- Desktop version: only one installation or uninstallation runs at a time. A second one says so and changes nothing.
- Closing the settings while an image is being imported no longer leaves the old logo on the wallpaper until the next start.
- Disk card: a disk with a volume that cannot be read (locked by BitLocker, for example) no longer shows 0 % used, or the use of its
  other volumes alone: the percentage is "—", or the last one read, marked as stale.
- GPU, integrated GPU and NPU load: many small users of the chip add up exactly. Each was rounded first, so ten of them at 0.4 %
  counted for nothing.
- The integrated graphics of Ryzen processors named "RX Vega 11 Graphics" keep their integrated GPU card when the BIOS reserves 1 GB
  or more for them, instead of being shown as a graphics card.
- Development scripts: the benchmark counts only the errors of its own run, the graphics profile compares with the page as it is, and
  the check before a release no longer says "ready" when GitHub could not be reached.

## [1.1.15.0] - 2026-12-28

### Fixed
- Turning priority startup off says so only once Windows has removed its task. A refusal was ignored: the settings announced it off, and
  the task went on starting NexusWpp.
- Network rates: when Windows does not give its list of adapters, the rate is unknown instead of zero.
- With two Wi-Fi cards connected, the signal shown is the one of the card named on the screen, no longer the best of both.
- Uninstalling the desktop version from a folder others may write to: it fails when a file is in use, with everything in place to try
  again, and NexusWpp leaves Installed apps once its folder is gone, no longer before.

## [1.1.14.0] - 2026-12-28

### Fixed
- Uninstalling the desktop version no longer reports success while a file of its folder is still in use: it says so (exit code 1 with
  `/silent`), and NexusWpp stays in Installed apps to try again. The files now go before that entry; only the running uninstaller is
  removed once it has closed. The Microsoft Store version is not concerned.

## [1.1.13.0] - 2026-12-26

### Changed
- A version is published only once the CI, CodeQL and Security checks of its commit are green. A check that fails, is
  cancelled or never ran stops the publication with a message that names it.
- About a quarter less graphics memory, with the same picture. Measured off screen at 2560 × 1440 on a GeForce RTX 4080
  SUPER, five alternated runs of each version, WebView2 processes only (medians): graphics memory 259 → 196 MB,
  reserved memory 478 → 416 MB while visible and 427 → 366 MB once covered. The processor load does not change beyond
  the noise of the measurement. What was kept for nothing:
  - a four-sample copy of the whole radar, that Chromium needs for a filled circle or a circular clip: discs are now
    round pen tips, and the center logo is the paint of one;
  - a second copy of the radar for its rounded corners, where nothing is drawn;
  - the center panel, drawn again every second with the clock, which now has its own layer;
  - the background gradient of each card, drawn into a texture of its size at every reading.

### Fixed
- Network card: rates that cannot be read for a moment keep the last ring and map value and leave a gap in the history, as
  every other card does, instead of an empty ring, a dash on the map and a zero in the history.
- On a PC whose traffic is read from the interface table (a Hyper-V switch), the network rates are measured in the first
  reading after a pause; they were missing for a second at each return to the desktop.
- Radar on a small panel: its scale follows the number of nodes as soon as a disk, a GPU or an NPU appears. It was
  measured again only at the next resize, so the size of the nodes depended on the order of events at startup.

## [1.1.12.0] - 2026-12-22

### Fixed
- A very long disk name no longer runs over the readings of its card, with five disks and more on a small desktop: it
  loses its last words, only where the whole name does not fit, and the temperature always stays.

## [1.1.11.0] - 2026-12-22

### Fixed
- Disk cards no longer hide readings that fit. Since 1.1.9.0, some small desktops kept only the space used: two or three
  disks at 960 × 540 (1080p at 200 %), four at 1024 × 768, five or six at 1504 × 1003 (3000 × 2000 at 200 %) or on a
  portrait 1080p screen. The limits were estimated; they are now measured on 45 formats with 1 to 8 disks, and the layout
  test checks both ways: nothing overlaps, and nothing that fits is hidden.

## [1.1.10.0] - 2026-12-22

### Fixed
- With four disks on a 1280 × 720 or 1280 × 800 desktop (1080p at 150 %), the disk cards show their four readings again:
  1.1.9.0 kept only the title and the dial there, though everything fitted. The layout test now checks it.
- Settings: with "Priority startup" on, the text says that this option launches NexusWpp, instead of sending to the
  Windows startup page, which has no effect then.
- Settings: the message for an image that cannot be used names both limits, 25 MB and 40 megapixels.
- README says to turn "Priority startup" off before uninstalling: Windows does not remove its logon task.

## [1.1.9.0] - 2026-12-22

### Security
- WebView2, the Microsoft component that displays the page, no longer sends its crash reports to Microsoft nor checks the
  reputation of sites (SmartScreen): only the local page is ever loaded.

### Fixed
- The privacy statement was wrong: it said that a ping was the only network use. WebView2 has a network activity of its
  own (its updates, its security lists, required diagnostic data, optional data if Windows allows it), which README and
  the Store page now say.
- With a Hyper-V external switch, the network card names the real adapter, Wi-Fi signal included, and shows its traffic.
  1.1.8.0 no longer said offline, but named the virtual adapter and stayed at 0 KB/s.
- Five fixed disks and more stay readable: three, then four cards per row, and the smallest cards keep the space used
  and the drive letter instead of printing their readings over each other.
- The date is in English when the interface is in English, whatever the language of Windows.
- Installer: an error message is shown in full, with the path of the log, and an old folder that could not be deleted is
  named at the end.
- The packages carry the licences of the components they ship (`THIRD-PARTY-NOTICES.txt`, `LICENSE.txt`).
- README, ARCHITECTURE and the security audit describe the priority startup task, the disk counters and held readings as
  they are.

## [1.1.8.0] - 2026-12-21

### Security
- Installer: only Administrators and SYSTEM are trusted as owners of `C:\nexuswpp`, no longer the current user, whose
  unelevated programs could plant files there. Every file and folder gets its owner and access rights explicitly, and
  all are checked before anything is launched. An older folder that does not qualify is replaced, without following links.

### Fixed
- In a Remote Desktop session, the wallpaper no longer freezes when the PC's own screen is off: the pause follows the
  display of the session, and never a display that is off while the desktop is watched from another PC.
- GPU load (integrated, AMD, Intel Arc) is the load of the busiest engine, compute and video included: a local AI model,
  a render or a video encode read about 0 %, next to a busiest process at 90 %.
- An NVIDIA card at full load reads 100 % and raises its alert. The load was scaled against the highest clock the driver
  knows, which no sustained load holds (about 85 % for a saturated RTX 4080 SUPER, under 60 % for a power-limited laptop).
- "Top over 10 min" no longer names a program that ran for a few seconds, or one closed during a long pause.
- Hybrid laptops: a discrete GPU put to sleep by Windows reads "Asleep" instead of "Sensors not responding".
- The NPU's adapter is recognized by its Windows type (compute only): at sign-in, the integrated GPU could be taken for it.
  It is looked up again after a driver update, instead of reading 0 % until the next start.
- Cancelling a shutdown or sign-out (another app has unsaved work) no longer leaves the PC without its wallpaper.
- The settings window left open while Explorer restarts still applies a new logo and still quits NexusWpp.
- The wallpaper goes back in place when Explorer moves the desktop layer after a monitor change.
- A discrete GPU that is unplugged or disabled leaves the screen within two minutes.
- Behind a Hyper-V external switch, in a virtual machine or on an IPv6-only network, the network card no longer says offline.
- A hardware query that fails at sign-in no longer blanks the others, and is asked again every minute.
- The busiest process is ranked before rounding (on a quiet PC, the first one listed was named), and its share is right on
  a PC with two processors.
- Uninstalling the EXE version no longer stops the Microsoft Store version or deletes its data.
- Uninstalling removes `C:\nexuswpp` even when the final window stays open for more than a minute.
- Installer texts are in French with accents on a French Windows, and in English everywhere else; a failed uninstall is no
  longer titled as an installation error.
- `benchmark_nexuswpp.ps1` reads the log where the app writes it, and stops when it is missing instead of reporting no
  errors.

### Changed
- The RAM node of the radar rests while the memory in use does not change: no data packet, and its ticks stand still. It
  still shows the memory in use.
- A release is published only after its installer has been installed, upgraded and uninstalled on the build machine.
## [1.1.7.0] - 2026-12-21

### Fixed
- The radar comes back whole after the graphics driver restarts (a driver update, a reset). Windows then empties what
  the page had drawn and resets its scale: the radar stayed smaller, off center (at 125 % display scaling and above),
  without its background or the bodies of its nodes, until NexusWpp was restarted. A test stops the graphics process
  of a real WebView2 and checks the radar afterwards.
- The NPU card shows on PCs with an AMD Ryzen AI or a Qualcomm Snapdragon NPU. The NPU was looked up by device names
  that only Intel's matched; it is now found by its Windows device class ("Neural processors" in Device Manager).
  Checked against the makers' device names, not on such a PC.

## [1.1.6.0] - 2026-12-16

### Fixed
- Two small coloured dashes (orange and purple) no longer show at the right edge of the radar, at the height of its
  center (seen at 2560 × 1440 and 125 %). The radar background was redrawn slightly resized whenever the display
  scaling gave the radar a fractional pixel width, and the resampling read one pixel column past the image, into
  leftover graphics memory. The background is now copied pixel for pixel, and the node bodies are drawn from a
  source that stays inside their transparent margin. The layout test checks every radar draw on every screen format,
  with a case for this desktop (iGPU, NVIDIA GPU, two disks).

### Changed
- WebView2 SDK 1.0.4402.50 (was 1.0.4370.26), taken as soon as it shipped: Dependabot no longer holds Microsoft packages
  (`Microsoft.*`, `System.*`) for 7 days.

## [1.1.5.0] - 2026-12-13

### Changed
- WebView2 SDK 1.0.4370.26 (was 1.0.4314.35).

## [1.1.4.0] - 2026-12-10

### Security
- Built with .NET 11.0.1, Microsoft's security update of 2026-12-08: the app and its installer carry the fixed runtime (self-contained), System.Management included.
  Nothing changes in how you use it; the update arrives like any other version.

### Fixed
- A crash no longer replaces the previous one in `crash.txt`: each crash is added with its date and version (256 KB,
  then `crash.txt.old`) and named in the log at the moment it happened.
- Only the app writes the user's log: a test runner or a tool that compiles the app's sources logs next to its own
  executable, even without the tests' redirection (the log held lines from `work\tests\bin\Debug`).
- Telemetry failures that were silently swallowed (NPU discovery, active power plan, power status) are logged once per
  cause.

### Changed
- The log no longer records the page's telemetry request after every resume (already logged as "Runtime resumed"):
  it pushed the errors out to `webview_debug.log.old`.
- Each start logs the real path of the log file; the README documents its two possible folders (standalone EXE and
  Store app).

### Removed
- CI: the zizmor workflow audit. CodeQL (language `actions`) and OpenSSF Scorecard already audit the workflows.

## [1.1.3.0] - 2026-11-30

### Fixed
- The CPU temperature and the ping no longer stand still when the system clock goes back (end of daylight saving
  time, a time correction): their 5-second throttles counted on the local time, so they held the old values for as
  long as the correction, up to an hour. They now count on the collector's own clock.
- When Explorer stays down for more than 30 seconds (a crash, a slow restart), the wallpaper keeps looking for the
  desktop layer every 2 seconds instead of ending the app until the next sign-in.
- Settings, "logs folder": the Store app opened its package folder even when the log is written in
  `%LOCALAPPDATA%\NexusWpp` (the folder left by a standalone install or a development build, which Windows then keeps
  using). The button now opens the folder that holds the log.
- A collector replaced after an Explorer restart no longer stays in memory behind the Windows network events, and
  closes its NVIDIA (NVML) session, so a later driver update cannot leave the library loaded with stale handles.

### Changed
- Behind a lock screen or with the display off, the windows are no longer enumerated four times a second: the pause
  is certain there.
- Tests log under `work\tests`, never in the user's own log (they wrote `%LOCALAPPDATA%\NexusWpp\webview_debug.log`,
  which the installed wallpaper can share).

## [1.1.2.0] - 2026-11-28

### Changed
- While the wallpaper is paused (desktop covered, session locked, display off), WebView2 is asked to give memory back
  (`MemoryUsageTargetLevel` `Low`, `Normal` again on resume); the page and the composed scene stay alive. Measured on
  the real desktop (2560×1440 at 125 %, `scripts\test_desktop_visual_resume.ps1 -DevBuild`, same day, against the
  previous build): after 3 minutes of pause the process group keeps 182 MB of physical memory instead of 497 MB, the
  committed memory does not change (461 MB against 471 MB), and the desktop comes back as fast as before (first frame
  35 ms after the covering window leaves, against 37 ms; 31 to 48 ms over the 13 scenarios with 30-second pauses,
  against 30 to 40 ms, one capture every 42 ms).

## [1.1.1.0] - 2026-11-28

### Fixed
- A power plan button no longer stays pressed when the wallpaper pauses while the mouse button is still down on it (a
  window covering the desktop, the session locking or the display turning off in the middle of a click): the mouse
  hook goes away with the pause, so the release never reached the page. A press still held when the hook stops is now
  released outside the page, and nothing is clicked.

### Changed
- Tests: clicks forwarded to the real WebView2 renderer (one click per press and release, a release outside the page
  clicks nothing, foreground, keyboard focus and mouse capture stay with the user), a release that arrives after the
  panel routing was withdrawn, and the pause following a virtual desktop switch (a cloaked window no longer covers the
  desktop; the paused wallpaper still presents the cockpit).
- CI actions updated (CodeQL 4.39.4).
- CI: TruffleHog removed from the security workflow; Gitleaks (CI and local pre-push gate) and GitHub secret scanning
  already cover secrets.

## [1.1.0.0] - 2026-11-27

### Changed
- Runs on .NET 11 (was .NET 10). The runtime is included in the Store package and the installer, so there is still
  nothing to install. Build: the .NET SDK is pinned to 11.0.100 in `global.json`.

## [1.0.72.0] - 2026-11-27

### Fixed
- The wallpaper animation no longer freezes after a start or a desktop reattachment: an animation frame could run
  between `radar.js` and `dashboard.js` (logo loaded, resize) and fail on `stepRingTweens`, which left the clock marked
  running with no next frame until the next pause. The clock now starts once every page script has run, and a frame
  that fails stops it so the next wake starts it again.
- Uninstalling with `NexusWppSetup.exe` always removes `C:\nexuswpp`: the delayed removal retried nothing and relied on
  `timeout`, which fails at once without a console, so it could run while the setup executable was still locked.

### Changed
- Tests on xUnit v3 4.0.3; CI actions updated (setup-dotnet 6.1.0, CodeQL 4.39.3, Scorecard 2.6.0, TruffleHog
  3.100.0, zizmor 0.8.1). Dependabot no longer proposes a new major of `System.Management` or
  `Microsoft.NET.ILLink.Tasks` alone: they follow the .NET runtime of the pinned SDK.

## [1.0.71.0] - 2026-11-09

### Changed
- Build: the version stamp is written from `VERSION` by MSBuild (`Directory.Build.targets`) for the app, the installer
  and the tests, so a plain `dotnet build` works from the IDE or the command line; `compile.ps1` no longer writes it.
  The .NET SDK is pinned in `global.json` (10.0.402, latest feature band), as in NexusKeypad.
- Changelog: versions without a Git tag are no longer shown as broken links.

### Fixed
- The center panel (clock, radar logo, buttons) sits on the screen's vertical middle in the wide three-column layout:
  the side columns are now equal (the right one was wider), which left it 64 px left of the middle on a 4096 px screen.

## [1.0.70.0] - 2026-11-07

### Fixed
- A missing `index.html` next to `nexuswpp.exe` is reported as an incomplete installation (`crash.txt`) instead of
  silently loading the page from `C:\nexuswpp`, a folder only the standalone installer uses.

### Removed
- `deploy_local.ps1` and `run.bat`, a second installation path that duplicated `NexusWppSetup.exe` (and announced a
  scheduled task while it wrote the Run key): the installer is the only one, for a local build too.
- `scripts/csc.ps1`, `scripts/host_sources.ps1` and the legacy `scripts/benchmark_fullscreen_suspend.ps1`. The graphics
  profile is now a real project, `tools/GraphicsProfile`, built by `scripts/profile_graphics.ps1`.

### Changed
- Dependabot also watches the NuGet packages of the tests and of both tools, and the changelog carries its comparison
  links.
- The performance counter test measures the sample's CPU time instead of wall-clock time, which failed under a loaded
  CPU while the sample itself stayed cheap.

## [1.0.69.0] - 2026-11-07

### Changed
- The NVIDIA GPU gauge shows the share of the card's capacity in use: busy time scaled by the current graphics clock
  over the card's maximum clock. An idle RTX 4080 SUPER at 210 MHz read 70 % while it used about 5 % of its power;
  it now reads about 5 %. When a clock is not reported, the gauge keeps the raw busy time.

### Fixed
- Store screenshots are declared by their exact output size, with a whole-pixel viewport: the 2560x1440 images came
  out 2561x1440 (a 1707-pixel viewport at scale 1.5). Each capture now checks the size of the PNG it saved.
- Store screenshots show fixed demonstration power plans in the screenshot's language instead of this PC's own plan
  names, which appeared in French on the English images.

## [1.0.68.0] - 2026-11-07

### Fixed
- The settings window speaks the language of the thread that builds it, read each time instead of once per process.
  The English Store screenshot of the settings window showed the French window, because the French one was built
  first in the same process. Regression test in the settings harness.

### Changed
- The C# feature tests (sensor, telemetry and alert rules, and the desktop coverage behind the pause) run on xUnit v3
  with Microsoft Testing Platform (`tests/NexusWpp.Tests`, `dotnet test`), from `test.ps1` and the CI. The coverage
  scenarios were not run by any script before.
- This changelog follows Keep a Changelog, in English; the release workflow and `tag_release.ps1` read its
  `## [VERSION] - date` sections.
- Commit messages and release notes are written in English.
- The icons are rendered by a .NET tool (`tools/ExportIcons`, Svg.Skia) instead of `scripts/export_icons.py` (Python and
  cairosvg): the build chain no longer needs Python. Same sizes and files; the versioned icons are unchanged.
- Every C# test runs on xUnit v3 (`tests/NexusWpp.Tests`): the host, settings window, mouse hook, runtime pause,
  responsive layout, Store screenshot and visual resume harnesses moved from standalone programs built by
  `scripts/csc.ps1` into the test project, which compiles every host source. The off-screen ones run with each
  `test.ps1` and in CI (the mouse hook test was run by neither); the ones that need the real desktop (Store screenshots,
  visual resume) and the exhaustive layout run are explicit tests, started by their scripts or
  `dotnet test --explicit only`. `test_settings.ps1`, `test_runtime_pause.ps1`, `test_responsive_layout.ps1` and
  `test_mouse_hook.ps1` are gone; the CI runs all of it in its `compile` job.
- The visual resume harness never activates a window: its covers are shown without activation and the user's windows
  are minimized without activating another one. It now fails if a cover, maximized or full screen included, takes the
  foreground, or if a window of the user is not back in its place and state, or the foreground not given back.
- CodeQL runs from a workflow file (`.github/workflows/codeql.yml`: actions, C# and JavaScript/TypeScript, default
  queries) instead of the repository's default setup, so that OpenSSF Scorecard credits the static analysis.

## [1.0.67.0] - 2026-11-06

### Fixed
- Priority startup tries again when Windows refuses the launch. At the restart of November 6 the priority startup task
  ran in the very second the session opened and Windows refused to activate the package (error 0xD0004001):
  NexusWpp did not start at all, and the Store startup, turned off while this task exists, did not take over. Task
  Scheduler now restarts NexusWpp every minute, three times at most, when the launch fails. An extra launch has no
  effect: the instance already open makes it quit at once.
- The task is rewritten at every NexusWpp launch, so that a task created by an earlier version gets this setting.
- Regression test: the created task holds the restart (every minute, three times).

## [1.0.66.0] - 2026-11-06

### Fixed
- Background curves move at a constant speed on screen. They advanced by a fixed step at each frame of the shared
  clock, but those frames do not always come exactly 83 ms apart: now and then a frame is shown one screen refresh
  later, and the curve slowed down by as much during that step. They now advance by the distance matching the time
  actually elapsed since the previous frame (two frames at most), so at a constant speed on screen. Same rate, same
  cost.
- Regression test: with one frame in five shown one refresh later, the curve speed stays within ± 12 %; the former
  calculation fails.

## [1.0.65.0] - 2026-11-06

### Fixed
- Background curves no longer stall or jump now and then. Their scrolling assumed one measurement every 1000 ms
  exactly, while real measurements arrive 905 to 1105 ms apart (host timer plus 10 to 112 ms of collection, measured on
  the real collector for 2 minutes). A late measurement froze the curve, an early one made it skip steps. The bench
  did not see it: it sent perfectly regular measurements.
- Each curve now keeps the path it still has to cover and advances by about one step per frame of the shared clock: a
  new measurement lengthens that path without moving the curve, and the speed is adjusted at each measurement (± 25 %
  at most) to stay a quarter of a second ahead. Simulated on the measured gaps: 78 stalls and 76 double jumps in
  2 minutes before, none after. Same rate (12 fps), same cost.
- Regression test: with measurements arriving 905 to 1105 ms apart, each frame advances the curve by 0.5 to 1.5 steps.

## [1.0.64.0] - 2026-11-06

### Cercles et barres harmonisés sur l'horloge commune

- Les cercles des jauges sautaient à chaque nouvelle valeur : leur glissement de 0,18 s ne faisait plus que deux pas depuis le passage à 12 images par seconde. Ils glissent maintenant sur 0,5 s, soit six pas de l'horloge commune.
- Les barres du bas des cartes glissaient à part, par une transition CSS à la fréquence de l'écran (60 images par seconde pendant 0,618 s à chaque mesure). Elles suivent maintenant la même horloge, la même durée et la même courbe que les cercles. Carte centrale, logos, cercles, barres et courbes de fond avancent ensemble, 12 fois par seconde.
- Mesuré hors écran à 5120 × 1440 (une mesure par seconde, médianes de six passages de 10 s) : GPU 3D 3,4 % → 2,6 %, CPU inchangé (20 % d'un cœur). Les courbes de fond avancent régulièrement (un pas toutes les 79 à 97 ms, aucun retard au moment des mises à jour, mise à jour des cartes en moins de 2 ms).
- Tests : cercles et barres encore en mouvement un quart de seconde après une nouvelle valeur, arrivés en 4 à 8 pas, sans transition CSS.

## [1.0.63.0] - 2026-11-06

### Plus de plantage quand le pilote NVIDIA est mis à jour

- Quand Windows Update installe un pilote NVIDIA, NexusWpp plantait (violation d'accès dans `nvml.dll`, impossible à rattraper) : la session NVML ouverte avec l'ancien pilote restait utilisée. Constaté deux fois le 06/11/2026 pendant l'installation du pilote 32.0.15.6614.
- NexusWpp relit avant chaque mesure l'identité du pilote du GPU (version, date d'installation, dernier démarrage du périphérique, état Plug and Play). Si elle change ou si le périphérique s'arrête, la session NVML est fermée et les dernières valeurs sont marquées périmées ; NVML n'est rouvert qu'une fois le nouveau pilote resté démarré 30 s, car une installation redémarre le périphérique plusieurs fois.
- Tests de non-régression : changement de pilote, pilote arrêté, attente de 30 s, identité stable du pilote réel.

## [1.0.62.0] - 2026-11-06

### Deux fois moins de GPU pour la même animation

- Sur secteur, l'horloge commune (carte centrale, logos, anneaux, courbes d'historique) passe de 24 à 12 images par seconde. Les courbes de fond continuent de glisser, en 12 petits pas par seconde au lieu de 24 ; sur batterie et en économiseur d'énergie, elles sautent toujours une fois par seconde.
- Mesuré hors écran à la taille d'un écran 5120 × 1440 (vraie page, médianes de quatre passages de 10 s, GPU 3D du groupe WebView2 / CPU en part d'un cœur) : 24 i/s avec courbes glissantes 6,8 % / 28 % ; 18 i/s 4,5 % / 27 % ; 12 i/s 4,0 % / 21 % ; 12 i/s avec courbes qui sautent 2,6 % / 21 % ; 8 i/s 2,0 % / 16 % ; sans animation 0 % / 10 %. Les halos des anneaux ne coûtent rien de mesurable. Le défilement continu des courbes coûtait à lui seul +3,1 points à 24 i/s (+0,7 mesuré sur 2560 × 1440).
- En watts, l'écart reste dans le bruit : la carte graphique reste à sa fréquence minimale (environ 1,2 W pour l'animation, à toute cadence).

## [1.0.61.0] - 2026-11-05

### Courbes d'historique : plus de saut au bord gauche

- Le bout gauche de la courbe de fond ne se coupe plus en sautant d'un échantillon vers l'intérieur à chaque seconde. Le point le plus ancien, placé à x = -1 hors de la carte, était pris pour « aucun tracé en cours » (même valeur -1 que le marqueur interne) : il restait détaché du reste, si bien que la courbe et son aire commençaient un échantillon plus loin. Le marqueur est désormais `null`.
- Test de non-régression : avec 61 échantillons, la courbe est un seul tracé qui part de x = -1.

## [1.0.60.0] - 2026-11-05

### Réseau en pourcentage entier

- Le nœud Réseau affiche l'utilisation du lien en pourcentage entier, comme les autres : un trafic inférieur à 1 % du lien s'affiche « 1 % » (au lieu de « 0,01 % »), seul un lien inactif affiche « 0 % ».

## [1.0.59.0] - 2026-11-05

### Courbes d'historique fluides, sans bout coupé

- Le bout gauche (le plus ancien) de la courbe de fond de chaque carte ne disparaît plus à chaque seconde pour revenir ensuite : un échantillon de plus est tracé hors de la carte et en sort en glissant.
- Sur secteur, la courbe avance à chaque image de l'horloge à 24 Hz au lieu de six pas par seconde : défilement continu, pour +0,7 point d'iGPU mesuré (`profile_graphics.ps1`). Sur batterie, en économiseur d'énergie ou animations Windows coupées, elle saute toujours une fois par seconde.

## [1.0.58.0] - 2026-11-05

### Fond d'écran rétabli après un plantage d'Explorer

- Quand Explorer plante ou est tué net, Windows détruit la fenêtre du fond d'écran (enfant de WorkerW) par le seul `WM_NCDESTROY`, sans `WM_DESTROY` : WinForms ne signalait pas la perte, NexusWpp restait dans la zone de notification avec un bureau noir. La fenêtre perdue est désormais reconnue à `WM_NCDESTROY` et recréée comme après un redémarrage normal d'Explorer.
- Test de non-régression : le parent du fond d'écran vit dans un autre processus, tué sans nettoyage ; le test échoue sans la correction.

## [1.0.57.0] - 2026-11-04

### Petite icône : le médaillon du site sans son inscription

- À 32 px et moins (barre des tâches, `icon.ico`, logos MSIX en petite taille), l'icône est le même médaillon que la grande, cerclage argent à circuits, losange et drapeau compris, avec seulement l'inscription « JULIENPIRON.FR » effacée. Le cerclage simplifié de la 1.0.56.0 disparaît.

## [1.0.56.0] - 2026-11-04

### Valeurs sur une ligne, noms de processus lisibles

- Aucune valeur de case ne passe à la ligne : « utilisé / taille » d'un disque, de la RAM et de la mémoire des GPU s'écrit en To avec une décimale à partir de 1000 Go (« 0,9 / 1,8 To », « 1.8 TB » en anglais), en Go entiers de 100 à 1000 Go (« 385 / 930 Go »), avec une décimale en dessous (« 23,1 / 31,3 Go »). Le test de disposition échoue si une valeur passe à la ligne, avec un disque simulé de 8 To et 128 Go de RAM.
- Noms de processus plus lisibles dans les petites cartes, par une table fixe (aucune lecture de fichier ni du registre) : « WebView2 » pour msedgewebview2, « Edge », « Defender » pour MsMpEng, « Studio Effects » pour WindowsStudioEffects, « Appli Windows » (« Windows app ») pour ApplicationFrameHost, qui héberge les applications du Store, etc. Les autres noms restent ceux de l'exécutable, raccourcis seulement si la case est trop étroite.

### Proportions au nombre d'or

- Libellé d'une case = valeur / φ : jusqu'à 11,1 px (0,618 lvw) pour des valeurs jusqu'à 18 px (1 lvw), au lieu de 12 px (0,7 lvw) ; rapport 1,62 au lieu de 1,5. Minimum de 9 px inchangé.
- Unité d'une jauge = valeur / φ² : 11,46 au lieu de 12 % de la jauge pour « % » (rapport 2,62 au lieu de 2,5), 9,17 au lieu de 8 % pour l'unité réseau (2,62 au lieu de 3).
- Durées : barres de mémoire 0,618 s (1/φ) au lieu de 0,55 s ; bordure et halo des cartes 0,382 s (1/φ²) au lieu de 0,4 s. Déjà au nombre d'or et gardés : rangée des accélérateurs des fenêtres basses et première ligne du portrait à 1,618.
- Non changés, pour garder la lisibilité et les 804 cas de disposition : largeurs des trois colonnes (1 / 1,22 / 1,12), taille de l'heure.

### Courbes des cartes par petits pas

- Les courbes d'historique en fond des cartes avancent par 6 petits pas par seconde au lieu d'un saut par seconde : chaque mesure est dessinée une fois, un pas à droite de sa place, puis le tracé est déplacé par une transformation du compositeur sur les images de l'horloge du centre (un pas toutes les 4 images à 24 i/s), sans mise en page ni nouveau dessin. Sur batterie, en mode économie ou avec les animations de Windows coupées, elles sautent toujours une fois par seconde.
- Mesuré hors écran (médianes de trois passages de 25 s, CPU WebView2 / iGPU 3D, images réelles du centre) : sans pas 10,9 % / 4,8 % / 24,4 ; 3 pas/s 8,0 % / 5,1 % / 24,5 ; 4 pas/s 10,3 % / 5,6 % / 24,4 ; 5,7 pas/s (24/φ³) 8,8 % / 4,8 % / 24,4 ; 6 pas/s 7,4 % / 5,3 % / 24,4 ; 6 pas/s avec le centre à 20 i/s 13,6 % / 4,8 % / 20,3. Le CPU reste dans le bruit de mesure ; 6 pas/s, calés sur l'horloge du centre, coûtent environ +0,5 point d'iGPU, et le centre reste à 24 i/s.

### Quatre cases par carte

- Chaque carte a exactement quatre cases de détail, avec des libellés sur une ligne ; un test le vérifie.
- Dans les cartes de demi-largeur (iGPU et NPU côte à côte, plusieurs disques), les libellés sont un peu plus petits pour tenir sur une ligne ; les valeurs gardent la taille des autres cartes. L'espace utilisé d'un disque perd sa décimale au-delà de 1000 Go (« 2491 / 3726 Go »).
- CPU : « CŒURS P / E 52 % / 27 % », la charge moyenne des cœurs performance et des cœurs efficacité des processeurs hybrides (classes d'efficacité des ensembles de CPU de Windows, `GetSystemCpuSetInformation`, lues une fois, appliquées au temps d'activité par processeur logique déjà relevé), au lieu de « Cœur le plus chargé ». Sur un processeur non hybride : « CŒURS / THREADS 8 / 16 ». Puis la température ACPI, la vitesse et le processus en tête.
- iGPU : « RENDU HYBRIDE Activé / Désactivé », ce que Windows déclare de l'adaptateur (type D3DKMT, `KMTQAITYPE_ADAPTERTYPE`, sans droits administrateur, relu une fois par minute) : le GPU dédié peut calculer la 3D des fenêtres affichées par l'iGPU. Activé sur ce PC (UHD 770 « HybridIntegrated », RTX 4080 SUPER « HybridDiscrete »). Puis la mémoire partagée, la vidéo et le processus en tête ; « Applis sur ce GPU » disparaît.
- GPU : la vitesse des ventilateurs rejoint la température (« TEMPÉRATURE 25 °C · 0 % ») ; « Applis sur ce GPU » et la case « Ventilateurs » disparaissent. Puis la mémoire GPU, la consommation et le processus en tête. Resizable BAR serait lisible par NVML (BAR1 de 16 Go, égal à la VRAM, sur ce PC) mais n'a pas de case.
- RAM : « EN TÊTE SUR 10 MIN », l'application qui a le plus de mémoire en moyenne sur environ 10 minutes, tous ses processus ensemble (moyenne glissante en mémoire, calculée sur le classement des processus déjà relevé toutes les 4 s). Le profil XMP / EXPO n'est pas affiché : Windows donne pour ces barrettes la même vitesse nominale et configurée (6400 MT/s), ce qui ne permet pas de savoir si un profil est appliqué.
- SSD : « TEMPS DE RÉPONSE » devient « LATENCE », comme sur la carte réseau.
- Réseau : réception et envoi dans la même colonne, comme lecture et écriture sur les SSD (type de connexion et latence dans l'autre).

### Un nœud par carte

- Le centre a un nœud par carte affichée : CPU, iGPU, GPU, NPU s'il existe, RAM, réseau et chaque disque (« SSD C: », « SSD D: », « HDD E: »), avec son temps d'activité. Un disque ajouté ou retiré ajoute ou retire son nœud, et l'orbite répartit de 5 à 10 nœuds sans chevauchement. Testé avec et sans NPU, de 1 à 4 disques (test de disposition, 804 cas).

### Icône sans carré sombre

- L'icône (appli, Store, MSIX, installeur) est le médaillon de julienpiron.fr sur fond transparent à toutes les tailles, comme sur le site : plus de carré sombre autour, et le losange en bas du cerclage reste entier (il était estompé avec les circuits intérieurs). Les SVG de `branding\` viennent du kit d'icônes Nexus (`sync_icons.py`) ; `scripts\make_medallion.py`, devenu inutile, est retiré.
- À 32 px et moins (barre des tâches, menu Démarrer, Explorateur, petites entrées de `icon.ico`), une petite icône remplace le médaillon : le cerclage argent tracé net, sans l'inscription « JULIENPIRON.FR » illisible à cette taille, et le pictogramme agrandi.

### 24 images par seconde réelles, moins de mises en page

- Sur secteur, la carte centrale dessine vraiment 24 images par seconde (24,3 mesurées), au lieu de 17,5 pour un réglage à 20 : l'attente de chaque image partait de la fin de la précédente, puis s'ajoutait à l'attente de l'image d'écran suivante. Les images sont maintenant calées sur une grille régulière, avec une tolérance d'une demi-image d'écran (durée mesurée une fois au démarrage). Sur batterie et en mode économie d'énergie, la cadence reste à 12.
- Mesuré hors écran (vraie page, télémétrie réelle, 2560 × 1440 à 125 %, médianes de cinq passages de 25 s) : 20 i/s d'avant 17,4 images, 7,3 % d'un cœur pour WebView2, 3,4 % d'iGPU 3D ; 24 i/s 24,3 images, 6,6 % (écart dans le bruit de mesure) et 4,7 % d'iGPU (+1,2 point).
- Courbes d'historique des cartes : un défilement continu (tracé une fois par mesure, puis glissé par le compositeur) a été essayé et mesuré à +23 points d'iGPU 3D, car sept calques larges comme les cartes sont recomposés à chaque image d'écran. Il n'est pas gardé : les courbes avancent toujours d'un cran par seconde.
- Environ 2 calculs de mise en page par seconde au lieu de 9 : l'ajustement des noms de processus mesure le texte sur un canevas, avec la largeur et la police de chaque case gardées en mémoire (rafraîchies quand la case change de taille), au lieu d'essayer chaque longueur dans la page ; les noms des modes d'alimentation sont ajustés quand ils changent ou que le panneau change de taille, plus à chaque mesure ; le rectangle du panneau d'alimentation envoyé à l'hôte est relu quand la page est remise en page ; les titres des cartes ne relisent la disposition que si un titre a changé.

### Cartes RAM, iGPU et GPU

- RAM : la vitesse (6400 MT/s), qui ne change jamais, retourne dans le titre (« RAM DDR5 · 6400 MT/s »). « Memory Compression », le magasin de mémoire compressée de Windows, n'est plus le « Processus en tête » (il était toujours premier sans rien dire des applications) : sa taille s'affiche dans une case « MÉMOIRE COMPRESSÉE », et le processus en tête est la vraie application la plus gourmande. « Défauts matériels/s » disparaît, avec sa lecture.
- iGPU : « Mémoire dédiée », presque jamais utilisée, disparaît. La température du pilote, quand il en donne une (WDDM), passe dans le titre, comme la fréquence du GPU.
- GPU : vitesse des ventilateurs lue par NVIDIA (NVML `nvmlDeviceGetFanSpeed`, en % du maximum, 0 % quand ils sont arrêtés au repos), en tr/min par WDDM pour les autres GPU quand le pilote la donne.
- Nœud réseau : une décimale sous 1 % (« 0,02 % »), un entier au-dessus.

### Une carte par disque

- Chaque disque fixe a sa carte, ajoutée automatiquement (comme la carte NPU) : le disque système d'abord, puis les autres par numéro ; ni USB, ni carte SD, ni disque virtuel ou image montée, ni lecteur réseau. Les cartes se partagent la place d'une carte (côte à côte, deux rangées de deux pour quatre disques) ; dans une fenêtre de moins de 500 × 460 px, seul le disque système reste. Les disques sont relus une fois par minute et leurs compteurs viennent de `PhysicalDisk` (instances « 0 C: », « 1 D: »), un disque par carte.
- Titre : type (« SSD », ou « HDD » pour un disque à plateaux), modèle sans sa capacité (déjà dans la carte) ni sa référence de pièce (« Micron_2400_MTFDKBA512QFM » → « Micron 2400 ») et température que le disque donne lui-même (« SSD Samsung 990 PRO · 48 °C »), lue sans droits administrateur (`IOCTL_STORAGE_QUERY_PROPERTY`, `StorageDeviceTemperatureProperty`, la source du Gestionnaire des tâches) toutes les 10 s sur secteur, 60 s sur batterie. Vérifié sur ce PC : 48 °C au repos, 54 °C après 50 s d'écriture continue, 53 °C 30 s plus tard.
- Test de disposition : 63 cas de plus, deux, trois et quatre disques simulés sur sept tailles d'écran.

## [1.0.55.0] - 2026-11-04

### Fréquence du GPU en direct

- Le titre de la carte GPU affiche la fréquence actuelle du cœur graphique, lue par NVML à chaque relevé du GPU (toutes les 5 s sur secteur, 15 s sur batterie), comme la vitesse de la carte CPU : « GPU RTX 4080 SUPER · 210 MHz » au repos, plus de 2 000 MHz en charge. La fréquence mémoire nominale de la 1.0.54.0 (« @ 11501 MHz ») disparaît, avec sa lecture NVML (`nvmlDeviceGetMaxClockInfo`) et WDDM (`MaxMemoryFrequency`).
- Une lecture périmée n'est pas affichée, et rien n'est affiché pour les GPU AMD et Intel : leurs capteurs WDDM donnent la fréquence mémoire, pas celle du cœur. La fréquence mémoire du moment n'a pas de case libre sur la carte (température, VRAM, consommation, processus) et n'est pas affichée.

### Cartes CPU, iGPU, RAM et SSD

- CPU : « TEMPÉRATURE (ACPI) » revient, à côté du « CŒUR LE PLUS CHARGÉ » ; la vitesse passe en dessous, à la place de « PROCESSUS / THREADS ». C'est la zone thermique ACPI de Windows, la seule température lisible sans pilote ni outil tiers : sur ce PC elle reste à 28 °C, d'où le « (ACPI) » du libellé. Le WMI ASUS de la carte mère (`ASUSManagement`, `AsusAtkWmi_WMNB`) demande les droits administrateur et un accès direct au matériel : il n'est pas utilisé. La zone n'est plus masquée tant qu'elle n'a pas bougé ; sans zone, la carte garde vitesse et processus / threads.
- iGPU : « PILOTE » laisse la place à « MÉMOIRE DÉDIÉE » (en Mo) et « MÉMOIRE GPU » à « MÉMOIRE PARTAGÉE » (en Go), les deux mémoires du Gestionnaire des tâches, chacune utilisée / taille ; la barre montre les deux ensemble. La température reste prioritaire quand le pilote la fournit.
- RAM : « MÉMOIRE VALIDÉE » et « FICHIER D'ÉCHANGE » laissent la place à « DÉFAUTS MATÉRIELS/S » (`\Memory\Page Reads/sec`, les « Fautes matérielles/s » du Moniteur de ressources : pages relues sur le disque parce qu'elles n'étaient pas en mémoire, fichier d'échange et fichiers ouverts en mémoire compris, donc aussi au lancement d'un programme ; 300 à 650/s ici en usage courant. Des valeurs durablement élevées avec une mémoire pleine signalent que la RAM manque vraiment) et à « VITESSE », la vitesse à laquelle les barrettes tournent (`ConfiguredClockSpeed`, plus seulement leur vitesse nominale) ; le titre devient « RAM DDR5 ». La lecture WMI du fichier d'échange une fois par minute disparaît.
- SSD : lecture et écriture dans la même colonne, temps de réponse sous l'espace utilisé.

### Centre : utilisation en % de la capacité réelle

- Chaque nœud montre une utilisation en temps réel, en %, et son libellé dit laquelle. CPU, iGPU, GPU : la charge. SSD : le temps d'activité du Gestionnaire des tâches (« TEMPS D'ACTIVITÉ »), qui compte aussi un disque saturé de petites lectures ; une part de la bande passante du lien PCIe resterait à quelques % dans ce cas. Réseau : l'utilisation du lien du Gestionnaire des tâches (« UTILISATION DU LIEN »), réception + envoi rapportés à la vitesse du lien donnée par Windows (2,5 Gb/s ici), et « — » quand Windows n'en donne pas : la vitesse supposée de 2 500 ou 500 Mb/s disparaît, de la carte aussi.
- RAM : aucun compteur de Windows ni du processeur lisible sans pilote ne mesure la bande passante mémoire. Le nœud garde la mémoire occupée, sous le libellé « MÉMOIRE OCCUPÉE ».

### Titres des cartes de même taille, jamais coupés

- Les titres des cartes iGPU et NPU avaient leur propre taille fixe de 13 px, contre 11 à 18 px selon l'écran pour les autres. Tous les titres ont maintenant la même taille : celle de la feuille de style, réduite juste assez pour que le titre le plus long tienne dans sa carte (`fitCardTitles`, mesuré sur le texte lui-même, à chaque changement de titre ou de taille de carte). Le titre GPU est mesuré avec la fréquence la plus longue (« · 8888 MHz ») : la valeur en direct ne fait pas changer la taille des titres toutes les 5 s.
- Titres plus courts : sans marques déposées, sans le nom du fondeur ni les mots génériques (« Intel », « NVIDIA », « GeForce », « Controller », « Graphics »…) : « CPU Core i7-14700K », « GPU RTX 4080 SUPER · 210 MHz », « iGPU UHD 770 », « RAM DDR5 » (capacité et vitesse sont dans la carte), « SSD Samsung 990 PRO 1TB », « RÉSEAU Ethernet I226-V ».
- Une alerte (« Charge élevée ») qui ne tient pas à côté du titre passe en dessous au lieu de couper le titre ; dans une carte basse, le titre passe sur deux lignes. Dans les plus petites cartes (fenêtres de 800 × 450), l'alerte reste lue par les lecteurs d'écran et l'état se voit à la bordure orange ou aux valeurs grisées. Les valeurs de détail des cartes iGPU et NPU ont la même taille que celles des autres cartes.
- Test : le test de disposition (741 cas) vérifie qu'aucun titre ne déborde et que tous les titres ont la même taille.

### Textes en français et en anglais

- La page suit la langue d'affichage Windows de l'utilisateur, comme le menu de la zone de notification et la fenêtre de réglages : l'hôte la donne à WebView2 (`CoreWebView2EnvironmentOptions.Language`), et la page passe en français pour le français, en anglais sinon (et non plus en français quand la langue est inconnue).
- Libellés revus, avec les termes du Gestionnaire des tâches quand il en a : « TOP PROCESSUS » → « PROCESSUS EN TÊTE » (« BUSIEST PROCESS »), « CADENCE » → « VITESSE » (« SPEED »), « PROC / THREADS » → « PROCESSUS / THREADS », « VRAM » → « MÉMOIRE GPU » (« GPU MEMORY »), « PUISSANCE GPU » → « CONSOMMATION » (« POWER DRAW »), « RECEVOIR (DÉBIT) » / « ENVOYER (DÉBIT) » → « RÉCEPTION » / « ENVOI » (« RECEIVE » / « SEND »), « PING RÉSEAU » → « LATENCE » (« LATENCY »), « COMMITTED MEMORY » → « COMMITTED », « Capteurs périmés » → « Capteurs sans réponse » (« Sensors not responding »), « Data expired » → « Data out of date ». Les noms des modes d'alimentation viennent de Windows et ne sont pas traduits par NexusWpp.
- Test `scripts/tests/i18n.test.js` (lancé par `test_features.ps1`) : il échoue si un texte manque dans une des deux langues, si la page utilise une clé non traduite ou si une clé traduite n'est plus utilisée.

## [1.0.54.0] - 2026-11-04

### Animation plus fluide pour presque rien

- Sur secteur, le radar, ses particules, les anneaux des logos et l'animation des jauges passent de 12 à 20 images par seconde (11,2 → 17,5 images réellement produites, +56 %). Sur batterie et en mode économie d'énergie de Windows, la cadence reste à 12 ; la mise en veille complète au repos, quand le bureau est couvert (plein écran) ou l'écran éteint ne change pas.
- Mesuré hors écran (fenêtre sans activation, vraie page, télémétrie réelle de l'hôte, 2560 × 1440 à 125 %, i7-14700K et UHD 770, médiane de trois passages de 25 s), en points d'un cœur logique (CPU de l'hôte + processus WebView2) et d'occupation 3D de l'iGPU : 12 i/s 6,9 % et 2,4 % ; 20 i/s 7,4 % et 3,2 % ; 24 i/s 9,1 % et 4,0 % ; 30 i/s 8,8 % et 4,5 % (24,8 images produites) ; 60 i/s 14,5 % et 7,0 % (42,8 images). 20 est le meilleur rapport : +56 % d'images pour +0,4 point de CPU et +0,9 point d'iGPU ; aller au-delà coûte quatre à cinq fois plus de CPU par image gagnée. Aucun capteur d'énergie n'est lisible sur ce PC sans pilote (ni compteur Windows « Energy Meter » ni RAPL).
- Les mouvements (particules, rotation des orbites, éclats du cœur) suivent le temps réellement écoulé entre deux images au lieu d'avancer d'un pas fixe par image : même vitesse à 12 ou à 20 i/s, et pas de saut au réveil. Les anneaux des logos tournent d'un pas par image au lieu de 180 et 144 crans fixes.
- Les barres de mémoire (iGPU, GPU, NPU) s'animent par `transform` sur le compositeur au lieu de `width` : mesuré avec trois barres changeant chaque seconde, 73 → 7 calculs de mise en page par seconde, 24,4 → 16,3 % d'un cœur et 12,8 → 7,5 % d'iGPU.
- Les anneaux des jauges gardent leur animation de 0,18 s : un glissement sur 1 s coûte +2,3 points d'un cœur (le contour d'un anneau sous son halo est repeint à chaque image, il ne peut pas passer par le compositeur), plus que tout le passage de 12 à 20 i/s.

### Informations exactes à l'écran

- Carte SSD : « ESPACE DISQUE 547,1 Go / 930 Go » donnait l'espace libre à côté d'un anneau qui montre l'espace occupé (41 %). Le texte devient « ESPACE UTILISÉ 378,0 / 930 Go », comme l'anneau.
- Carte CPU : « ZONE THERMIQUE 28 °C » était la zone ACPI de la carte mère, figée (301 K constants sur ce PC), pas la température du processeur. L'hôte ne la signale plus que lorsqu'elle a bougé d'au moins 1 °C depuis le démarrage, et la page la nomme alors « ZONE THERMIQUE ACPI ». Sinon la case montre le cœur logique le plus occupé (« CŒUR LE PLUS CHARGÉ 35 % », temps d'activité par processeur logique, compteur `% Processor Time` : un fil saturé y apparaît même quand la moyenne reste basse), puis les caches L2 / L3 sur un PC sans ce compteur.
- Nœud RAM du radar : « ACTIVITÉ RAM 37 % » était un mélange inventé de charge CPU, d'activité disque et de défauts de page, à côté d'une jauge RAM à 61 % (mémoire utilisée). Le nœud montre maintenant la mémoire utilisée, comme la jauge (« MÉMOIRE UTILISÉE »). L'hôte ne lit plus le compteur de défauts de page, qui ne servait qu'à ce calcul.
- Nœud réseau du radar : « RÉSEAU 2 % » était la racine carrée de la part du débit du lien, sans unité compréhensible. Il montre le débit mesuré, reçu + envoyé, comme la carte (« 16 Ko/s », « 2,4 Mo/s »), en réduisant la police si le texte dépasse le nœud ; la part du lien ne règle plus que le rythme des particules.
- Carte GPU : le titre « … @ 405 MHz » affichait la fréquence mémoire du moment, lue comme la vitesse du GPU. Il affiche la fréquence mémoire nominale, une caractéristique comme la vitesse de la RAM (« @ 11501 MHz », NVML `nvmlDeviceGetMaxClockInfo`, ou WDDM `MaxMemoryFrequency` pour les autres GPU).
- Carte RAM : « MÉMOIRE VIRTUELLE » devient « MÉMOIRE VALIDÉE », le terme du Gestionnaire des tâches pour la mémoire engagée sur la limite (RAM + fichier d'échange) ; l'anglais disait déjà « COMMITTED MEMORY ».
- Les sous-titres des nœuds, calculés à chaque relevé mais jamais dessinés (dont une température CPU), disparaissent.
- Tests : cœur le plus occupé (totaux ignorés, plafonné à 100), fréquence nominale WDDM, nœuds RAM et réseau alignés sur leurs cartes, texte SSD, les deux formes de la case CPU dans le test de disposition, cadence de 20 Hz sur secteur et de 12 Hz sur batterie et en économie d'énergie.

### Code C# au niveau de .NET 10

- Les 91 appels natifs de l'hôte et de l'installeur passent de `DllImport` à `LibraryImport`, comme NVML : le marshalling est généré à la compilation au lieu d'un stub construit au premier appel. Points d'entrée Unicode explicites (`GetClassNameW`, `FindWindowW`, `PdhGetFormattedCounterArrayW`…, dont dix qui se résolvaient en `…A`), tampons sur la pile au lieu de `StringBuilder`, structures blittables passées par `ref`, `in` ou `out`, `sizeof` au lieu de `Marshal.SizeOf(typeof(…))`, `SetLastError` gardé seulement là où l'erreur est lue (crochet souris). Aucun appel n'est resté en `DllImport`.
- Les DLL natives de l'hôte et de l'installeur ne sont plus cherchées que dans System32 (`DefaultDllImportSearchPaths`) : un `wintrust.dll` déposé à côté de l'installeur, lancé en administrateur depuis le dossier Téléchargements, n'est plus chargé à la place de celui de Windows.
- Le crochet souris, les compteurs PDH et les capteurs D3DKMT lisent les structures natives en place, sans boxing ni tampon alloué à chaque événement ou relevé.
- Analyse stricte à la compilation de l'hôte, de l'installeur et des programmes de test (`scripts/csc.ps1`) : références nullables (`<Nullable>enable</Nullable>`), analyseurs .NET recommandés (`latest-recommended`) et règles de style de `.editorconfig` (`EnforceCodeStyleInBuild` : `using` inutiles, code mort, redondances), en erreur pour l'hôte et l'installeur. Une seule règle coupée, CS1591 (documentation XML des membres publics) : ce sont des applications, la passe de documentation ne sert qu'à détecter les `using` inutiles et son fichier n'est pas livré.
- Trouvé par l'analyse : le collecteur de télémétrie d'une fenêtre remplacée après un redémarrage de l'Explorateur gardait ses deux requêtes PDH ouvertes jusqu'à la fermeture de NexusWpp ; elles sont fermées avec la fenêtre, une fois la collecte en cours terminée. Trois champs écrits mais jamais lus disparaissent (LUID numérique de l'iGPU, heures du dernier relevé mémoire et GPU).
- Conversions des valeurs WMI et du registre, comparaisons et formats du journal explicitement invariants ou ordinaux.
- Tailles de cache du processeur : l'hôte les envoie en nombre invariant (« 24.0 Mo ») au lieu du format régional de Windows, et la page les affiche dans la langue de l'interface NexusWpp (« 24,0 Mo » en français, « 24.0 MB » en anglais), comme les autres mesures. Testé sous un format Windows français et dans les deux langues de la page.
- Les programmes de test et les outils de mesure compilent aussi avec les avertissements en erreur (`TreatWarningsAsErrors` dans `scripts/csc.ps1`) ; ceux qui ne reprennent pas les sources de l'hôte reçoivent la version d'assembly du SDK. La fenêtre hors écran du test de disposition refuse explicitement l'activation (`WS_EX_NOACTIVATE`, `ShowWithoutActivation`) : `test_responsive_layout.ps1` ne prend plus le premier plan ni le clavier à la personne qui utilise le PC.
- Même règle pour les fenêtres de `test_settings.ps1` (la vraie fenêtre de réglages, montrée hors écran avec un crochet de test qui ne change rien pour l'utilisateur), de `test_runtime_pause.ps1` et de `profile_graphics.ps1`, qui s'ouvre aussi hors de l'écran au lieu d'en occuper le centre. La fausse fenêtre de fond d'écran de `HostRegression` (`test_features.ps1`) refuse elle aussi l'activation, comme les fenêtres de `store_screenshots.ps1` (la capture des réglages reste à l'écran, au premier plan visuel mais sans prendre le clavier).
- Le MSIX et l'installeur ne livrent plus `Microsoft.Web.WebView2.Core.xml` ni `Microsoft.Web.WebView2.WinForms.xml`, la documentation IntelliSense du paquet WebView2 que l'application ne lit jamais (`PublishReferencesDocumentationFiles`) : le MSIX construit ne contient plus que ses trois fichiers XML de paquet (manifeste, carte des blocs, types).
- Mesuré hors écran, collecteur de l'hôte chaque seconde, trois passages de 90 s alternés avant et après : collecte médiane inchangée (6 ms), temps CPU de la sonde 0,061 % → 0,041 % d'un PC à 28 cœurs logiques.

### Mesures alignées sur le Gestionnaire des tâches

Audit sur un i7-14700K, UHD 770 et RTX 4080 SUPER : chaque champ de la télémétrie comparé au même moment aux compteurs Windows (CIM), à `nvidia-smi`, `Get-NetAdapter`, `Get-Volume` et WMI.

- Top processus : sous Windows, plusieurs processus du même nom (13 `ChatGPT`, 7 `Antigravity`…) portaient tous la mémoire du dernier d'entre eux, car le compteur `Process` répète le nom sans suffixe ; le plus gros consommateur de RAM pouvait ainsi être manqué. Le classement lit désormais `Process V2` (Windows 11, instances `nom:pid`) et, sous Windows 10, apparie chaque instance à la sienne. Le même relevé donne le nom des processus clients du GPU, de l'iGPU et du NPU, sans cache qui garde le nom d'un pid réattribué.
- Charge CPU : `% Processor Utility`, la valeur du Gestionnaire des tâches (travail rapporté à la fréquence de base, plafonné à 100 %), au lieu du seul temps occupé ; sur ce PC en turbo, l'ancienne valeur était environ moitié moindre (10 % contre 20 %).
- RAM « mise en cache » : listes en attente plus pages modifiées, comme le Gestionnaire des tâches, au lieu d'y ajouter le cache système (environ 1 Go de trop ici). « Disponible » et la RAM utilisée de la carte centrale viennent de Windows (11,1 Go) au lieu d'un pourcentage entier appliqué à la mémoire installée (11,5 Go).
- Activité du SSD : temps d'activité du Gestionnaire des tâches (`100 − % Idle Time`), au lieu du maximum entre `% Disk Time` et une estimation par le débit rapportée à 2 500 Mo/s.
- VRAM de l'iGPU : mémoire dédiée plus partagée, comme son total.
- Les adaptateurs graphiques sont relus chaque minute (environ 0,1 ms), et non plus seulement dans les 10 minutes qui suivent le démarrage : un GPU activé, branché ou dont le pilote est mis à jour plus tard est retrouvé, avec la version et la date de son pilote. NVML rouvre sa session quand le GPU n'y figure plus (mise à jour ou redémarrage du pilote).
- Page : une mesure illisible pour un tick (`-1` envoyé par l'hôte) n'est plus affichée telle quelle (« -1 / -1 » en processus/threads, « -1,0 Mo/s », « -1,0 ms », « -2 Ko/s ») : la dernière valeur reste, grisée, ou « — » si aucune n'a été reçue. Même règle pour la cadence CPU.
- Le champ `cpu.handles`, toujours 0, disparaît ; les champs `totalGb` des GPU sont arrondis (16 Go) au lieu d'être tronqués (15 Go).
- Tests : classement des processus aux noms répétés, instances `Process V2` uniques, temps d'activité disque, mémoire iGPU, dates de pilote, une collecte réelle (charge CPU, RAM, disque), et aucune valeur négative affichée par la page.

### iGPU et GPU retrouvés après un démarrage précoce

- Les adaptateurs graphiques sont recherchés à nouveau au plus une fois par minute ; un adaptateur dont l'identifiant (LUID) ne s'ouvre plus (pilote redémarré) est remplacé. Lancé 16 s après le démarrage, avant que le pilote Intel ait inscrit le LUID de la session, NexusWpp laissait la carte iGPU vide (charge, décodage, encodage, VRAM, processus) jusqu'à sa fermeture.

### Releases

- `SHA256SUMS.txt` est écrit avec des fins de ligne LF : `sha256sum -c SHA256SUMS.txt` le lit tel quel (celui de 1.0.53.0, en CRLF, demande `tr -d '\r'`).

### Télémétrie moins coûteuse

- Les capteurs NVIDIA (charge, température, fréquences, consommation, VRAM) sont lus par NVML, la bibliothèque du pilote NVIDIA (`nvml.dll` de System32, via `LibraryImport`), au lieu de lancer `nvidia-smi.exe` toutes les 5 s. Mêmes champs, même rythme (5 s sur secteur, 15 s sur batterie, recul jusqu'à 60 s après échec, aucune lecture d'un GPU en veille) ; sans NVML, les capteurs WDDM prennent le relais comme avant. La source affichée devient `nvml`.
- Le message de télémétrie envoyé à la page est écrit par `Utf8JsonWriter` au lieu d'environ 60 champs positionnels assemblés à la main ; même structure JSON, et une valeur non finie ne peut plus rendre le message invalide. Le double `JsonString` disparaît (réponse du changement de plan d'alimentation comprise).
- Les drapeaux partagés avec le pool de threads (`telemetryCollectPending`, `runtimeSuspended`, `isClosing`) sont `volatile`.
- Mesuré hors écran sur 2 min (RTX 4080 SUPER, collecteur de l'hôte chaque seconde) : 1,8 s → 1,06 s de CPU (−41 %), 44 → 0 processus enfants, collecte moyenne 15,7 → 7,0 ms.

### Affichage net sur plusieurs écrans

- NexusWpp et son installeur sont désormais conscients du DPI de chaque écran (per-monitor v2, `<ApplicationHighDpiMode>` appliqué par `ApplicationConfiguration.Initialize()`), au lieu du seul DPI système (`SetProcessDPIAware`). Windows n'étire plus leur image : le fond reste net sur des écrans à mises à l'échelle différentes, ou après un changement d'échelle sans fermer la session.
- Les clics du panneau des modes d'alimentation tombent au bon endroit sur ces configurations : le hook souris, la fenêtre, les zones de travail des écrans et Chromium parlent tous en pixels physiques.
- L'échelle de secours du panneau vient du DPI réel de la fenêtre (`GetDpiForWindow`) au lieu de la valeur `AppliedDPI` du registre ; le changement temporaire de contexte DPI du contrôle de couverture disparaît.
- La fenêtre de l'installeur se met à l'échelle de l'écran où elle s'ouvre, et se redimensionne si elle change d'écran.
- Test : `test_mouse_hook.ps1` vérifie que l'hôte compilé démarre bien en per-monitor v2.

## [1.0.53.0] - 2026-11-04

### Releases construites par GitHub

- Chaque nouvelle version est construite, testée et publiée par GitHub (`.github/workflows/release.yml`), plus sur le PC : `test.ps1`, paquet Store, installeur, `SHA256SUMS.txt` et attestation de provenance Sigstore, attachés à la release immuable `v<VERSION>` avec sa section du changelog.
- Le Store reçoit le MSIX de la release (`scripts/tag_release.ps1 -Download` le télécharge et vérifie son attestation) ; `tag_release.ps1` vérifie sinon qu'une version est prête avant le push.
- L'installeur n'est plus signé par un certificat auto-signé, qui ne prouvait rien : il reste non signé, et son origine se vérifie par `gh attestation verify NexusWppSetup.exe --repo pironjulien/NexusWpp`.

### Audit .NET 10

- La température CPU est lue par le compteur de performances `\Thermal Zone Information(*)\Temperature`, échantillonné avec les autres, au lieu d'une requête WMI toutes les 5 s qui réveillait le service WMI. Même valeur (zone thermique Windows) ; la lecture ACPI reste en secours.
- Le code de l'hôte est précompilé (ReadyToRun) pour un premier démarrage plus rapide à l'ouverture de session ; l'installeur passe à 111 Mo.
- Tout avertissement du compilateur bloque désormais la compilation, pour l'hôte comme pour l'installeur.
- Retirés : la lecture de version Windows par `RtlGetVersion` (.NET donne la vraie version) et la variante 32 bits de `GetWindowLong` (hôte x64 seulement).
- Installeur : le contrôle des chemins de l'archive exige le séparateur de dossier (un dossier voisin comme `C:\nexuswpp-x` est refusé) ; le téléchargement de WebView2 a un délai global de 5 minutes.
- Releases GitHub immuables, comme sur les autres produits Nexus.

### Installeur en .NET 10

- `NexusWppSetup.exe` est désormais une seule exe .NET 10 autonome et compressée (`installer/NexusWppInstaller.csproj`) au lieu d'un programme .NET Framework 4.8 : tout le produit est en .NET 10. Elle pèse 102 Mo, runtime compris.
- Le signataire du programme d'installation WebView2 téléchargé est lu dans la vérification WinTrust elle-même, au lieu de l'API obsolète `CreateFromSignedFile`.
- En mode `/silent`, un échec ne bloque plus sur une boîte de dialogue : le code de sortie et le journal le signalent.
- La CI installe et désinstalle l'installeur en silencieux à chaque envoi (`scripts/test_installer.ps1`).

### Sécurité de la CI

- Audit des workflows par zizmor, comme sur les autres produits Nexus (l'entrée du 31/10 le disait présent, il manquait).
- Badge de version du README lu sur la dernière release au lieu d'être figé à 1.0.49.
- SDK WebView2 1.0.4314.35 ; Dependabot suit aussi le projet de l'installeur.

## [1.0.52.0] - 2026-11-04

### Passage à .NET 10

- NexusWpp tourne désormais sur .NET 10, comme les autres produits Nexus, au lieu du .NET Framework 4.8. Le paquet Store et l'installeur embarquent le runtime : rien à installer de plus. Le paquet Store passe de quelques Mo à 57 Mo (138 Mo une fois installé, contre 3 Mo).
- Démarrage prioritaire : l'API StartupTask du paquet passe par la projection WinRT du SDK Windows au lieu des métadonnées de Windows.
- La lecture des modes d'alimentation par `powercfg` déclare le jeu de caractères OEM de la console (850 en français), que .NET ne connaît pas sans le fournisseur de pages de code.
- Les bancs de tests (`scripts/csc.ps1`) compilent sur .NET 10 et le sérialiseur JSON de .NET.
- `scripts/publish_host.ps1` publie l'hôte autonome pour le MSIX, l'installeur et le déploiement local ; la CI installe le SDK .NET 10. CodeQL et Scorecard restent actifs.

## 1.0.51.0 - 2026-11-01

### Démarrage prioritaire : NexusWpp ne démarrait plus

- Lancé avec le bureau, NexusWpp voyait souvent l'Explorateur redémarrer quelques secondes plus tard. Sa fenêtre était alors recréée, mais la nouvelle fenêtre ignorait que WebView2 avait déjà fonctionné : un échec passager de démarrage (l'ancien moteur libérant encore son dossier) était pris pour une absence de WebView2 et NexusWpp se fermait. La fenêtre recréée réessaie maintenant avec la même temporisation que les autres reprises.

## 2026-10-31 — Scorecard et CodeQL : retrait puis rétablissement

- OpenSSF Scorecard et l'analyse CodeQL de GitHub ont été retirés, puis rétablis le soir même : ils restent actifs sur tous les produits Nexus. Seul le badge Scorecard du README n'est pas revenu.

## [1.0.50.0] - 2026-10-28

### Démarrage prioritaire

- Windows lance la tâche de démarrage d'un paquet Store après toutes les entrées Run et son délai de démarrage : NexusWpp apparaissait environ une minute après la connexion, alors qu'il s'affiche en 2 s une fois lancé.
- Nouvelle case « Démarrage prioritaire » dans les réglages (version Store) : elle crée une tâche planifiée à l'ouverture de session de l'utilisateur (sans élévation, priorité normale, sans limite de durée) qui lance NexusWpp avec le bureau, comme la haute priorité de Wallpaper Engine mais sans service ni droits administrateur. Désactivée par défaut.
- Tant que la tâche existe, la tâche de démarrage du paquet est coupée (un seul lancement, pas de réglages ouverts par un second lancement) ; décocher supprime la tâche et la rallume. À chaque lancement, NexusWpp remet les deux en cohérence.
- Le paquet déclare l'alias `nexuswpp.exe` que lance la tâche. Windows ne retire pas les tâches planifiées à la désinstallation : si NexusWpp est désinstallé avec l'option active, la tâche reste et ne lance plus rien.

## 2026-10-28 — Politique de sécurité

- `SECURITY.md` : signalement privé par GitHub, délais de réponse et de correction, publication en avis de sécurité.

## [1.0.49.0] - 2026-10-27

### Médaillon net en grand

- Le médaillon des icônes passe de 240 à 600 px : `scripts/make_medallion.py` le refait à partir de `julienpiron.png` avec le même disque intérieur estompé que le kit d'icônes Nexus. Les grands logos du menu Démarrer et du paquet, l'icône 256 px de l'exe et les logos de la fiche Store ne sont plus flous.
- `splash.jpg`, livré dans chaque installation sans être utilisé nulle part, est retiré.

## [1.0.48.0] - 2026-10-27

### Petites icônes en médaillon rond

- Sous 44 px, l'icône est désormais le médaillon de julienpiron.fr découpé en rond (coins transparents) au lieu du pictogramme seul, selon la nouvelle règle du kit d'icônes Nexus : barre des tâches, zone de notification, barre de titre des réglages, petites tailles du menu Démarrer et de l'exe. À partir de 44 px, rien ne change.
- `branding/nexuswpp-round.svg` remplace `branding/nexuswpp-icon.svg` ; `scripts/export_icons.py` régénère `icon.ico` et les logos MSIX.

## [1.0.47.0] - 2026-10-26

### Nouvelle icône NexusWpp

- NexusWpp a sa propre icône, celle de la famille Nexus : un écran vert avec jauge et barres, posé dans le médaillon de julienpiron.fr. Elle remplace le logo π du site dans l'exécutable, la barre des tâches, la zone de notification, la fenêtre de réglages, le menu Démarrer, les tuiles et le paquet Store.
- Sous 44 px, le pictogramme seul (le médaillon ne se lit plus) ; à partir de 44 px, le médaillon. La barre de titre des réglages et la zone de notification lisent `icon.ico` à leur taille : avant, Windows y réduisait l'image 48 px à 125 %.
- Source unique dans `branding/` (SVG du kit d'icônes Nexus) : `scripts/export_icons.py` en tire `icon.ico` et chaque logo MSIX à sa taille exacte, au lieu de réduire `julienpiron.png` au moment du paquet.
- Le logo par défaut du radar du cockpit (`julienpiron.png`, remplaçable dans les réglages) ne change pas.

## [1.0.46.0] - 2026-10-20

### Modes d'alimentation toujours à jour

- Les boutons de mode suivent les modes de Windows sans redémarrer NexusWpp : un mode ajouté, supprimé ou renommé (powercfg, Paramètres, pilote) apparaît ou disparaît en quelques secondes. La liste n'était lue qu'au démarrage : après la suppression de deux modes, le panneau en montrait encore cinq.
- Un nom long passe à la ligne entre deux mots, plus au milieu d'un mot (« PERFORMANCE / S OPTIMALES ») : l'étiquette réduit juste assez sa police pour que son mot le plus long tienne sur une ligne.
- Tests de disposition : aucun mot coupé dans les boutons de mode ; cinq modes sur des écrans de bureau réels.

## 2026-10-20 — Chaîne d'approvisionnement GitHub

- Actions GitHub épinglées par empreinte (SHA + version en commentaire), checkout sans identifiants persistés ;
  zizmor sans trouvaille moyenne ni haute.
- Dependabot ajouté avec un délai de 7 jours (cooldown) et un regroupement des mises à jour : GitHub Actions et NuGet (WebView2).
- Workflow OpenSSF Scorecard et badge dans le README.

## [1.0.45.0] - 2026-10-15

### Retrait du battement de pause de la 1.0.44.0

- La cause attribuée en 1.0.44.0 était fausse. L'écran noir (AOC 5120x1440 non certifié G-SYNC, VRR forcé par le pilote NVIDIA) venait de G-SYNC : il persistait sans aucune pause de NexusWpp et même avec l'EDID d'usine, et disparaît dès que G-SYNC est désactivé pour cet écran. Les essais A/B précédents étaient trompés par un problème intermittent.
- Le pixel invisible rafraîchi une fois par seconde pendant la pause est retiré : la pause redevient totale, comme en 1.0.43.0.

## 1.0.44.0 - 2026-10-15

### Fin de l'écran noir au retour de pause

- Deux fenêtres côte à côte (ou rangées par Snap) mettent NexusWpp en pause ; en déplacer, fermer ou réduire une faisait passer tout l'écran au noir quelques secondes (AOC 5120x1440 G-SYNC sur la NVIDIA, sans déconnexion vue par Windows). Cause isolée par essais : la surface WebView2 de la taille du bureau ne présentait plus aucune image pendant la pause, et la reprise brutale faisait réorganiser l'affichage au pilote NVIDIA. Sans NexusWpp, sans pause, ou page qui dessine pendant la pause : plus de noir.
- Pendant la pause, la page change un pixel invisible une fois par seconde : la surface reste vivante, la pause reste quasi gratuite (une image par seconde au lieu de 12). Vérifié sur le poste : plus d'écran noir.
- Tests de pause : battement présent pendant la pause, arrêté à la reprise.

## [1.0.43.0] - 2026-10-14

### Processus principal harmonisé

- Les cinq cartes (CPU, iGPU, NPU, GPU, RAM) montrent le processus le plus actif de la même façon : libellé « TOP PROCESSUS » partout (« Utilisé par » disparaît), toujours dans la dernière case (ligne 2, à droite), valeur « nom + mesure » (« MsMpEng 1 % », « java 3,2 Go », « dwm 12 % »). Les cartes graphiques et le NPU affichent désormais la part de charge du processus, déjà mesurée par l'hôte. « Aucun » au repos au lieu de « AUCUN ».
- CPU et RAM : le nom est raccourci juste assez pour tenir dans la case, comme sur les autres cartes (au lieu d'une coupe fixe à 11 ou 13 caractères) ; une lecture manquante garde la dernière valeur, grisée.
- Carte GPU : la case VRAM est traduite et le texte par défaut de « Puissance GPU » ne dit plus « CORE CLOCK ».
- Tests : même libellé, même case et même forme « nom + mesure » sur toutes les cartes ; « Aucun » sans mesure au repos.
- Tests de disposition : le programme de test libère WebView2 et se termine à la fin de sa série, au lieu de rester parfois bloqué en verrouillant ses DLL.

### Tests WebView2 exclusifs par dépôt

- Tests de disposition, de pause et des réglages : un seul lancement à la fois par copie du dépôt (`scripts\test_lock.ps1`, verrou sur fichier dans `work\locks`, libéré par Windows même si le processus est tué). Un second lancement (autre agent, `Test-NexusProjets.ps1`) attend son tour en indiquant qui tient le verrou, au lieu d'écraser les binaires et le profil WebView2 du premier. Cause des arrêts « code -1 sans exception » : un lancement concurrent tuait le programme de test en cours par `Stop-Process -Force`.
- Tests de disposition : le code de sortie du programme est indiqué en cas d'échec, et un arrêt forcé par un autre processus (-1) est signalé comme tel.

## 2026-10-14 — Point d'entrée de contrôle commun

- `test.ps1` à la racine : contrôle complet du projet en une commande, hors ligne et sans rien laisser dans le dépôt (convention commune à tous les dépôts de Julien, lancée pour tous par `NexusInfra\ops\workstation\Test-NexusProjets.ps1`). Mêmes étapes que la CI : compilation puis tests de régression.

## 2026-10-14 — Automatisations GitHub allégées

- Mises à jour Dependabot automatiques retirées (`.github/dependabot.yml`) ; les alertes de faille
  GitHub restent actives. Dépôt public : ses workflows ne consomment pas de minutes et restent inchangés.

## [1.0.42.0] - 2026-10-13

- Carte GPU : la fréquence mémoire passe dans le titre (« … @ 15001 MHz »), comme la vitesse de la RAM ; sa case montre « Utilisé par », le programme qui sollicite le plus la carte graphique (3D, calcul, vidéo). « AUCUN » quand la carte est au repos.
- Carte iGPU : « VRAM 1,2 / 16 Go » en une seule case, comme sur la carte GPU ; « Encodage vidéo » (moteur VideoEncode de Windows) et « Utilisé par » remplacent « VRAM libre » et « VRAM totale », qui répétaient la même mesure.
- Tests : programme utilisé par l'iGPU et le GPU, fréquence mémoire dans le titre, VRAM utilisée / totale et encodage vidéo.

## 1.0.41.0 - 2026-10-13

- Carte NPU : « Utilisé par » montre le programme qui utilise le NPU (lu dans les compteurs GPU de Windows, par processus) ; remplace « Mémoire partagée », qui répétait « Mémoire utilisée ». « AUCUN » quand rien ne l'utilise. Le nom est raccourci juste assez pour tenir dans la carte.
- Batterie (portables) : sur batterie, la ligne du centre ajoute la consommation en watts et le temps restant estimé par Windows ; en charge, la puissance de charge. Lu par l'API d'alimentation de Windows, sans WMI. Rien d'inventé quand Windows ne fournit pas la valeur.
- Tests : 45 cas de disposition « portable sur batterie », tests du programme NPU et de la batterie.

## 1.0.40.0 - 2026-10-13

- Courbes d'historique sur toute la hauteur des cartes, en filigrane derrière les valeurs.
- Fin des coupures noires : un changement d'affichage (bascule de carte graphique, réveil, résolution) redimensionne le fond d'écran sur place au lieu de le détacher puis le rattacher au bureau ; le journal en comptait 534 en pleine session. Le double rattachement au démarrage disparaît aussi.
- WebView2 ne calcule plus lui-même le masquage de la fenêtre (CalculateNativeWinOcclusion) : quand deux fenêtres couvrent tout l'écran, l'image n'est plus jetée ; NexusWpp gère seul sa pause.
- Journal : vraie version de Windows (RtlGetVersion) au lieu de 6.2.9200.

## [1.0.39.0] - 2026-10-13

Audit complet sur 8 axes (86 constats vérifiés) et corrections :

- Valeurs manquantes : la dernière valeur mesurée reste affichée, grisée avec le badge « Capteurs périmés » ou « Données périmées », au lieu d'un « — » qui faisait sauter l'image. « — » ne reste que pour un capteur qui n'a jamais répondu.
- Aucune valeur inventée : plus de « ETHERNET » hors ligne (affiche « HORS LIGNE »), plus de 180 processus / 1200 threads ni de 3,80 GHz par défaut ; une carte Intel Arc dédiée n'est plus prise pour une puce intégrée ; après une pause ou une mise en veille, les débits repartent d'une mesure fraîche.
- Wi-Fi : le signal est lu sans l'API que Windows 11 soumet à la localisation ; NexusWpp ne déclenche plus l'autorisation de localisation.
- Multi-écrans : le fond d'écran ne part plus hors écran avec un moniteur à gauche ou au-dessus du principal ; le cockpit se place sur l'écran principal au lieu d'être coupé à la jointure. Sur un seul écran, rien ne change. Détection de pause cohérente avec des DPI différents.
- Auto-réparation : WebView2 est relancé s'il meurt (un arrêt de 42 h avait été constaté), avec un traitement adapté à chaque type de panne ; NexusWpp se rattache après un redémarrage d'Explorer au lieu de se fermer.
- Clics : la fenêtre de réglages et ses boîtes de dialogue gardent leurs clics ; appui et relâchement sont traités ensemble ; le hook souris est retiré pendant la pause.
- Pause aussi quand l'écran est éteint.
- Consommation : collecte de télémétrie en ~16 ms au lieu de ~63 ms (réseau et disque via les compteurs Windows), nvidia-smi espacé sur batterie et jamais quand la carte dort ; animations calées sur une seule horloge à 12 Hz (page ~70 % moins coûteuse en banc de mesure ; sur le bureau réel 5120x1440, environ 21 à 30 % d'un cœur au total selon les mesures).
- Radar net en haute résolution (125 à 200 %). Réglage Windows « Effets d'animation » respecté.
- Capteurs GPU AMD et Intel dédiés (température, fréquence mémoire, ventilateur) via WDDM, sans pilote supplémentaire.
- Panneau d'alimentation : plans lus par l'API Windows et triés Économie → Normal → Performances ; sur les portables qui n'ont qu'un plan, les trois modes d'alimentation de Windows sont proposés.
- Nombres : virgule décimale en français ; plus de « Mo »/« Go » dans l'interface anglaise.
- Réglages : accueil au premier lancement, version, bouton « Noter NexusWpp », accès au démarrage avec Windows et au dossier des journaux ; import de logo plus sûr (orientation des photos, taille limitée, PNG/JPEG/BMP) ; la fenêtre passe au premier plan quand on relance NexusWpp.
- Installeur EXE : dossier sécurisé, fond d'écran lancé sans droits administrateur, runtime WebView2 vérifié par signature Microsoft ; la désinstallation redessine le fond Windows et supprime les données de l'utilisateur.
- Sécurité : WebView2 verrouillé (menus, outils de développement, zoom, téléchargements, permissions) et politique de sécurité du contenu stricte ; adresses IP retirées des données envoyées à la page.
- Diagnostics : version et vraie version de Windows dans le journal, journal limité à 1 Mo, vrais plantages remontés à Windows.
- CI : nouvelles suites d'interface lancées sur GitHub ; script `scripts	ag_release.ps1` pour étiqueter chaque version.
- Store : nom de fiche avec mots-clés, « NexusWpp – Fond d'écran moniteur système » et « NexusWpp – Live System Monitor Wallpaper » (noms réservés, déclarés par langue dans le paquet) ; le menu Démarrer garde « NexusWpp ».

- Fenêtre de réglages : le texte d'aide n'est plus coupé avec une mise à l'échelle Windows de 125 % ou plus. La mise à l'échelle automatique n'était pas appliquée (construction sans `SuspendLayout`/`ResumeLayout`) et les textes avaient des tailles fixes ; la fenêtre utilise maintenant une mise en page automatique qui s'adapte au texte, à la langue et au DPI.
- Test : la fenêtre de réglages est vérifiée de 100 % à 200 %, avec et sans mise à l'échelle de la mise en page (aucun texte coupé, hors de la fenêtre ou superposé). Ce test échoue sur la version 1.0.37.

## 1.0.38.0 - 2026-10-13

- Historique des 60 dernières secondes dans chaque carte (CPU, iGPU, NPU, GPU, RAM, activité disque, réseau) : une courbe discrète dans la couleur de la carte, en bas et derrière le contenu, sans changer la disposition. Une mesure manquante coupe la courbe au lieu d'afficher un faux zéro.
- Fenêtre de réglages plus aérée.
- Code réorganisé sans changement de comportement : l'hôte est découpé en classes partielles par responsabilité (`Program.cs`, `DesktopForm*.cs`, `NativeMethods.cs`) et l'interface en scripts chargés dans l'ordre (`cockpit-state.js`, `radar.js`, `dashboard.js`, `app.js`). Les scripts de test lisent la liste des sources dans `scripts\host_sources.ps1`.
- Captures Store : cockpit, écran ultra-large, portrait, logo personnalisé et fenêtre de réglages, en français et en anglais, générées par `scripts\store_screenshots.ps1` avec les vraies mesures du PC.

## 1.0.37.0 - 2026-10-13

- Réglages : icône NexusWpp dans la zone de notification (clic : réglages ; menu : réglages, quitter). Relancer NexusWpp depuis le menu Démarrer ouvre aussi les réglages. Il est enfin possible de quitter l'application sans le Gestionnaire des tâches ; le fond d'écran Windows est alors redessiné.
- Logo central personnalisable : n'importe quelle image (PNG, JPEG, BMP, GIF, TIFF) est recadrée en carré au centre, normalisée en 512 px et appliquée en direct ; retour au logo d'origine en un clic. Une image illisible revient au logo d'origine.
- Télémétrie beaucoup plus légère : mémoire, système, fréquence CPU, GPU/NPU et classement des processus passent des requêtes WMI aux compteurs natifs Windows (PDH). Une collecte prend environ 50 ms au lieu d'environ 1,4 s ; l'hôte passe d'environ 15,6 % à 2,4 % d'un cœur (bureau visible, mesure A/B sur 20 s), et le service WMI n'apparaît plus comme processus le plus actif.
- Premier affichage plus rapide : une collecte d'échauffement au démarrage donne des valeurs dès la première image, même quand l'application démarre derrière des fenêtres ; le classement des processus est disponible dès la deuxième seconde.
- Package Store : l'anglais est déclaré en plus du français (langues prises en charge affichées par le Store).
- Tests : import du logo (recadrage, formats, rejets), fenêtre de réglages, logo côté page et compteurs PDH.

## 1.0.35.0 - 2026-10-13

- Interface en anglais : la langue suit celle de Windows (français sur un Windows en français, anglais partout ailleurs), y compris la date, les unités (Go/GB, Mo/s/MB/s) et les messages d'accessibilité.
- Icône « économie » reconnue aussi pour les modes d'alimentation Windows en anglais (« Power saver »).
- Test de disposition exécuté dans les deux langues (1230 cas chacune) ; captures Store générées en français et en anglais.

## 1.0.34.0 - 2026-10-13

- Économiseur d'énergie Windows : quand il est activé, les deux anneaux du logo s'immobilisent (c'est l'animation qui coûte le plus) ; valeurs, horloge et paquets de données continuent de se mettre à jour. Aucun changement visuel le reste du temps.
- Compilation modernisée : projet `NexusWpp.csproj` compilé par le SDK .NET (C# récent) au lieu du `csc.exe` C# 5 de Windows. L'application cible toujours .NET Framework 4.8, intégré à Windows : même taille, aucun runtime à installer.
- WebView2 SDK mis à jour de 1.0.2592.51 à 1.0.4258.31, récupéré par NuGet.
- Tests et installeur compilés avec le même compilateur moderne (`scripts\csc.ps1`).

## 1.0.33.0 - 2026-10-12

Revue complète du code, corrections vérifiées :

- Disque : l'activité réelle et le temps de réponse étaient toujours à 0 (compteur WMI lu avec le mauvais type, erreur masquée). Ils sont désormais calculés à partir des compteurs bruts du disque système.
- Ping : les cibles internet (1.1.1.1 puis 8.8.8.8) sont toujours essayées avant la passerelle ; une latence mesurée jusqu'au routeur est affichée « (routeur) » et n'est plus présentée comme une latence internet. 0 ms est une mesure valide. Un ping sans réponse ne peut plus bloquer la mesure.
- Pause : les hooks d'événements Windows n'existent plus que pendant la pause (ils réveillaient l'hôte à chaque événement système même fond d'écran visible), filtrés aux fenêtres de premier niveau ; la confirmation de 1,5 s est mesurée en temps réel ; cache des noms de processus limité à 10 s.
- Démarrage : si WebView2 ne peut pas démarrer, l'application se ferme au lieu de laisser un bureau gris et de bloquer toute relance.
- Robustesse matérielle : lectures WMI tolérantes aux valeurs absentes (machines virtuelles, ARM), VRAM bornée à 100 %, volume de taille nulle, erreurs WMI GPU contenues, `powercfg` bloqué interrompu après 3 s.
- Interface : les jauges ne rejouent plus d'animation depuis d'anciennes valeurs même si la première mesure tarde ; particules sans flash opaque ; barres remises à zéro quand les données expirent ; alertes accessibles réécrites seulement quand elles changent ; un ancien résultat de changement de mode d'alimentation n'annule plus un clic plus récent.
- Installation EXE : le dossier `C:\nexuswpp` n'est plus modifiable par les comptes standard ; l'installation n'arrête plus les processus WebView2 d'autres applications ; exécutable compilé en x64 explicite.
- Test de reprise visuelle : option `-DevBuild` pour mesurer la version de développement.

## 1.0.32.0 - 2026-10-12

- Consommation du fond d'écran visible presque divisée par deux : les deux anneaux rotatifs du logo ne forcent plus 60 compositions par seconde ; ils tournent à 12 images/s, comme le reste du rendu, avec le même mouvement. Mesure A/B sur 20 s (processus hôte + WebView2) : environ 71 % d'un cœur avant, environ 39 % après (GPU WebView2 ≈ 45 % → ≈ 19 %, rendu ≈ 17 % → ≈ 9 %).

## 1.0.31.0 - 2026-10-12

- Ping réseau plus universel : si 1.1.1.1 ne répond pas (réseau d'entreprise, ICMP public filtré), la mesure bascule sur 8.8.8.8 puis sur la passerelle locale, et mémorise la cible qui répond. L'indicateur n'est indisponible que si les trois échouent.

## 1.0.30.0 - 2026-10-12

- Disque système détecté dynamiquement (variable `SystemDrive`) au lieu de `C:` figé : charge, espace libre, nom du disque et libellé du radar suivent le vrai lecteur Windows, y compris sur les PC installés sur une autre lettre.

## 1.0.29.0 - 2026-10-12

- Reprise déclenchée par les événements Windows (premier plan, déplacement, minimisation, fermeture de fenêtre) : tant que le bureau est couvert, un changement de fenêtre relance la vérification en 40 ms au lieu d'attendre le prochain sondage. Aucun coût lorsque le fond d'écran est visible.

## 1.0.28.0 - 2026-10-12

- Correction de l'affichage « Données périmées » et des tirets qui apparaissaient à la reprise après une pause : la durée de la pause n'est plus comptée comme une panne de télémétrie, les dernières valeurs restent affichées jusqu'à la première mesure fraîche.
- Test de régression ajouté (reprise après une longue pause).

## 1.0.27.0 - 2026-10-12

- Reprise plus rapide du fond d'écran : détection du bureau visible toutes les 250 ms (au lieu de 500 ms) et première image dessinée immédiatement à la reprise.
- Fin des saccades : la pause n'est confirmée qu'après 1,5 s de bureau réellement couvert, ce qui évite les cycles pause/reprise lors des changements de fenêtre.
- Les jauges affichent directement les valeurs fraîches à la reprise, sans animation de rattrapage depuis d'anciennes valeurs.
- Le journal indique désormais les fenêtres qui couvrent le bureau (processus, classe, taille, position) pour diagnostiquer les écrans larges ; noms de processus mis en cache pour réduire le coût de la détection.

## 1.0.26.0 - 2026-09-28

- Réseau reste exactement au-dessus du logo central, quel que soit le nombre de composants affichés ; les autres ronds du radar se répartissent symétriquement à rayon et espacement angulaire constants.
- Vérification de l'axe, de la symétrie et de l'espacement dans la matrice WebView2, avec ajout de la configuration à six ronds.

## 1.0.25.0 - 2026-09-28

- Détection des moteurs NPU « Neural », notamment Intel AI Boost, en complément de « Compute » : la charge et la mémoire partagée sont désormais lues sur le bon adaptateur.
- Affichage d'un vrai 0 % au repos lorsque les compteurs répondent ; conservation de l'état indisponible en l'absence de mesure. Les moteurs distincts ne sont pas additionnés.

## 1.0.24.0 - 2026-09-25

- Alertes « Charge élevée » et « Mémoire très utilisée » intégrées au titre sans chevauchement ; confirmation à 90 % pendant 5 secondes et retour à 80 % pendant 5 secondes, sans clignotement ni tremblement.
- Capteurs NVIDIA traités individuellement, anciennes valeurs invalidées après échec, indication des données périmées et conservation de la précision des watts. Les puissances affichées concernent la carte entière.
- Collecte des moteurs et de la mémoire GPU Windows regroupée en deux requêtes ; pourcentages calculés par moteur, sans additionner des moteurs distincts.
- Transition des jauges raccourcie après profilage A/B ; halos et radar à 12 images/s conservés.
- Séparation de la collecte et des capteurs GPU en modules testables ; manifeste de fichiers livré partagé entre les modes d’installation.
- Matrice de disposition étendue aux charges élevées et aux capteurs périmés ; vérification de la récupération après une interruption des mesures.
- Protection de l’initialisation WebView2 contre les récupérations concurrentes ; notifications d’écran traitées sur le thread de l’interface.

## 1.0.20.0 - 2026-09-25

- Ajustement fin du placement : cockpit remonté de 10 pixels sur un écran à 125 %, avec une rangée d'icônes préservée sur les petits formats et des cartes de taille identique.

## 1.0.19.0 - 2026-09-25

- Léger décalage du cockpit vers le bas en rééquilibrant les marges existantes : davantage d'espace pour les libellés des icônes en haut, moins de vide au-dessus de la barre des tâches, sans changer la taille des cartes.

## 1.0.18.0 - 2026-09-25

- Correction du bas du cockpit coupé sur les écrans fortement mis à l'échelle, notamment en 4K à 225 % : pistes de grille bornées et cartes adaptées à la place réellement disponible.
- Jauges proportionnelles, disposition compacte préservant toutes les mesures et grille spécifique aux écrans portrait, sans défilement des panneaux de télémétrie.
- Réservation d'une rangée d'icônes au-dessus du cockpit et d'un espace au-dessus de la barre des tâches, également vérifiée dans la matrice de tailles.
- Radar entièrement contenu dans son panneau, avec mise à l'échelle uniforme et coordonnées de souris correspondantes.
- Suppression des anciennes règles responsive contradictoires et du tronquage des noms des modes d'alimentation.
- Vérification automatique dans WebView2 des résolutions 720p à 8K, des échelles 100 à 400 %, des formats ultralarges/portrait et des variantes de matériel et de profils d'alimentation. Captures et mesures conservées hors Git.

## 1.0.16.0 - 2026-09-25

- Conservation de la scène réelle du bureau pendant la pause : WebView2 reste visible, sans suspension Chromium ni reconstruction à la reprise.
- Arrêt des animations Canvas/CSS, des transitions, de l'horloge et des nouvelles collectes sous couverture ; conservation des particules et des valeurs déjà affichées.
- Synchronisation de l'état de pause au chargement et après récupération, premier affichage directement lisible, protection contre les collectes et callbacks devenus périmés.
- Couverture opaque calculée sur tous les écrans, avec exclusion des fenêtres transparentes et des surfaces système ; un écran encore visible reste animé.
- Réintégration des corrections distantes de septembre (hook souris dédié, collecte NVIDIA isolée, récupération WebView2 et affichage TV), absentes de l'essai local 1.0.15.0.
- Source de version unique `VERSION` pour l'EXE, l'installeur et le MSIX. Le build de l'installeur conserve les packages MSIX existants.
- Tests réels WebView2 de conservation de scène et harnais de captures du bureau avec chronologie, fenêtres maximisées/juxtaposées/plein écran, couverture partielle/transparente et transitions répétées.
- La 1.0.15.0 locale, non publiée au Store, masquait WebView2 et provoquait une réapparition tardive : ses mesures CPU/GPU ne constituaient pas une validation visuelle.
## 2026-09-10

- Isolation du hook souris dans un thread dedie : les attentes de l'affichage WebView2 et de la detection plein ecran ne bloquent plus les mouvements de souris du bureau.
- Publication atomique des coordonnees du panneau interactif depuis le thread d'affichage et retrait des acces WinForms, recherches de fenetres et ecritures de journal du callback souris.
- Conservation des clics du selecteur d'alimentation, avec verification de leur transfert avant de les intercepter.
- Passage du package MSIX en version `1.0.14.0` et de l'installateur autonome en version `1.0.12`.

## 2026-09-04

- Suppression des appels NVML dans le processus principal et collecte NVIDIA isolee via `nvidia-smi`, afin qu'un plantage du pilote ne puisse plus arreter NexusWpp.
- Recuperation automatique de WebView2 et protection des acces asynchrones pendant sa fermeture.
- Adaptation verticale du cockpit aux affichages 4K fortement mis a l'echelle, notamment les televiseurs 16:9, sans couper les cartes du bas.
- Exclusion du panneau de saisie tactile Windows de la detection plein ecran pour eviter une suspension permanente de la telemetrie.
- Passage du package Microsoft Store en version `1.0.13.0` et de l'installateur autonome en version `1.0.11`.

## 2026-07-23

- Passage des mises à jour GitHub Actions de Dependabot à un rythme mensuel,
  regroupées dans une seule PR au maximum.

## 2026-06-20

- Correction du crash WebView2 a la fermeture quand le controle recree son handle Windows apres avoir ete detruit.
- Ajout d'une recuperation automatique quand WebView2 est detruit sans fermeture complete de NexusWpp.

## 2026-06-19

- Ajout d'une CI GitHub Actions Windows pour compiler NexusWpp a chaque push.
- Ajout d'une politique de securite, de Dependabot et d'un scan GitHub Actions Gitleaks/TruffleHog hebdomadaire.
- Audit de proprete du depot et documentation de release actualisee apres verification de la compilation, de l'installeur EXE et du package MSIX.

## 2026-06-15

- Version MSIX montee a 1.0.12.0 pour publier le redemarrage automatique apres mise a jour Store.
- Enregistrement de l'hote natif aupres du Restart Manager Windows afin que le fond d'ecran soit relance quand une mise a jour MSIX ferme l'application.
- Version MSIX montee a 1.0.11.0 pour publier le correctif de plaque noire derriere l'icone Windows.
- Generation des assets d'icone MSIX `targetsize` et `altform-unplated`, avec index `resources.pri`, pour conserver la transparence dans le shell Windows.
- Audit du projet, nettoyage des liaisons JS/CSS mortes, alignement de la version de l'installeur EXE sur 1.0.10 et detection robuste des outils Windows SDK pour le build MSIX.
- Version MSIX montee a 1.0.10.0 pour publier le correctif des clics d'alimentation.
- Correction du transfert des clics du selecteur de modes d'alimentation depuis le fond d'ecran Windows vers WebView2, avec prise en compte du DPI reel du WebView.

## 2026-06-12

- Version MSIX montee a 1.0.9.0 pour publier le correctif d'icone Store.
- Regeneration des icones NexusWpp en haute definition avec transparence native, sans fond noir dans le MSIX.
- Version MSIX montee a 1.0.8.0 pour publier le correctif de demarrage Windows.
- Ajout d'une tache de demarrage MSIX `windows.startupTask` activee pour relancer NexusWpp a l'ouverture de session.

## 2026-06-11

- Version MSIX montee a 1.0.7.0 pour publier le correctif de reprise apres veille.

- Reconnexion automatique du fond d'ecran au retour de veille, de deverrouillage de session ou de changement d'ecran.

- Version MSIX montee a 1.0.6.0 pour la soumission Store.

- Masquage automatique des cartes iGPU et GPU sur les machines qui n'ont pas le materiel, avec redistribution des noeuds de la carte radar.
- Prise en charge des GPU Qualcomm/Adreno (PC ARM Copilot+).
- Filtrage des adaptateurs reseau virtuels (VMware, Hyper-V, VPN) et identite reseau basee sur l'interface portant la passerelle par defaut.
- Affichage de la batterie (pourcentage et secteur) sur les portables, masque sur les tours.
- Consommation GPU en watts via NVML a la place du core clock.
- Top processus RAM sur la carte memoire a la place du pool non pagine.
- Force du signal Wi-Fi via l'API WLAN native quand la connexion est sans fil.

- Remplacement des infos pilote et de l'uptime par des mesures plus utiles : top processus CPU, decodage video iGPU, VRAM utilisee/totale et frequence memoire GPU.
- Correction de la cadence CPU sur les processeurs hybrides (reference `ProcessorFrequency` du compteur au lieu de `MaxClockSpeed` WMI).
- Retrait de la lecture du ventilateur GPU desormais non affichee.

- Suppression de toutes les donnees simulees au profit de mesures reelles.
- Temperature CPU lue depuis le capteur ACPI (`MSAcpi_ThermalZoneTemperature`), cadence CPU reelle via le compteur `PercentProcessorPerformance`.
- Ventilateur GPU reel via NVML (`nvmlDeviceGetFanSpeed`), VRAM totale lue depuis le pilote (registre) et VRAM utilisee via le compteur Windows `DedicatedUsage` quand NVML est absent.
- Remplacement des TOPS/TFLOPS codes en dur par la version reelle du pilote GPU, et de la fausse temperature iGPU par la version du pilote iGPU.
- Type de RAM (DDR4/DDR5...) et nombre de barrettes lus depuis le SMBIOS au lieu du libelle fixe "DDR5 Dual-Channel".
- Uptime systeme reel (`GetTickCount64`) au lieu du temps de vie du processus; le slot ventilateur CPU (non mesurable) affiche desormais l'uptime.
- Quand un capteur est absent, le slot affiche une autre mesure reelle (cache CPU, VRAM, date du pilote) sans casser la grille.
- Activation du nettoyage des processus WebView2 orphelins au demarrage.
- Temperature CPU lue en priorite via le compteur `ThermalZoneInformation` (accessible sans droits administrateur), avec repli ACPI.
- Prise en charge des GPU AMD/Radeon : classification APU integre / carte dediee pour la telemetrie, les pilotes et la VRAM.

## 2026-06-10

- Bascule automatique du build MSIX signe vers Windows PowerShell quand PowerShell 7 ne peut pas charger le module PKI.
- Correction de l'encodage des noms de modes d'alimentation Windows avec accents.
- Passage du package Microsoft Store en version `1.0.5.0` pour publier ce correctif.
- Correction de l'affichage responsive des modes d'alimentation Windows avec noms longs ou nombreux.
- Passage du package Microsoft Store en version `1.0.4.0` pour publier ce correctif.
- Ajout d'une option de build MSIX sans signature locale pour les postes sans module PKI fonctionnel.

## 2026-06-09

- Passage du package Microsoft Store en version `1.0.3.0` apres rejet du remplacement `1.0.2.0` a contenu different.
- Durcissement du lancement MSIX avec un manifeste Desktop Bridge explicite.
- Deplacement des logs et du profil WebView2 vers le dossier utilisateur local pour eviter les chemins systeme en contexte Store.
- Retrait des arguments GPU WebView2 agressifs afin de stabiliser le lancement sur les pilotes de certification Microsoft.

## 2026-06-08

- Passage de l'installateur Windows en version `1.0.2`.
- Preparation des builds de publication Microsoft Store en version `1.0.2.0`.
- Alignement du Publisher MSIX sur l'identite reservee dans Partner Center.
- Signature locale automatique de l'installeur quand le Windows SDK est installe.
- Suppression du systeme d'image zero au demarrage et pendant l'installation.
- Affichage immediat de l'interface reelle avec des valeurs neutres avant l'arrivee de la telemetrie.
- Retrait de l'image de chargement generee et du script de generation associe.
- Ajout des consignes projet dans `AGENTS.md`.

[Unreleased]: https://github.com/pironjulien/NexusWpp/compare/v1.1.16.0...HEAD
[1.1.16.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.15.0...v1.1.16.0
[1.1.15.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.14.0...v1.1.15.0
[1.1.14.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.13.0...v1.1.14.0
[1.1.13.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.12.0...v1.1.13.0
[1.1.12.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.11.0...v1.1.12.0
[1.1.11.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.10.0...v1.1.11.0
[1.1.10.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.9.0...v1.1.10.0
[1.1.9.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.8.0...v1.1.9.0
[1.1.8.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.7.0...v1.1.8.0
[1.1.7.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.6.0...v1.1.7.0
[1.1.6.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.5.0...v1.1.6.0
[1.1.5.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.4.0...v1.1.5.0
[1.1.4.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.3.0...v1.1.4.0
[1.1.3.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.2.0...v1.1.3.0
[1.1.2.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.1.0...v1.1.2.0
[1.1.1.0]: https://github.com/pironjulien/NexusWpp/compare/v1.1.0.0...v1.1.1.0
[1.1.0.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.72.0...v1.1.0.0
[1.0.72.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.71.0...v1.0.72.0
[1.0.71.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.70.0...v1.0.71.0
[1.0.70.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.69.0...v1.0.70.0
[1.0.69.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.68.0...v1.0.69.0
[1.0.68.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.67.0...v1.0.68.0
[1.0.67.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.66.0...v1.0.67.0
[1.0.66.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.65.0...v1.0.66.0
[1.0.65.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.64.0...v1.0.65.0
[1.0.64.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.63.0...v1.0.64.0
[1.0.63.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.62.0...v1.0.63.0
[1.0.62.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.61.0...v1.0.62.0
[1.0.61.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.60.0...v1.0.61.0
[1.0.60.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.59.0...v1.0.60.0
[1.0.59.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.58.0...v1.0.59.0
[1.0.58.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.57.0...v1.0.58.0
[1.0.57.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.56.0...v1.0.57.0
[1.0.56.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.55.0...v1.0.56.0
[1.0.55.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.54.0...v1.0.55.0
[1.0.54.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.53.0...v1.0.54.0
[1.0.53.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.52.0...v1.0.53.0
[1.0.52.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.50.0...v1.0.52.0
[1.0.50.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.49.0...v1.0.50.0
[1.0.49.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.48.0...v1.0.49.0
[1.0.48.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.47.0...v1.0.48.0
[1.0.47.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.46.0...v1.0.47.0
[1.0.46.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.45.0...v1.0.46.0
[1.0.45.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.43.0...v1.0.45.0
[1.0.43.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.42.0...v1.0.43.0
[1.0.42.0]: https://github.com/pironjulien/NexusWpp/compare/v1.0.39.0...v1.0.42.0
[1.0.39.0]: https://github.com/pironjulien/NexusWpp/releases/tag/v1.0.39.0
