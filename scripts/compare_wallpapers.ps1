<#
Compares what four desktops cost on this PC: the plain Windows wallpaper, NexusWpp (Store), Lively Wallpaper (Store)
with its bundled system-stats example, and Rainmeter (portable) with its own CPU/RAM/network skins.

It takes over the real desktop, so it runs only while the user is away: it waits for a long absence and a calm PC,
stops at the first key press or mouse move, and always puts the desktop back. It never simulates any input.
Stopped by the user, it waits for the next absence and starts again from the beginning, until GiveUpAt.

What the user must do before leaving:
  - leave the screen ON: this script never wakes it. While it is off, nothing starts and journal.log says so;
    once on, the script keeps it on;
  - put the mouse pointer in the MIDDLE of the screen: a notification stays for ever while the pointer rests on it;
  - touch neither mouse nor keyboard for 75 minutes once it has started. It first waits for IdleMinutes without input
    and CalmSeconds of calm: about 100 minutes in all with the default values, 80 with -IdleMinutes 2;
  - better: turn on "Do not disturb". A notification during a run makes that run invalid. Those that stay are closed by
    ending ShellExperienceHost, which Windows starts again; they remain in the notification centre.

  compare_wallpapers.ps1            full run (about 75 minutes once started)
  compare_wallpapers.ps1 -DryRun    real counters, nothing changed on the desktop
  compare_wallpapers.ps1 -Restore   puts the desktop back from the state file after a crash

Exit codes: 0 finished, 1 error, 2 stopped by the user or by the display going off, 3 never started (PC in use or busy, or display off, until the limit).
Run it from a normal process: from inside a Store application, AppData and HKCU writes are redirected and it refuses.
#>
param(
    [switch]$DryRun,
    [switch]$Restore,
    [switch]$FrontCover,     # the covering window takes the foreground, like a game just started
    [ValidateRange(0, 600)][double]$IdleMinutes = 20,
    [ValidateRange(10, 3600)][int]$CalmSeconds = 120,
    [ValidateRange(1, 100)][double]$CalmCpuPercent = 10,
    [ValidatePattern('^\d{2}:\d{2}$')][string]$GiveUpAt = '07:00',
    [ValidateRange(1, 20)][int]$Rounds = 5,
    [ValidateRange(1, 600)][int]$SettleSeconds = 45,
    [ValidateRange(1, 600)][int]$CoveredSettleSeconds = 30,
    [ValidateRange(2, 600)][int]$MeasureSeconds = 60,
    [ValidateRange(5, 600)][int]$TrialSeconds = 20,
    [ValidateRange(1, 80)][int]$LimitMinutes = 78,
    [ValidateRange(1, 10)][int]$MaxStarts = 3,
    [string]$RainmeterFolder = "$HOME\.nexus\bancs\rainmeter\app",
    [string]$ResultsRoot = "$HOME\.nexus\bancs\wallpapers",
    [string]$StatePath = ''
)
$ErrorActionPreference = 'Stop'
[Threading.Thread]::CurrentThread.CurrentCulture = [Globalization.CultureInfo]::InvariantCulture
if (-not $StatePath) { $StatePath = Join-Path $ResultsRoot 'restore-state.json' }

if (-not ('WallpaperBench.Native' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot 'compare_wallpapers.cs') -IgnoreWarnings -ReferencedAssemblies @(
        'System.Windows.Forms', 'System.Windows.Forms.Primitives', 'System.Drawing', 'System.Drawing.Common', 'System.Drawing.Primitives',
        'System.Collections', 'System.Diagnostics.Process', 'System.Threading', 'System.Threading.Thread', 'System.Runtime.InteropServices',
        'System.ComponentModel.Primitives', 'Microsoft.Win32.Primitives', 'System.Private.Windows.Core', 'System.Private.Windows.GdiPlus')
}

$LivelyFamily = '12030rocksdanister.LivelyWallpaper_97hta09mmv6hy'
$NexusFamily = 'julienpiron.fr.NexusWpp_yq2nr3sn86fpg'
$LivelyExample = '4yvhquwl.pcv'   # "Simple System" (github.com/rocksdanister/system-stats-wallpaper), bundled in Lively's own 1.zip
$Apps = [ordered]@{
    Fixed     = @{ Label = 'Plain Windows wallpaper'; Roots = @() }
    NexusWpp  = @{ Label = 'NexusWpp'; Roots = @('nexuswpp.exe') }
    Lively    = @{ Label = 'Lively (system-stats example)'; Roots = @('Lively.exe', 'Lively.UI.WinUI.exe', 'Lively.Watchdog.exe', 'Lively.Player.WebView2.exe') }
    Rainmeter = @{ Label = 'Rainmeter (illustro System + Network)'; Roots = @('Rainmeter.exe') }
}
$DrawnPercent = @{ NexusWpp = 0.3; Lively = 0.3; Rainmeter = 0.1 }  # share of the screen to change to count as drawn; two small widgets: 0.23 on black
$ToastSeconds = 8            # an ordinary notification leaves by itself in 5 to 7 s; after that it is closed
$ToastReason = 'notification on screen'
$ShellClasses = 'Progman', 'WorkerW', 'Shell_TrayWnd', 'Shell_SecondaryTrayWnd', 'Button'
$BusyNames = '^(vmmem.*|vmwp|qemu-system.*|emulator.*|msbuild|csc|vbcscompiler|cl|link|clang.*|ninja|cargo|rustc|gradle.*|java|unrealeditor.*|shadercompileworker.*|.*-win64-shipping|testhost.*)(\.exe)?$'

$script:LogPath = $null
function Write-Log([string]$Text) {
    $line = '[{0:yyyy-MM-dd HH:mm:ss}] {1}' -f (Get-Date), $Text
    Write-Host $line
    if ($script:LogPath) { Add-Content -LiteralPath $script:LogPath -Value $line -Encoding utf8 }
}

# ---- Everything that touches the PC goes through this table: the dry run and the tests replace entries of it. ----
$Desktop = @{
    Now             = { Get-Date }
    Sleep           = { param($Milliseconds) Start-Sleep -Milliseconds $Milliseconds }
    IdleSeconds     = { [WallpaperBench.Native]::IdleSeconds() }
    OnUserDesktop   = { [WallpaperBench.Native]::OnUserDesktop() }
    Sound           = { [WallpaperBench.Native]::SoundLevel() }
    StartWatch      = { [WallpaperBench.Native]::StartWatch() }
    StopWatch       = { [WallpaperBench.Native]::StopWatch() }
    InputSeen       = { [WallpaperBench.Native]::InputSeen }
    KeepAwake       = { param($On, $Display) [WallpaperBench.Native]::KeepAwake($On, [bool]$Display) }
    DisplayOn       = { [WallpaperBench.Native]::DisplayState() -ne 0 }
    Toasts          = { [WallpaperBench.Native]::Toasts('ShellExperienceHost') }
    CloseToast      = { param($Window) Stop-Process -Id $Window.Pid -Force }
    Samples         = { [WallpaperBench.Native]::Processes() }
    BusyTime        = { [WallpaperBench.Native]::BusyTime() }
    Watts           = { [WallpaperBench.Native]::Watts() }
    Gpu             = { Read-Gpu }
    ScreenMode      = { [WallpaperBench.Native]::ScreenMode() }
    Windows         = { [WallpaperBench.Native]::Windows() }
    DesktopChildren = { [WallpaperBench.Native]::DesktopChildren() }
    MinimizeWindow  = { param($Window) [WallpaperBench.Native]::Minimize($Window.Handle) }
    RestoreWindow   = { param($Window) [WallpaperBench.Native]::Restore($Window.Handle, $Window.Pid, $Window.Class, $Window.Placement) }
    Foreground      = { [WallpaperBench.Native]::Foreground() }
    Focus           = { param($Handle) [WallpaperBench.Native]::Focus($Handle) }
    ShowCover       = { [WallpaperBench.Native]::ShowCover([bool]$FrontCover) }
    HideCover       = { [WallpaperBench.Native]::HideCover() }
    CoverInFront    = { [WallpaperBench.Native]::CoverInFront }
    Capture         = { param($Path) , [WallpaperBench.Native]::Capture($Path) }
    Wallpaper       = { [WallpaperBench.Native]::Wallpaper() }
    PaintWallpaper  = { param($Path, $Save) [WallpaperBench.Native]::PaintWallpaper($Path, $Save) }
    Journal         = { Read-Journal }
    StartupEntries  = { Get-StartupEntry }
    RemoveStartup   = { param($Entry, $Before) Remove-StartupEntry $Entry $Before }
    StartApp        = { param($Name) Start-RealApp $Name }
    AskToQuit       = { param($Name) Request-RealQuit $Name }
    Kill            = { param($Sample) Stop-Process -Id $Sample.Pid -Force -ErrorAction SilentlyContinue }
}

