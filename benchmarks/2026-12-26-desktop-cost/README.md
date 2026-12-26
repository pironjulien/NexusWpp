# What a live desktop costs: NexusWpp, Lively, Rainmeter

Measured by the author of NexusWpp on December 26, 2026, on one PC: Core i7-14700K, GeForce RTX 4080 SUPER, one 2560 x 1440
screen at 120 Hz, Windows 11 build 26300.10253. Another PC will give other figures.

| Median of the valid runs | NexusWpp 1.1.12 | Lively 20262.8.1.0, its "Simple System" example | Rainmeter 5.0.2, illustro System and Network |
| --- | --- | --- | --- |
| CPU, desktop visible | **7.0 %** of one core | 49.6 % | 0.6 % |
| CPU, desktop covered | **0.3 %** of one core | 48.1 % | 0.1 % |
| Busiest engine of the graphics card, visible | 5.5 % | 2.0 % | 0 % |
| Busiest engine of the graphics card, covered | 0 % | 1.8 % | 0 % |
| Active private memory, covered | 70 MB | 216 MB | 8 MB |
| Total private memory, covered | 492 MB | 431 MB | 12 MB |
| Graphics memory, covered | 246 MB | 100 MB | 0 MB |

NexusWpp asks less of the CPU than this Lively example and stops working once covered. It keeps more reserved memory and more
graphics memory, and uses more of the graphics card while visible. Rainmeter is far lighter and shows two small widgets.

## Method

- `scripts/compare_wallpapers.ps1`: fresh start of each application, order changed at each round, 45 s to settle, 60 s with the
  desktop visible, 30 s then 60 s covered. The whole process family is counted, WebView2 included. A run is rejected when the rest
  of the PC is busy, a notification shows, or the application does not draw. `runs.csv` holds the 24 runs, 2 of them rejected.
- **CPU**: processor cycles, turned into a share of one core (3,408 million cycles per second for one busy core of this PC, measured
  the same day). The percentage Windows reports counts clock ticks and misses short wake-ups: for NexusWpp it moved from 4.5 to 9.7 %
  between rounds while the cycles stayed between 237 and 239 million.
- **Three rounds, not five**: the plan was five. It was cut to three during the measurement, after the first round was seen, and the
  rounds come from two sittings (round 0, then rounds 1 and 2).
- **Lively, covered**: measured again with a full-screen window brought to the foreground by a click, as a game would be
  (`runs-front-window.csv`, `-FrontCover`). It kept drawing in the three runs, 48.0 to 49.1 %; that is the figure in the table. The
  first measurement, with a window that did not take the foreground, gave 49.1 to 50.0 %. In this second session each application had
  20 s to settle and 40 s of measurement when covered.

## Limits

- The three applications do not show the same thing, and Lively runs one example with its default settings: these figures say nothing
  about other Lively wallpapers.
- One screen. NexusWpp pauses only when every screen is covered.
