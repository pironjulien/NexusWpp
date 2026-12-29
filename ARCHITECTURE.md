# NexusWpp Architecture

## Runtime

```mermaid
graph TD
    EXE[nexuswpp.exe] --> WV[WebView2]
    EXE --> DESK[WorkerW / Progman desktop parent]
    EXE --> HOOK[WH_MOUSE_LL selective click hook]
    EXE --> TEL[Native telemetry collector]
    TEL --> WMI[WMI / Win32 APIs]
    TEL --> NVIDIA[NVML from the NVIDIA driver when available]
    TEL --> POWER[powrprof plans and power mode overlays]
    WV --> UI[index.html + style.css + cockpit-state.js / radar.js / dashboard.js / app.js]
    TEL --> MSG[PostWebMessageAsJson]
    MSG --> UI
    UI --> CMD[SET_POWER / REQUEST_RUNTIME_STATE / REQUEST_TELEMETRY messages]
    CMD --> EXE
```

## Startup Path

1. Windows starts `nexuswpp.exe` through `HKLM\...\Run` for the EXE installer, or through the packaged `windows.startupTask` for MSIX. With "Priority startup" on (MSIX only, off by default), a per-user, non-elevated logon task named `NexusWpp Priority Startup` starts it instead, earlier, and the packaged task is turned off (`PriorityStartup.cs`).
2. A named mutex keeps only one instance alive.
3. WebView2 starts immediately off screen and loads `http://nexuswpp.local/index.html` through a virtual host folder mapping.
4. A 100 ms timer asks Explorer to create the wallpaper layer and searches for `WorkerW`.
5. If `WorkerW` is not ready after 800 ms, the host temporarily attaches to `Progman` so the wallpaper appears sooner.
6. Once attached, the host covers the virtual screen (mapped into the parent's client coordinates, so monitors left of or above the primary work) and keeps listening for display changes. It sends `{"control":"LAYOUT","window":{w,h},"primary":{x,y,w,h}}` (window pixels); the page lays the cockpit out in the primary monitor (.layout-frame, a size container whose --lvw/--lvh units replace w/h) while the background spans every monitor. With one monitor the frame is the whole window. `DesktopHostContext` owns the message loop: if Explorer exits and destroys WorkerW with our window, a new wallpaper form is created. `TaskbarCreated` and a periodic parent check re-attach after an Explorer restart. WebView2 self-heals: a suppressed lifecycle exception, a disposed core or 5 failed posts in a row recreate the control (back-off 1 s to 60 s); a renderer exit or hang reloads the page; a GPU/utility process exit is only logged; a browser process exit recreates the environment.

## Telemetry

Telemetry is collected in `TelemetryCollector.cs`. `NvidiaTelemetry.cs` reads the NVIDIA driver library (NVML) in process and invalidates failed readings. `WindowsGpuTelemetry.cs` reads engine and memory counters for all adapters. Live counters (memory, system, CPU clock, GPU/NPU engines and memory, per-process CPU and private memory) come from persistent native PDH queries in `PdhCounters.cs` with English counter paths, sampled once per collection (about 50 ms instead of about 1.4 s through WMI). WMI is kept for the one-time hardware inventory (one query at a time; a failed one is asked again every minute) and a few light reads. DOM-independent freshness and alert rules live in `telemetry-state.js`.

- CPU load: PDH `% Processor Utility` (the Task Manager value: work relative to the base clock, capped at 100 %), `GetSystemTimes` when the counter is missing
- Thermal reading: Windows thermal zone counters or ACPI `MSAcpi_ThermalZoneTemperature`, the warmest zone, labelled "THERMAL ZONE (ACPI)": Windows does not say which component a zone measures, so it is never presented as the CPU or motherboard temperature
- CPU frequency: `% Processor Performance` PDH counter scaled by its `Processor Frequency` base
- RAM: `GlobalMemoryStatusEx` (load, in use, available); type and module count from SMBIOS
- Disks: one card per fixed disk with a drive letter, the system disk first (USB, SD and virtual disks left out), looked up again every minute; their space is unknown while one of their volumes cannot be read. PDH `PhysicalDisk(*)` read/write bytes, active time `100 - % Idle Time` (Task Manager) and `Avg. Disk sec/Transfer`; the temperature the drive reports, every 10 s, 60 s on battery or energy saver
- Network: PDH `Network Interface(*)` byte rates of the physical adapters; identity (name, type, address, link speed, gateway) enumerated only on Windows network change notifications or every 30 s; offline sends type `none` with empty fields. When only a virtual adapter holds the address (Hyper-V external switch, virtual machine), the physical card is still the one named: it is found, with its state and traffic, in the interface table of Windows (`GetIfTable2`), because .NET only reports interfaces bound to IP. Wi-Fi signal from `wlan_intf_opcode_rssi` (dBm, not gated by location consent). Async ping to `1.1.1.1`, then `8.8.8.8`; the local gateway is a last resort reported as `pingVia: "gateway"` so LAN latency is never shown as internet latency
- GPU/iGPU: DirectX adapter registry (name, LUID, `DedicatedVideoMemory`: 1 GiB or more is discrete, AMD APU names stay integrated), read again every minute (about 0.1 ms) so a late, restarted, updated or newly enabled adapter is picked up, plus GPU performance counters: the load is the busiest of the 3D, Compute and Video engines
- NPU: found by its device class; its adapter is the compute-only one (`D3DKMT_ADAPTERTYPE`) among the GPU engine counters
- NVIDIA details: NVML (`nvml.dll` from System32, loaded in process through `LibraryImport`, no helper process) for utilisation, temperature, clocks, power and VRAM, every 5 s on mains, 15 s on battery or energy saver, backing off up to 60 s after failures, and never while the GPU is runtime-suspended (PnP power state D1-D3), which the page shows as asleep. The load is the busy time scaled by the graphics clock over 80 % of the card's maximum (about its rated boost clock), unscaled when the driver reports a power or thermal limit
- Other discrete GPUs (AMD, Intel Arc, NVIDIA without NVML): driver-reported WDDM sensors through `D3DKMTQueryAdapterInfo(ADAPTERPERFDATA)` (temperature, memory clock, fan), the Task Manager source; values only when the driver reports them
- System uptime: `GetTickCount64`
- Power plans: `PowerEnumerate`/`PowerReadFriendlyName` (fallback `powercfg /list` from System32), `PowerGetActiveScheme`, `PowerSetActiveScheme`; buttons ordered by kind (plan GUID, name words, then personality). With a single plan (Modern Standby laptops), the three Windows power modes through `PowerGetEffectiveOverlayScheme`/`PowerSetActiveOverlayScheme`
- Rate readings are rebased after a gap of more than 2.5 s between samples (pause, sleep) instead of averaging the gap

Visible text lives in `i18n.js` (French and English, chosen from the Windows display language through `navigator.language`; `?lang=` overrides it in tests).

The frontend receives telemetry only through WebView2 messages. There is no HTTP server in the current native architecture.

## Settings

A tray icon (`NotifyIcon`) opens the settings window (`SettingsForm.cs`) and quits the app; launching NexusWpp again signals the running instance (named event) to show the same window. The custom center logo is imported by `UserSettings.cs` (center-cropped, 512 px PNG in the user data folder) and sent to the page as `{"control":"SETTINGS","logo":"data:image/png;base64,..."}`; `null` restores the brand logo. Quitting repaints the user's own Windows wallpaper.

## Interaction

The injected WebView2 window lives below desktop icons, so normal mouse delivery is unreliable. The frontend reports the bounds of the power-plan panel with `BOUNDS:left,top,right,bottom`. The host installs a low-level mouse hook and forwards clicks inside that rectangle to Chromium, then swallows those clicks so Windows does not select desktop icons behind the UI. Only clicks landing on the wallpaper or the desktop layers (Progman, WorkerW, SHELLDLL_DefView, SysListView32, below a Progman or WorkerW root of the shell process) are forwarded; other windows, including the settings window, keep theirs. A button-up follows its button-down.

The host and the installer are per-monitor v2 DPI aware (`<ApplicationHighDpiMode>PerMonitorV2</ApplicationHighDpiMode>`, applied by `ApplicationConfiguration.Initialize()`): Windows never stretches their bitmaps, and the hook points, window rectangles, monitor work areas and Chromium client coordinates are all physical pixels on every monitor, whatever its scaling. The panel bounds are converted from CSS pixels with the page's `devicePixelRatio`, or the window's own DPI (`GetDpiForWindow`) when the page sends none.

## Performance Choices

- WebView2 is warmed before `WorkerW` is found.
- One clock drives all continuous motion, at 12 Hz on mains, on battery and under Windows energy saver alike: the canvas loop, the two logo spin rings (one turn per 15 s / 12 s, one step per tick) and the 0.5 s ease of the gauge rings and memory bars share the canvas tick, and particle and orbit motion is scaled by the real frame time, so speeds do not depend on the cadence. No CSS animation runs at the display refresh rate; the memory bars scale through `transform` on the compositor (no layout or repaint per frame). The canvas skips drawing when particles/interactions stop and the clock sleeps when nothing moves. When Windows energy saver is on (`SystemStatusFlag`) or Windows "Animation effects" is off (`prefers-reduced-motion`), the logo rings hold still; values, clock and data packets keep updating, and with reduced motion gauges and bars take new values at once.
- The radar canvas backing store follows `devicePixelRatio` (capped at 2), so it stays sharp at 125-200 % display scaling; at 100 % it is unchanged.
- Graphics memory: on the radar canvas, no `fill()` of a path and no `clip()` in the frame loop. Chromium (Skia Graphite) then keeps a 4-sample color and depth copy of the whole canvas, about 30 MB at 2560 × 1440; discs are round line caps (`drawDisc`) and the logo is a pattern painted by one. The clock has its own layer (`will-change: opacity`, which keeps the text at its exact subpixel place, unlike `transform`) so the center panel is not drawn again every second, and card gradients are `no-repeat` because a tiled gradient on a card of fractional size goes through a card-sized texture. To see where the memory goes: a `disabled-by-default-memory-infra` trace of the page through the DevTools protocol, taken a minute after the start (unused textures live that long).
- A missing or stale reading keeps its last valid value on screen (no jump to a dash) with the existing stale cues: card badge, greyed sub-metric or radar value, and an accessible value marked stale. Only a reading never received shows "—". The 60 s history leaves a gap for the missing sample.
- Top-process ranking uses its own PDH query sampled every 4 s (CPU averaged over that window) and is protected against overlapping calls. It reads `Process V2` (Windows 11, instances `name:pid`), which also names the GPU and NPU clients; on Windows 10 the legacy `Process` object repeats a name per instance and its counters are paired by occurrence.
- A discarded warm-up collection at startup makes the first visible frame show fresh values even after a covered start.
- GPU routing is left to Windows; NexusWpp does not write DirectX GPU preferences.
- A 250 ms coverage check (physical pixels, monitors from `EnumDisplayMonitors`) pauses work only when all monitor work areas stay covered for 1.5 s, or at once when the session is inactive or the session's display is off (`GUID_SESSION_DISPLAY_STATUS`, never in a Remote Desktop session). The same check puts a displaced wallpaper back over the virtual screen. The mouse hook is uninstalled while paused and reinstalled on resume. While paused, a WinEvent hook (foreground, move/size end, minimize, show/hide/destroy of top-level windows) re-checks within about 60 ms; the hook exists only while paused. WebView2 stays visible and is never suspended for occlusion; the real composed scene remains available before animation resumes.
- Canvas pixels, particles and critical-state styling survive pause. CSS animations and in-flight transitions pause, clock callbacks stop, and stale asynchronous telemetry is discarded. The page requests runtime state after its listener is ready, including recovery/navigation.
- The mouse hook runs on its own message-pump thread, consuming immutable routing snapshots from the UI thread.