# ---- Counters --------------------------------------------------------------------------------------------------
# Root processes by name and every descendant. A parent identifier reused by a younger process is not a parent.
function Get-Family($Samples, [string[]]$Roots) {
    $family = @{}
    if (-not $Roots) { return $family }
    $children = @{}
    $queue = [Collections.Generic.Queue[object]]::new()
    foreach ($sample in $Samples) {
        if ($children.ContainsKey($sample.ParentPid)) { $children[$sample.ParentPid].Add($sample) }
        else { $children[$sample.ParentPid] = [Collections.Generic.List[object]]@($sample) }
        if ($Roots -contains $sample.Name) { $family[$sample.Key] = $sample; $queue.Enqueue($sample) }
    }
    while ($queue.Count) {
        $parent = $queue.Dequeue()
        foreach ($child in $children[$parent.Pid]) {
            if ($null -eq $child -or $child.CreateTime -lt $parent.CreateTime -or $family.ContainsKey($child.Key)) { continue }
            $family[$child.Key] = $child; $queue.Enqueue($child)
        }
    }
    $family
}

function Read-Gpu {
    $engines = @{}; $memory = @{}
    foreach ($row in Get-CimInstance Win32_PerfRawData_GPUPerformanceCounters_GPUEngine -Property Name, RunningTime) { $engines[$row.Name] = [double]$row.RunningTime }
    foreach ($row in Get-CimInstance Win32_PerfRawData_GPUPerformanceCounters_GPUProcessMemory -Property Name, DedicatedUsage, SharedUsage) {
        $memory[$row.Name] = @([double]$row.DedicatedUsage, [double]$row.SharedUsage)
    }
    @{ Engines = $engines; Memory = $memory }
}

# The counters only carry an adapter LUID. DirectX names it in the registry; keys of earlier boots stay there, so
# the LUID must also exist among the live counters.
function Get-MainAdapter {
    $live = @(Get-CimInstance Win32_PerfRawData_GPUPerformanceCounters_GPUAdapterMemory | ForEach-Object { if ($_.Name -match '(luid_0x\w+_0x\w+)_phys') { $Matches[1].ToLowerInvariant() } })
    $found = foreach ($key in Get-ChildItem 'HKLM:\SOFTWARE\Microsoft\DirectX' -ErrorAction SilentlyContinue) {
        $value = $key | Get-ItemProperty
        if ($null -eq $value.AdapterLuid -or -not $value.Description) { continue }
        $luid = 'luid_0x{0:x8}_0x{1:x8}' -f ([int64]$value.AdapterLuid -shr 32), ([int64]$value.AdapterLuid -band 0xFFFFFFFFL)
        if ($live -contains $luid) { [pscustomobject]@{ Name = $value.Description; Luid = $luid; Memory = [int64]$value.DedicatedVideoMemory } }
    }
    $main = $found | Sort-Object Memory -Descending | Select-Object -First 1
    if (-not $main) { throw 'No graphics adapter could be matched with the GPU counters.' }
    $main
}

# Engine use and memory of a set of processes, on the main adapter and on the others.
function Get-GpuUse($First, $Last, [double]$Seconds, $ProcessIds, [string]$Luid) {
    $engines = @{}; $use = @{ Engine = 0.0; EngineName = ''; OtherEngine = 0.0; Dedicated = 0.0; Shared = 0.0; OtherShared = 0.0 }
    foreach ($name in $Last.Engines.Keys) {
        if ($name -notmatch '^pid_(\d+)_(luid_\w+?_\w+?)_phys_(.+)$' -or -not $ProcessIds.ContainsKey([int]$Matches[1])) { continue }
        $key = $Matches[2].ToLowerInvariant() + '|' + $Matches[3]
        # An engine first used during the window starts from zero.
        $engines[$key] += [Math]::Max(0, $Last.Engines[$name] - [double]$First.Engines[$name]) / 1e7 / $Seconds * 100
    }
    foreach ($key in $engines.Keys) {
        if ($key.StartsWith($Luid)) { if ($engines[$key] -gt $use.Engine) { $use.Engine = $engines[$key]; $use.EngineName = ($key -split 'engtype_')[-1] } }
        elseif ($engines[$key] -gt $use.OtherEngine) { $use.OtherEngine = $engines[$key] }
    }
    foreach ($name in $Last.Memory.Keys) {
        if ($name -notmatch '^pid_(\d+)_(luid_\w+?_\w+?)_phys' -or -not $ProcessIds.ContainsKey([int]$Matches[1])) { continue }
        if ($Matches[2].ToLowerInvariant() -eq $Luid) { $use.Dedicated += $Last.Memory[$name][0]; $use.Shared += $Last.Memory[$name][1] }
        else { $use.OtherShared += $Last.Memory[$name][0] + $Last.Memory[$name][1] }
    }
    $use
}

function Get-Median($Values) {
    $sorted = @($Values | Where-Object { $null -ne $_ -and -not [double]::IsNaN($_) } | Sort-Object)
    if (-not $sorted.Count) { return $null }
    $middle = [int][Math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2) { $sorted[$middle] } else { ($sorted[$middle - 1] + $sorted[$middle]) / 2 }
}
function Format-Round($Value, [int]$Digits = 2) { if ($null -eq $Value -or [double]::IsNaN($Value)) { $null } else { [Math]::Round([double]$Value, $Digits) } }

# ---- Stopping --------------------------------------------------------------------------------------------------
$script:Deadline = $null
function Assert-Continue {
    if (& $Desktop.InputSeen) { throw [OperationCanceledException]::new('The user is back (keyboard or mouse used).') }
    # Nothing is drawn on a display that is off, and lighting it again is up to the user.
    if (-not $DryRun -and -not (& $Desktop.DisplayOn)) { throw [OperationCanceledException]::new('The display went off.') }
    if (-not (& $Desktop.OnUserDesktop)) { throw 'The session was locked or another desktop is shown.' }
    if ($script:Deadline -and (& $Desktop.Now) -gt $script:Deadline) { throw [TimeoutException]::new('Time limit reached.') }
}
function Wait-Bench([double]$Seconds) {
    $end = (& $Desktop.Now).AddSeconds($Seconds)
    while ($true) {
        Assert-Continue
        $left = ($end - (& $Desktop.Now)).TotalMilliseconds
        if ($left -le 0) { return }
        & $Desktop.Sleep ([int][Math]::Max(1, [Math]::Min(200, $left)))
    }
}

# ---- Notifications ---------------------------------------------------------------------------------------------
$script:ToastSeen = $false
function Watch-Toast { if (-not $DryRun -and @(& $Desktop.Toasts).Count) { $script:ToastSeen = $true } }

# Lets the notifications leave, then closes those that stay (they come one after another). True when there was one.
function Clear-Toast {
    if ($DryRun) { return $false }
    $begin = $since = & $Desktop.Now
    $patience = $ToastSeconds; $found = $false
    while ($true) {
        $toasts = @(& $Desktop.Toasts)
        if (-not $toasts.Count) { return $found }
        $now = & $Desktop.Now
        if (-not $found) { $found = $true; Write-Log 'Notification on screen: waiting for it to leave.' }
        if (($now - $begin).TotalSeconds -ge 30) { Write-Log 'Notifications still on screen after 30 s: going on, the run will be marked.'; return $true }
        if (($now - $since).TotalSeconds -ge $patience) {
            try { & $Desktop.CloseToast $toasts[0]; Write-Log 'Notification closed (kept in the notification centre).' }
            catch { Write-Log "Notification not closed: $($_.Exception.Message)" }
            $since = $now; $patience = 1
        }
        Wait-Bench 0.5
    }
}

# ---- Measure ---------------------------------------------------------------------------------------------------
function Measure-Window([string]$App, [double]$Seconds) {
    $groups = [ordered]@{ App = $Apps[$App].Roots; Dwm = @('dwm.exe'); Wmi = @('WmiPrvSE.exe') }
    $total = @{}; $seen = @{}; $previous = @{}; $working = [Collections.Generic.List[double]]::new(); $commit = [Collections.Generic.List[double]]::new(); $watts = [Collections.Generic.List[double]]::new()
    foreach ($group in $groups.Keys) { $total[$group] = 0.0; $seen[$group] = @{} }
    $cycles = 0.0; $count = 0
    $started = & $Desktop.Now
    $startedFile = $started.ToFileTimeUtc()
    $gpuFirst = & $Desktop.Gpu
    $gpuFrom = & $Desktop.Now
    $busyFirst = $null; $from = $null
    do {
        Watch-Toast
        $samples = @(& $Desktop.Samples)
        $at = & $Desktop.Now
        $first = $null -eq $from
        if ($first) { $from = $at; $busyFirst = & $Desktop.BusyTime }
        foreach ($group in $groups.Keys) {
            $family = Get-Family $samples $groups[$group]
            foreach ($sample in $family.Values) {
                $seen[$group][$sample.Pid] = $true
                $old = $previous["$group|$($sample.Key)"]
                if ($old) {
                    $total[$group] += $sample.CpuTime - $old.CpuTime
                    if ($group -eq 'App') { $cycles += [double]$sample.Cycles - [double]$old.Cycles }
                } elseif (-not $first -and $sample.CreateTime -ge $startedFile) {
                    $total[$group] += $sample.CpuTime
                    if ($group -eq 'App') { $cycles += [double]$sample.Cycles }
                }
                $previous["$group|$($sample.Key)"] = $sample
            }
            if ($group -eq 'App') {
                $count = [Math]::Max($count, $family.Count)
                $working.Add([double]($family.Values | Measure-Object PrivateWorkingSet -Sum).Sum)
                $commit.Add([double]($family.Values | Measure-Object PrivateCommit -Sum).Sum)
            }
        }
        $watts.Add([double](& $Desktop.Watts))
        $elapsed = ($at - $from).TotalSeconds
        if ($elapsed -ge $Seconds) { break }
        Wait-Bench ([Math]::Min(1, $Seconds - $elapsed))
    } while ($true)
    $busy = (& $Desktop.BusyTime) - $busyFirst
    $gpuLast = & $Desktop.Gpu
    $gpuSeconds = ((& $Desktop.Now) - $gpuFrom).TotalSeconds
    $gpu = Get-GpuUse $gpuFirst $gpuLast $gpuSeconds $seen.App $Adapter.Luid
    $dwm = Get-GpuUse $gpuFirst $gpuLast $gpuSeconds $seen.Dwm $Adapter.Luid
    $percent = { param($Time) $Time / 1e7 / $elapsed * 100 }
    [pscustomobject][ordered]@{
        StartedAt = $started.ToString('s'); Seconds = Format-Round $elapsed 1; Processes = $count
        CpuPercentOfOneCore = Format-Round (& $percent $total.App) 3
        CpuPercentOfPc = Format-Round ((& $percent $total.App) / [Environment]::ProcessorCount) 4
        MegacyclesPerSecond = Format-Round ($cycles / 1e6 / $elapsed) 1
        PrivateWorkingSetMB = Format-Round ((Get-Median $working) / 1MB) 1
        PrivateCommitMB = Format-Round ((Get-Median $commit) / 1MB) 1
        GpuDedicatedMB = Format-Round ($gpu.Dedicated / 1MB) 1; GpuSharedMB = Format-Round ($gpu.Shared / 1MB) 1
        GpuBusiestEnginePercent = Format-Round $gpu.Engine 3; GpuBusiestEngine = $gpu.EngineName
        OtherGpuEnginePercent = Format-Round $gpu.OtherEngine 3; OtherGpuMB = Format-Round ($gpu.OtherShared / 1MB) 1
        CardWatts = Format-Round (Get-Median $watts) 2
        DwmCpuPercentOfOneCore = Format-Round (& $percent $total.Dwm) 3
        DwmGpuBusiestEnginePercent = Format-Round $dwm.Engine 3; DwmGpuDedicatedMB = Format-Round ($dwm.Dedicated / 1MB) 1
        WmiCpuPercentOfOneCore = Format-Round (& $percent $total.Wmi) 3
        RestOfPcPercent = Format-Round ((& $percent ($busy - $total.App - $total.Dwm)) / [Environment]::ProcessorCount) 2
    }
}

# ---- Validity --------------------------------------------------------------------------------------------------
# NexusWpp writes one line per change: without any since its start, the wallpaper is running.
function Get-JournalFact([string[]]$Lines, [datetime]$StartedAt, [datetime]$From, [datetime]$To) {
    $fact = [pscustomobject]@{ Started = $false; State = 'resumed'; ChangedDuring = $false }
    $cut = $StartedAt.AddSeconds(-1); $cut = $cut.AddTicks(-($cut.Ticks % 10000000))
    foreach ($line in $Lines) {
        if ($line -notmatch '^\[(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)\] (.*)$') { continue }
        $time = [datetime]::ParseExact($Matches[1], 'yyyy-MM-dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture); $text = $Matches[2]
        if ($time -lt $cut -or $time -gt $To) { continue }
        if ($text -match '^NexusWpp .* starting on Windows') { $fact.Started = $true; $fact.State = 'resumed' }
        elseif ($text -match '^Runtime (suspended|resumed)') {
            $fact.State = $Matches[1]
            if ($time -gt $From) { $fact.ChangedDuring = $true }
        }
    }
    $fact
}

# Every reason why a run cannot be trusted; none means valid.
function Get-InvalidReason([string]$App, [string]$State, $Row, $Fact) {
    if ($Fact.DryRun) { 'dry run' }
    if ($Row.Seconds -lt $Fact.PlannedSeconds * 0.95) { "only $($Row.Seconds) s measured" }
    if ($App -ne 'Fixed' -and $Row.Processes -eq 0) { 'application not running' }
    if ($Fact.Toast) { $ToastReason }
    if ($Fact.Strangers) { "also running: $($Fact.Strangers -join ', ')" }
    if ($Fact.ScreenMode -ne $Fact.ExpectedScreenMode) { "screen changed to $($Fact.ScreenMode)" }
    if ($Row.RestOfPcPercent -gt $CalmCpuPercent) { "rest of the PC busy ($($Row.RestOfPcPercent) %)" }
    if ($State -eq 'visible') {
        if ($Fact.OtherWindows) { "other window visible: $($Fact.OtherWindows -join ', ')" }
        if ($App -ne 'Fixed') {
            if (-not $Fact.HasWindow) { 'no window of the application on the desktop' }
            if ($Fact.DrawnPercent -lt $DrawnPercent[$App]) { "not drawn on the desktop ($($Fact.DrawnPercent) % of the pixels differ)" }
            if ($Fact.MovingPercent -le 0) { 'image frozen' }
        }
    } elseif ($Fact.CoverPercent -lt 99) { "desktop not covered ($($Fact.CoverPercent) %)" }
    if ($State -ne 'visible' -and $Fact.NotInFront) { 'cover not in the foreground' }
    if ($App -eq 'NexusWpp') {
        $wanted = if ($State -eq 'visible') { 'resumed' } else { 'suspended' }
        if (-not $Fact.Journal.Started) { 'no start in the NexusWpp journal' }
        elseif ($Fact.Journal.State -ne $wanted) { "NexusWpp journal says $($Fact.Journal.State), expected $wanted" }
        elseif ($Fact.Journal.ChangedDuring) { 'NexusWpp paused or resumed during the measurement' }
    }
}

# Windows that hide a part of the desktop. Cloaked, see-through, tiny and off-screen ones do not count.
function Get-BlockingWindow($Windows, $FamilyIds = @{}) {
    foreach ($window in $Windows) {
        if ($window.Minimized -or $window.Cloaked -or $window.SeeThrough -or $ShellClasses -contains $window.Class) { continue }
        if ($window.PixelsOnScreen -lt 2500 -or $FamilyIds.ContainsKey($window.Pid) -or $window.Pid -eq $PID) { continue }
        $window
    }
}
function Get-WindowLabel($Window) {
    $process = Get-Process -Id $Window.Pid -ErrorAction SilentlyContinue
    '{0}/{1} {2}x{3}' -f $(if ($process) { $process.Name } else { $Window.Pid }), $Window.Class, $Window.Width, $Window.Height
}

function Read-Journal {
    $lines = @()
    # The packaged application writes in the real folder only when an older EXE version left a journal there.
    $newest = "$env:LOCALAPPDATA\NexusWpp", "$env:LOCALAPPDATA\Packages\$NexusFamily\LocalCache\Local\NexusWpp" |
        ForEach-Object { Get-Item -LiteralPath "$_\webview_debug.log" -ErrorAction SilentlyContinue } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $newest) { return $lines }
    $old = Get-Item -LiteralPath "$($newest.FullName).old" -ErrorAction SilentlyContinue
    if ($old -and $old.LastWriteTime -gt (Get-Date).AddMinutes(-15)) { $lines += Get-Content -LiteralPath $old.FullName -Tail 200 }
    $lines + @(Get-Content -LiteralPath $newest.FullName -Tail 400)
}

# ---- Applications ----------------------------------------------------------------------------------------------
function Initialize-Lively {
    $package = Get-AppxPackage -Name '12030rocksdanister.LivelyWallpaper'
    $data = "$env:LOCALAPPDATA\Packages\$LivelyFamily\LocalCache\Local\Lively Wallpaper"
    $target = "$data\Library\wallpapers\$LivelyExample"
    if (-not (Test-Path -LiteralPath "$target\LivelyInfo.json")) {
        # Same content as Lively's own first run, which would also open its welcome window.
        New-Item -ItemType Directory -Path $target -Force | Out-Null
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = [IO.Compression.ZipFile]::OpenRead("$($package.InstallLocation)\Build\Bundle\wallpapers\1.zip")
        try {
            foreach ($entry in $zip.Entries | Where-Object { $_.FullName.StartsWith("$LivelyExample/") -and $_.Name }) {
                $file = [IO.Path]::GetFullPath((Join-Path (Split-Path $target) $entry.FullName))
                if (-not $file.StartsWith("$target\")) { throw "Unexpected path in the Lively bundle: $($entry.FullName)" }
                New-Item -ItemType Directory -Path (Split-Path $file) -Force | Out-Null
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $file, $true)
            }
        } finally { $zip.Dispose() }
    }
    # Default settings except: no welcome window, no start with Windows, sound off.
    $path = "$data\Settings.json"
    $settings = if (Test-Path -LiteralPath $path) { Get-Content -LiteralPath $path -Raw | ConvertFrom-Json -AsHashtable } else { @{} }
    $settings.IsFirstRun = $false; $settings.Startup = $false; $settings.AudioVolumeGlobal = 0
    [IO.File]::WriteAllText($path, ($settings | ConvertTo-Json -Depth 8))
}

function Initialize-Rainmeter([string]$Folder) {
    $skins = Join-Path $Folder 'BenchSkins\illustro'
    foreach ($name in '@Resources', 'System') {
        New-Item -ItemType Directory -Path "$skins\$name" -Force | Out-Null
        Copy-Item -Path "$Folder\Defaults\Skins\illustro\$name\*" -Destination "$skins\$name" -Force
    }
    # The Network skin without its public IP address: no request to an outside server, no address in the captures.
    New-Item -ItemType Directory -Path "$skins\Network" -Force | Out-Null
    $skip = $false
    $lines = foreach ($line in Get-Content -LiteralPath "$Folder\Defaults\Skins\illustro\Network\Network.ini") {
        if ($line -match '^\[(.+)\]') { $skip = $Matches[1] -in 'measureIP', 'meterIPLabel', 'meterIPValue' }
        if (-not $skip) { $line }
    }
    Set-Content -LiteralPath "$skins\Network\Network.ini" -Value $lines -Encoding unicode
    # Settings kept next to the program: elsewhere Rainmeter would register its .rmskin file type for the user.
    # An existing .data file avoids the welcome notification.
    Set-Content -LiteralPath "$Folder\NexusBench.data" -Value '[Rainmeter]' -Encoding unicode
    Set-Content -LiteralPath "$Folder\NexusBench.ini" -Encoding unicode -Value @(
        '[Rainmeter]', "SkinPath=$Folder\BenchSkins\", 'Language=1033', 'DisableAutoUpdate=1', 'DisableVersionCheck=1', '',
        '[illustro\System]', 'Active=1', 'WindowX=(#SCREENAREAWIDTH#-250)', 'WindowY=68', '',
        '[illustro\Network]', 'Active=1', 'WindowX=(#SCREENAREAWIDTH#-250)', 'WindowY=200')
}

function Start-RealApp([string]$Name) {
    switch ($Name) {
        'NexusWpp' { [void][WallpaperBench.Native]::StartStoreApp("$NexusFamily!NexusWpp", '') }
        'Lively' {
            # --systemLaunch: the argument Lively gives itself at session start, without its main window.
            [void][WallpaperBench.Native]::StartStoreApp("$LivelyFamily!App", '--systemLaunch')
            # It shows its last wallpaper again by itself; the first time, it is asked for the example.
            for ($i = 0; $i -lt 3; $i++) {
                Wait-Bench 6
                if (@(& $Desktop.Samples | Where-Object Name -EQ 'Lively.Player.WebView2.exe').Count) { break }
                [void][WallpaperBench.Native]::StartStoreApp("$LivelyFamily!App", "setwp --file `"$env:LOCALAPPDATA\Lively Wallpaper\Library\wallpapers\$LivelyExample`"")
            }
        }
        'Rainmeter' { Start-Process -FilePath "$RainmeterFolder\Rainmeter.exe" -ArgumentList "`"$RainmeterFolder\NexusBench.ini`"" -WorkingDirectory $RainmeterFolder }
    }
}
function Request-RealQuit([string]$Name) {
    switch ($Name) {
        'Lively' { [void][WallpaperBench.Native]::StartStoreApp("$LivelyFamily!App", '--shutdown true') }
        'Rainmeter' { Start-Process -FilePath "$RainmeterFolder\Rainmeter.exe" -ArgumentList '!Quit' -WorkingDirectory $RainmeterFolder }
        # NexusWpp has no command to quit: its process is ended, as in the other scripts of this folder.
    }
}

$script:Restoring = $false
function Stop-App([string]$Name) {
    if (-not $Apps[$Name].Roots) { return }
    $family = Get-Family @(& $Desktop.Samples) $Apps[$Name].Roots
    if (-not $family.Count) { return }
    if ($Name -ne 'NexusWpp') {
        try { & $Desktop.AskToQuit $Name } catch { Write-Log "$Name did not accept the request to quit: $($_.Exception.Message)" }
        for ($i = 0; $i -lt 40; $i++) {
            # The user is back: the restoration shows the windows first, then closes the application itself.
            if (-not $script:Restoring) { Assert-Continue }
            $alive = @(& $Desktop.Samples | Where-Object { $family.ContainsKey($_.Key) })
            if (-not $alive.Count) { break }
            & $Desktop.Sleep 200
        }
    }
    for ($i = 0; $i -lt 15; $i++) {
        $samples = @(& $Desktop.Samples)
        $now = Get-Family $samples $Apps[$Name].Roots
        $alive = @($samples | Where-Object { $family.ContainsKey($_.Key) -or $now.ContainsKey($_.Key) } | Sort-Object CreateTime)
        if (-not $alive.Count) { & $Desktop.PaintWallpaper (& $Desktop.Wallpaper) $false; return }
        foreach ($sample in $alive) { & $Desktop.Kill $sample }
        & $Desktop.Sleep 300
    }
    throw "$($Apps[$Name].Label) could not be closed: $(($alive | ForEach-Object Name) -join ', ')."
}

function Get-StartupEntry {
    $run = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -ErrorAction SilentlyContinue
    foreach ($property in @($run.PSObject.Properties | Where-Object Name -NotLike 'PS*')) { [pscustomobject]@{ Kind = 'Run'; Name = $property.Name; Value = "$($property.Value)" } }
    foreach ($file in Get-ChildItem -LiteralPath ([Environment]::GetFolderPath('Startup')) -File) { [pscustomobject]@{ Kind = 'Folder'; Name = $file.Name; Value = $file.FullName } }
    $task = "HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\$LivelyFamily\AppStartup"
    $state = (Get-ItemProperty $task -ErrorAction SilentlyContinue).State
    if ($null -ne $state) { [pscustomobject]@{ Kind = 'StoreTask'; Name = $task; Value = "$state" } }
}
# Only what Lively or Rainmeter added during the comparison.
function Remove-StartupEntry($Entry, $Before) {
    switch ($Entry.Kind) {
        'Run' { Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name $Entry.Name }
        'Folder' {
            Add-Type -AssemblyName Microsoft.VisualBasic
            [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($Entry.Value, 'OnlyErrorDialogs', 'SendToRecycleBin')
        }
        'StoreTask' { Set-ItemProperty $Entry.Name -Name State -Value ([int]$(if ($Before) { $Before.Value } else { 0 })) }
    }
}

# ---- State and restoration -------------------------------------------------------------------------------------
function Save-State([string]$Path) {
    $samples = @(& $Desktop.Samples)
    $windows = @(Get-BlockingWindow (& $Desktop.Windows) | Where-Object { -not ($_.ExStyle -band 0x80) -or ($_.ExStyle -band 0x40000) })
    $state = [ordered]@{
        SavedAt = (& $Desktop.Now).ToString('s'); ScriptPid = $PID
        NexusWppRunning = [bool]@($samples | Where-Object Name -EQ 'nexuswpp.exe').Count
        Wallpaper = "$(& $Desktop.Wallpaper)"; Foreground = [long](& $Desktop.Foreground)
        Startup = @(& $Desktop.StartupEntries)
        Windows = @($windows | Select-Object Handle, Pid, Class, Maximized, Placement)  # front to back, no title kept
    }
    $folder = Split-Path $Path
    if (-not (Test-Path -LiteralPath $folder)) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }
    # Written whole before the first change: a crash cannot leave half a file.
    [IO.File]::WriteAllText("$Path.tmp", ($state | ConvertTo-Json -Depth 5))
    [IO.File]::Move("$Path.tmp", $Path, $true)
    [pscustomobject]$state
}

# What the user sees first, then the slower steps. A failing step never prevents the next ones.
function Restore-Desktop([string]$Path) {
    $state = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
    $problems = [Collections.Generic.List[string]]::new()
    $script:Restoring = $true
    $step = { param($Name, $Action) try { & $Action } catch { $problems.Add("${Name}: $($_.Exception.Message)") } }
    & $step 'cover' { & $Desktop.HideCover }
    & $step 'windows' {
        $list = @($state.Windows); [array]::Reverse($list)
        foreach ($window in $list) { & $step "window $($window.Class)" { [void](& $Desktop.RestoreWindow $window) }; & $Desktop.Sleep 30 }
        if ($state.Foreground) { & $Desktop.Focus $state.Foreground }
    }
    foreach ($name in 'Lively', 'Rainmeter') { & $step $name { Stop-App $name } }
    & $step 'wallpaper' {
        $changed = "$(& $Desktop.Wallpaper)" -ne $state.Wallpaper
        & $Desktop.PaintWallpaper $state.Wallpaper $changed
    }
    & $step 'NexusWpp' {
        $running = @(& $Desktop.Samples | Where-Object Name -EQ 'nexuswpp.exe').Count
        if ($state.NexusWppRunning -and -not $running) {
            & $Desktop.StartApp 'NexusWpp'
            for ($i = 0; $i -lt 50 -and -not $running; $i++) { & $Desktop.Sleep 200; $running = @(& $Desktop.Samples | Where-Object Name -EQ 'nexuswpp.exe').Count }
            if (-not $running) { throw 'it did not start again.' }
        } elseif (-not $state.NexusWppRunning -and $running) { Stop-App 'NexusWpp' }
    }
    & $step 'automatic starts' {
        foreach ($entry in @(& $Desktop.StartupEntries)) {
            $before = $state.Startup | Where-Object { $_.Kind -eq $entry.Kind -and $_.Name -eq $entry.Name } | Select-Object -First 1
            if ($before -and $before.Value -eq $entry.Value) { continue }
            if ($entry.Kind -eq 'StoreTask') { if ($entry.Value -notin '2', '4') { continue } }
            elseif ("$($entry.Name) $($entry.Value)" -notmatch 'lively|rainmeter') { continue }
            & $Desktop.RemoveStartup $entry $before
            Write-Log "Automatic start removed: $($entry.Kind) $($entry.Name)"
        }
    }
    & $step 'sleep' { & $Desktop.KeepAwake $false }
    if ($problems.Count) {
        foreach ($problem in $problems) { Write-Log "NOT RESTORED - $problem" }
        Write-Log "State kept in $Path; run again with -Restore."
        return $false
    }
    [IO.File]::Move($Path, [IO.Path]::ChangeExtension($Path, '.restored.json'), $true)
    Write-Log 'Desktop restored.'
    $true
}

# ---- Waiting for the user to be away ---------------------------------------------------------------------------
function Get-GiveUpTime([datetime]$Now, [string]$At) {
    $time = $Now.Date + [timespan]::Parse($At)
    if ($time -le $Now) { $time.AddDays(1) } else { $time }
}

# Why the comparison cannot start now, or nothing. History: samples of the last CalmSeconds.
function Get-WaitReason($History) {
    $idle = & $Desktop.IdleSeconds
    if (-not (& $Desktop.OnUserDesktop)) { return 'session locked' }
    if (-not (& $Desktop.DisplayOn)) { return 'display off (turn the screen on; it is never woken from here)' }
    if ($idle -lt $IdleMinutes * 60) { return 'user present' }
    $last = $History[-1]; $first = $History[0]
    $span = ($last.At - $first.At).TotalSeconds
    if ($span -lt $CalmSeconds) { return 'watching the load' }
    if (@($History | Where-Object Sound -GT 0.0001).Count) { return 'sound playing' }
    $load = ($last.Busy - $first.Busy) / 1e7 / $span / [Environment]::ProcessorCount * 100
    if ($load -ge $CalmCpuPercent) { return 'PC busy' }
    foreach ($key in $last.Heavy.Keys) {
        # A process younger than the window counts from zero.
        $start = if ($first.Heavy.ContainsKey($key)) { $first.Heavy[$key].CpuTime } else { 0 }
        if (($last.Heavy[$key].CpuTime - $start) / 1e7 / $span -gt 0.25) { return "$($last.Heavy[$key].Name) working" }
    }
}

function Wait-UserAway {
    $history = [Collections.Generic.List[object]]::new()
    $reported = ''; $held = $null
    while ($true) {
        $now = & $Desktop.Now
        # Kept on only while it is on: asking for a display that is off could light it.
        $on = [bool](& $Desktop.DisplayOn)
        if ($on -ne $held) { & $Desktop.KeepAwake $true $on; $held = $on }
        if ($now -ge $script:GiveUp) { return $false }
        $heavy = @{}
        foreach ($sample in & $Desktop.Samples) { if ($sample.Name -match $BusyNames) { $heavy[$sample.Key] = $sample } }
        $history.Add([pscustomobject]@{ At = $now; Busy = [double](& $Desktop.BusyTime); Sound = [double](& $Desktop.Sound); Heavy = $heavy })
        while ($history.Count -gt 2 -and ($now - $history[1].At).TotalSeconds -ge $CalmSeconds) { $history.RemoveAt(0) }
        $reason = Get-WaitReason $history
        if (-not $reason) { return $true }
        if ($reason -ne $reported) { Write-Log "Waiting: $reason."; $reported = $reason }
        & $Desktop.Sleep 5000
    }
}

# ---- Runs ------------------------------------------------------------------------------------------------------
$script:Reference = $null   # pixels of the plain wallpaper
function Test-Drawn([string]$App) {
    $family = Get-Family @(& $Desktop.Samples) $Apps[$App].Roots
    $ids = @{}; foreach ($sample in $family.Values) { $ids[$sample.Pid] = $true }
    [bool]@(@(& $Desktop.DesktopChildren) + @(& $Desktop.Windows | Where-Object Class -EQ 'RainmeterMeterWindow') |
        Where-Object { $ids.ContainsKey($_.Pid) -and $_.PixelsOnScreen -ge 2500 }).Count
}

function Get-SceneFact([string]$App, [string]$State, [string]$CapturePath) {
    $fact = [ordered]@{ DryRun = [bool]$DryRun; ScreenMode = & $Desktop.ScreenMode; ExpectedScreenMode = $ScreenMode }
    $samples = @(& $Desktop.Samples)
    $fact.Strangers = @(foreach ($other in $Apps.Keys) { if ($other -ne $App -and (Get-Family $samples $Apps[$other].Roots).Count) { $other } })
    $ids = @{}; foreach ($sample in (Get-Family $samples $Apps[$App].Roots).Values) { $ids[$sample.Pid] = $true }
    if ($State -eq 'visible') {
        # A Lively or NexusWpp window outside the desktop is as much in the way as any other.
        $allowed = if ($App -eq 'Rainmeter') { $ids } else { @{} }
        $fact.OtherWindows = @(Get-BlockingWindow (& $Desktop.Windows) $allowed | ForEach-Object { Get-WindowLabel $_ })
        $fact.HasWindow = $App -eq 'Fixed' -or (Test-Drawn $App)
        Watch-Toast
        $pixels = & $Desktop.Capture $CapturePath
        Watch-Toast
        # A notification must not enter the picture the others are compared with.
        if ($App -eq 'Fixed') { if (-not $script:ToastSeen) { $script:Reference = $pixels }; $fact.DrawnPercent = 0; $fact.MovingPercent = 0 }
        else {
            $fact.DrawnPercent = if ($script:Reference) { Format-Round ([WallpaperBench.Native]::Difference($script:Reference, $pixels)) 3 } else { 0 }
            Wait-Bench 3
            $fact.MovingPercent = Format-Round ([WallpaperBench.Native]::Difference($pixels, (& $Desktop.Capture $null))) 4
        }
    } else { $fact.CoverPercent = Format-Round ([WallpaperBench.Native]::CoverShare((& $Desktop.Capture $null))) 2; $fact.NotInFront = $FrontCover -and -not (& $Desktop.CoverInFront) }
    $fact
}

function Measure-State([string]$App, [string]$State, [double]$Settle, [double]$Seconds, [datetime]$AppStart, [string]$CapturePath) {
    [void](Clear-Toast)
    Wait-Bench ([Math]::Max(0, $Settle - $(if ($State -eq 'visible' -and $App -ne 'Fixed') { 3 } else { 0 })))
    if (Clear-Toast) { Wait-Bench 5 }   # the desktop settles again
    $script:ToastSeen = $false
    $fact = Get-SceneFact $App $State $CapturePath
    $fact.PlannedSeconds = $Seconds
    $from = & $Desktop.Now
    $row = Measure-Window $App $Seconds
    if ($App -eq 'NexusWpp') { $fact.Journal = Get-JournalFact @(& $Desktop.Journal) $AppStart $from (& $Desktop.Now) }
    if ($State -eq 'visible') { $fact.OtherWindows = @($fact.OtherWindows + @(Get-BlockingWindow (& $Desktop.Windows) $(if ($App -eq 'Rainmeter') { $ids = @{}; (Get-Family @(& $Desktop.Samples) $Apps[$App].Roots).Values | ForEach-Object { $ids[$_.Pid] = $true }; $ids } else { @{} }) | ForEach-Object { Get-WindowLabel $_ }) | Select-Object -Unique) }
    $fact.Toast = $script:ToastSeen
    $reasons = @(Get-InvalidReason $App $State $row $fact)
    # Lively has no journal of its pauses: a paused page stops using the graphics card.
    $note = if ($App -eq 'Lively' -and $State -eq 'covered') { if ($row.GpuBusiestEnginePercent -lt 0.05) { 'paused (no graphics work)' } else { 'still drawing while covered' } } else { '' }
    $head = [ordered]@{ Round = 0; Position = 0; App = $App; State = $State; Valid = -not $reasons.Count; Invalid = $reasons -join '; '; Note = $note }
    foreach ($property in $row.PSObject.Properties) { $head[$property.Name] = $property.Value }
    $head.DrawnPercent = $fact.DrawnPercent; $head.MovingPercent = $fact.MovingPercent; $head.CoverPercent = $fact.CoverPercent
    $head.Capture = if ($State -eq 'visible' -and $CapturePath) { Split-Path -Leaf $CapturePath } else { '' }
    [pscustomobject]$head
}

# One application: start, desktop visible, desktop covered, stop. Emits one row per state.
function Invoke-App([string]$App, [double]$Settle, [double]$CoveredSettle, [double]$Seconds, [double]$CoveredSeconds, [string]$CapturePath) {
    $start = & $Desktop.Now
    if ($App -ne 'Fixed') {
        & $Desktop.StartApp $App
        while (-not $DryRun -and -not (Test-Drawn $App)) {
            if (((& $Desktop.Now) - $start).TotalSeconds -gt 60) { Write-Log "$App shows no window on the desktop after 60 s."; break }
            Wait-Bench 0.5
        }
    }
    try {
        Measure-State $App 'visible' $Settle $Seconds $start $CapturePath
        & $Desktop.ShowCover
        Measure-State $App 'covered' $CoveredSettle $CoveredSeconds $start ''
    } finally {
        & $Desktop.HideCover
        if (-not (& $Desktop.InputSeen)) { Stop-App $App }
    }
}

function Get-RoundOrder([int]$Round) {
    $names = @($Apps.Keys)
    0..($names.Count - 1) | ForEach-Object { $names[($_ + $Round - 1) % $names.Count] }
}

function Invoke-Trials([string]$Folder) {
    foreach ($app in $Apps.Keys) {
        for ($attempt = 1; $true; $attempt++) {
            Write-Log "Trial: $($Apps[$app].Label)."
            $rows = @(Invoke-App $app ($TrialSeconds - 8) 4 5 5 (Join-Path $Folder "trial-$app.png"))
            # A short trial right after a start is naturally noisy: only what is on screen counts here.
            $bad = @($rows | ForEach-Object { "$($_.Invalid)" -split '; ' } | Where-Object { $_ -and $_ -notlike 'rest of the PC*' -and $_ -ne 'dry run' })
            if ($bad -notcontains $ToastReason -or $attempt -ge 3) { break }
            Write-Log 'A notification appeared during the trial: trying again.'
        }
        if ($bad.Count -and -not $DryRun) { throw "Trial failed for $($Apps[$app].Label): $(($bad | Select-Object -Unique) -join '; '). Nothing was measured." }
    }
}

# ---- Results ---------------------------------------------------------------------------------------------------
$Metrics = [ordered]@{
    MegacyclesPerSecond = 'CPU work, million cycles per second'
    CpuPercentOfOneCore = 'CPU by clock ticks, % of one core'; CpuPercentOfPc = 'CPU by clock ticks, % of the PC'
    PrivateWorkingSetMB = 'Active private memory, MB'; PrivateCommitMB = 'Total private memory, MB'
    GpuDedicatedMB = 'Graphics memory, MB'; GpuBusiestEnginePercent = 'Busiest GPU engine, %'
    OtherGpuMB = 'Other graphics adapter, memory, MB'; OtherGpuEnginePercent = 'Other graphics adapter, busiest engine, %'
    CardWatts = 'Graphics card, W'; CardWattsAbovePlain = 'Graphics card, W above the plain wallpaper of the same round'
    DwmCpuPercentOfOneCore = 'dwm.exe CPU, % of one core'; DwmGpuBusiestEnginePercent = 'dwm.exe busiest GPU engine, %'
}
function Get-Range($Rows, [string]$Metric) {
    $values = @($Rows | ForEach-Object { $_.$Metric } | Where-Object { $null -ne $_ })
    if (-not $values.Count) { return $null }
    $edge = $values | Measure-Object -Minimum -Maximum
    [pscustomobject]@{ Median = Format-Round (Get-Median $values) 3; Minimum = $edge.Minimum; Maximum = $edge.Maximum; Count = $values.Count }
}
function Get-Verdict($Ours, $Theirs) {
    if (-not $Ours -or -not $Theirs) { return 'no data' }
    if ($Ours.Minimum -le $Theirs.Maximum -and $Theirs.Minimum -le $Ours.Maximum) { return 'equivalent' }
    if ($Ours.Maximum -lt $Theirs.Minimum) { 'NexusWpp lower' } else { 'NexusWpp higher' }
}
function New-Summary($Rows, $Info, [string]$Outcome) {
    $out = [Collections.Generic.List[string]]::new()
    $out.Add('# Live desktop comparison'); $out.Add('')
    $out.Add("Outcome: $Outcome"); $out.Add('')
    foreach ($key in $Info.Keys) { $out.Add("- ${key}: $($Info[$key])") }
    $out.Add(''); $out.Add('Each cell: median [minimum - maximum] of the valid runs. Ranges that overlap are called equivalent.')
    foreach ($state in 'visible', 'covered') {
        $out.Add(''); $out.Add("## Desktop $state")
        foreach ($set in @(, @('Fixed', 'NexusWpp', 'Lively')) + @(, @('Fixed', 'NexusWpp', 'Rainmeter'))) {
            $rival = $set[-1]
            $out.Add(''); $out.Add($(if ($rival -eq 'Lively') { '### Live wallpapers' } else { '### Rainmeter (desktop widgets, not a live wallpaper)' })); $out.Add('')
            $out.Add('| Measure | ' + (($set | ForEach-Object { $Apps[$_].Label }) -join ' | ') + " | NexusWpp against $rival |")
            $out.Add('|---|' + ('---|' * ($set.Count + 1)))
            foreach ($metric in $Metrics.Keys) {
                $ranges = @{}
                $cells = foreach ($app in $set) {
                    $range = $ranges[$app] = Get-Range @($Rows | Where-Object { $_.App -eq $app -and $_.State -eq $state -and $_.Valid }) $metric
                    if ($app -eq 'Fixed' -and $metric -notlike 'Dwm*' -and $metric -ne 'CardWatts') { '-' }
                    elseif ($range) { "$($range.Median) [$($range.Minimum) - $($range.Maximum)] (n=$($range.Count))" } else { 'no valid run' }
                }
                $out.Add("| $($Metrics[$metric]) | " + ($cells -join ' | ') + " | $(Get-Verdict $ranges.NexusWpp $ranges[$rival]) |")
            }
        }
    }
    $invalid = @($Rows | Where-Object { -not $_.Valid })
    $out.Add(''); $out.Add("## Invalid runs: $($invalid.Count) of $(@($Rows).Count)"); $out.Add('')
    foreach ($row in $invalid) { $out.Add("- round $($row.Round), $($row.App), $($row.State): $($row.Invalid)") }
    foreach ($group in $Rows | Where-Object Note | Group-Object App, State, Note) { $out.Add("- $($group.Name): $($group.Count) runs") }
    $out.Add(''); $out.Add('## Reading'); $out.Add('')
    foreach ($text in @(
            'Written by the author of NexusWpp. The applications do not show the same thing: see the captures.',
            'Whole process family of each application, WebView2 included; private memory only, so shared memory is never counted twice.',
            'Compare the CPU by cycles: Windows counts CPU time by clock ticks and misses short wake-ups, so for light work its percentage moves (4.5 to 9.7 % on 26/12/2026) while the cycles do not (237 to 239).',
            'The GPU percentage is inflated when the card idles at a low clock: compare the watts too. The spread of the plain wallpaper is the noise.',
            'Rainmeter: its Network skin runs without the public IP address line. Lively: example bundled with the application, default settings, sound off.',
            'The captures show the desktop icons and what NexusWpp displays (local address, drives): look at them before publishing.')) { $out.Add("- $text") }
    $out
}
function Save-Results($Rows, $Info, [string]$Outcome, [string]$Folder) {
    foreach ($row in $Rows) {
        $plain = $Rows | Where-Object { $_.App -eq 'Fixed' -and $_.Valid -and $_.Round -eq $row.Round -and $_.State -eq $row.State } | Select-Object -First 1
        $above = if ($plain -and $null -ne $plain.CardWatts -and $null -ne $row.CardWatts) { Format-Round ($row.CardWatts - $plain.CardWatts) 2 }
        $row | Add-Member -NotePropertyName CardWattsAbovePlain -NotePropertyValue $above -Force
    }
    @($Rows) | Export-Csv -LiteralPath "$Folder\runs.csv" -NoTypeInformation -Encoding utf8
    [ordered]@{ Outcome = $Outcome; Info = $Info; Runs = @($Rows) } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$Folder\runs.json" -Encoding utf8
    New-Summary $Rows $Info $Outcome | Set-Content -LiteralPath "$Folder\summary.md" -Encoding utf8
}

function Get-Info {
    $nexus = Get-AppxPackage -Name 'julienpiron.fr.NexusWpp'; $lively = Get-AppxPackage -Name '12030rocksdanister.LivelyWallpaper'
    if (-not $nexus -or $nexus.PackageFamilyName -ne $NexusFamily) { throw 'NexusWpp from the Store is not installed.' }
    if (-not $lively -or $lively.PackageFamilyName -ne $LivelyFamily) { throw 'Lively Wallpaper from the Store is not installed.' }
    if (-not (Test-Path -LiteralPath "$RainmeterFolder\Rainmeter.exe")) { throw "Rainmeter not found in $RainmeterFolder." }
    $windows = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $driver = (Get-CimInstance Win32_VideoController | Where-Object Name -EQ $Adapter.Name | Select-Object -First 1).DriverVersion
    [ordered]@{
        'NexusWpp' = "$($nexus.Version) (Store)"; 'Lively Wallpaper' = "$($lively.Version) (Store), example $LivelyExample"
        'Rainmeter' = "$((Get-Item -LiteralPath "$RainmeterFolder\Rainmeter.exe").VersionInfo.ProductVersion) (portable), illustro System and Network"
        'Windows' = "$($windows.DisplayVersion) build $($windows.CurrentBuild).$($windows.UBR)"
        'Processor' = "$((Get-CimInstance Win32_Processor | Select-Object -First 1).Name.Trim()), $([Environment]::ProcessorCount) logical processors"
        'Graphics' = "$($Adapter.Name), driver $driver"; 'Screen' = $ScreenMode
        'Power plan' = ((powercfg /getactivescheme) -replace '^.*\((.+)\)\s*$', '$1'); 'Card watts' = $(if ($WattsAvailable) { 'read from the driver' } else { 'not available' })
        'Protocol' = "$Rounds rounds, order rotated; $SettleSeconds s settling + $MeasureSeconds s visible, then $CoveredSettleSeconds s + $MeasureSeconds s covered; fresh start each time"
    }
}

# A process started by a Store application (the Claude app for instance) writes AppData and HKCU to a private copy, even
# without a package identity of its own: only a real write tells.
function Test-RedirectedAppData {
    $name = "NexusWpp-comparison-$PID.tmp"
    [IO.File]::WriteAllText("$env:LOCALAPPDATA\$name", '')
    try { [bool]@(Get-ChildItem -Path "$env:LOCALAPPDATA\Packages\*\LocalCache\Local\$name" -ErrorAction SilentlyContinue).Count }
    finally { [IO.File]::Delete("$env:LOCALAPPDATA\$name") }
}

# Returns the exit code.
function Invoke-Comparison([string]$Folder) {
    $rows = [Collections.Generic.List[object]]::new()
    $info = [ordered]@{}; $outcome = 'error'; $code = 1; $saved = $false
    try {
        if (-not $DryRun -and (Test-Path -LiteralPath $StatePath)) {
            Write-Log 'An earlier comparison did not put the desktop back: restoring first.'
            if (-not (Restore-Desktop $StatePath)) { throw 'The earlier state could not be restored.' }
        }
        $script:Adapter = Get-MainAdapter
        $script:WattsAvailable = [WallpaperBench.Native]::OpenCard($Adapter.Name)
        $script:ScreenMode = & $Desktop.ScreenMode
        $info = Get-Info
        $planned = ($Rounds * $Apps.Count * ($SettleSeconds + $CoveredSettleSeconds + 2 * $MeasureSeconds + 18) + $Apps.Count * ($TrialSeconds + 20)) / 60
        Write-Log ('Planned: {0:N0} minutes once started, stopped at {1} at the latest.' -f $planned, $LimitMinutes)
        if ($planned -gt $LimitMinutes) { throw "The plan ($([int]$planned) min) is longer than the limit ($LimitMinutes min)." }
        foreach ($name in 'Lively', 'Rainmeter') { if ((Get-Family @(& $Desktop.Samples) $Apps[$name].Roots).Count) { throw "$name is already running: close it first." } }
        if ($DryRun) {
            $history = @([pscustomobject]@{ At = Get-Date; Busy = & $Desktop.BusyTime; Sound = & $Desktop.Sound; Heavy = @{} })
            $why = Get-WaitReason $history
            Write-Log ('[dry run] No input for {0:N0} s; display on: {3}; would wait now: {1}. Gives up at {2:g}.' -f (& $Desktop.IdleSeconds), $(if ($why) { $why } else { 'no' }), (Get-GiveUpTime (Get-Date) $GiveUpAt), (& $Desktop.DisplayOn))
        } else {
            if (-not (Wait-UserAway)) { throw [ApplicationException]::new("the PC was used or busy, or its display off, until $GiveUpAt.") }
            $script:ScreenMode = & $Desktop.ScreenMode; $info.Screen = $ScreenMode
            Initialize-Lively
            Initialize-Rainmeter $RainmeterFolder
        }
        & $Desktop.StartWatch
        if (-not $DryRun -and (& $Desktop.IdleSeconds) -lt $IdleMinutes * 60) { throw [OperationCanceledException]::new('The user came back before the start.') }
        $script:Deadline = (& $Desktop.Now).AddMinutes($LimitMinutes); $script:Restoring = $false
        [void](Clear-Toast)
        $state = Save-State $StatePath; $saved = $true
        Write-Log "Started. State saved: $($state.Windows.Count) windows, NexusWpp running: $($state.NexusWppRunning)."
        foreach ($window in $state.Windows) { & $Desktop.MinimizeWindow $window }
        Stop-App 'NexusWpp'
        Wait-Bench $(if ($DryRun) { 0 } else { 3 })
        Invoke-Trials $Folder
        for ($round = 1; $round -le $Rounds; $round++) {
            $position = 0
            foreach ($app in Get-RoundOrder $round) {
                $position++
                Write-Log "Round $round/${Rounds}: $($Apps[$app].Label)."
                foreach ($row in Invoke-App $app $SettleSeconds $CoveredSettleSeconds $MeasureSeconds $MeasureSeconds (Join-Path $Folder "round$round-$app.png")) {
                    $row.Round = $round; $row.Position = $position
                    $rows.Add($row)
                    Add-Content -LiteralPath "$Folder\runs.jsonl" -Value ($row | ConvertTo-Json -Compress) -Encoding utf8
                    if (-not $row.Valid) { Write-Log "Invalid run ($app, $($row.State)): $($row.Invalid)." }
                }
            }
        }
        $marked = @($rows | Where-Object { $_.Invalid -match $ToastReason }).Count
        if ($marked) { Write-Log "$marked of $($rows.Count) runs marked invalid because of a notification." }
        $outcome = if ($DryRun) { 'dry run, nothing here is a result' } else { 'complete' }; $code = 0
    } catch [OperationCanceledException] {
        $outcome = "stopped: $($_.Exception.Message) Partial results."; $code = 2
    } catch [ApplicationException] {
        $outcome = "not started: $($_.Exception.Message)"; $code = 3
    } catch [TimeoutException] {
        $outcome = "stopped: $($_.Exception.Message) Partial results."; $code = 1
    } catch {
        $outcome = "error: $($_.Exception.Message)"; $code = 1
        Write-Log $_.ScriptStackTrace
    } finally {
        if ($saved) { if (-not (Restore-Desktop $StatePath)) { $code = 1; $outcome += ' The desktop was not fully restored: see journal.log.' } }
        & $Desktop.StopWatch
        & $Desktop.KeepAwake $false
        Write-Log "Outcome: $outcome"
        Save-Results $rows $info $outcome $Folder
        Write-Log "Results: $Folder"
    }
    $code
}

# Starts again after an interruption by the user, once everything is back (code 2). Each start has its own folder.
function Invoke-Night {
    $script:GiveUp = Get-GiveUpTime (& $Desktop.Now) $GiveUpAt   # once: an interruption must not move it to the next day
    $base = Join-Path $ResultsRoot ((& $Desktop.Now).ToString('yyyy-MM-dd-HHmmss') + $(if ($DryRun) { '-dry-run' }))
    for ($start = 1; $true; $start++) {
        $folder = if ($start -eq 1) { $base } else { "$base-start$start" }
        New-Item -ItemType Directory -Path $folder -Force | Out-Null
        $script:LogPath = Join-Path $folder 'journal.log'
        if ($DryRun) { $script:StatePath = Join-Path $folder 'restore-state.json' }
        $code = @(Invoke-Comparison $folder)[-1]
        if ($code -ne 2 -or $start -ge $MaxStarts) { break }
        Write-Log "Waiting for the next absence (start $($start + 1) of $MaxStarts)."
    }
    if ($code -eq 3 -and $start -gt 1) { 2 } else { $code }
}

# Dot-sourced by the tests: functions only.
if ($MyInvocation.InvocationName -eq '.') { return }

$mutex = [Threading.Mutex]::new($false, 'Local\NexusWppWallpaperComparison')
try { $alone = $mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $alone = $true }
if (-not $alone) { Write-Host 'A comparison is already running; any key press or mouse move stops it.'; exit 1 }

if (-not $DryRun -and (Test-RedirectedAppData)) {
    Write-Host 'Refused: started from inside a Store application, whose AppData and registry writes are redirected. Start it through WMI.'
    exit 1
}
if ($Restore) {
    if (-not (Test-Path -LiteralPath $StatePath)) { Write-Host 'Nothing to restore.'; exit 0 }
    $script:LogPath = Join-Path (Split-Path $StatePath) 'restore.log'
    exit $(if (Restore-Desktop $StatePath) { 0 } else { 1 })
}

if ($DryRun) {
    # Everything that would change the desktop, or photograph it while the user works, only says so.
    foreach ($name in 'StartWatch', 'StopWatch', 'MinimizeWindow', 'RestoreWindow', 'Focus', 'ShowCover', 'HideCover', 'PaintWallpaper', 'RemoveStartup', 'StartApp', 'AskToQuit', 'Kill', 'CloseToast', 'KeepAwake') {
        $Desktop[$name] = [scriptblock]::Create("Write-Log ('[dry run] $name ' + (`$args | ForEach-Object { if (`$_.Class) { `$_.Class } elseif (`$_.Name) { `$_.Name } else { `$_ } }))")
    }
    $Desktop.InputSeen = { $false }
    $Desktop.Capture = { param($Path) , [int[]]::new(16) }
    function Stop-App([string]$Name) { if ($Name -ne 'Fixed') { Write-Log "[dry run] Stop-App $Name" } }
}
$code = @(Invoke-Night)[-1]
$mutex.ReleaseMutex()
exit $code
