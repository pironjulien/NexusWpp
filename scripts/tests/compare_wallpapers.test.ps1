# Rehearses compare_wallpapers.ps1 with a fake desktop and a fake clock: nothing on the PC is touched.
#   pwsh -NoProfile -File scripts\tests\compare_wallpapers.test.ps1
$ErrorActionPreference = 'Stop'
$work = Join-Path ([IO.Path]::GetTempPath()) "compare-wallpapers-$PID"
New-Item -ItemType Directory -Path $work -Force | Out-Null
. (Join-Path $PSScriptRoot '..\compare_wallpapers.ps1') -Rounds 4 -StatePath "$work\state.json" -ResultsRoot $work
$script:failed = 0; $script:passed = 0
function Assert([string]$Name, [bool]$Condition, $Detail = '') {
    if ($Condition) { $script:passed++ } else { $script:failed++; Write-Host "FAILED: $Name $Detail" }
}
function New-Sample($ProcessId, $Parent, $Name, $Created, $Cpu = 0) {
    [WallpaperBench.ProcessSample]@{ Pid = $ProcessId; ParentPid = $Parent; Name = $Name; CreateTime = $Created; CpuTime = $Cpu; PrivateWorkingSet = 10MB; PrivateCommit = 20MB }
}

# ---- Pure functions
$family = Get-Family @((New-Sample 10 1 'nexuswpp.exe' 100), (New-Sample 11 10 'msedgewebview2.exe' 110), (New-Sample 12 11 'msedgewebview2.exe' 120),
    (New-Sample 13 10 'old.exe' 50), (New-Sample 14 2 'msedgewebview2.exe' 130)) 'nexuswpp.exe'
Assert 'family follows descendants, not reused parents' ((($family.Values.Pid | Sort-Object) -join ',') -eq '10,11,12')
Assert 'no root, no family' ((Get-Family @((New-Sample 1 0 'a' 1)) @()).Count -eq 0)

$luid = 'luid_0x00000000_0x0000aaaa'
$first = @{ Engines = @{ "pid_10_${luid}_phys_0_eng_0_engtype_3D" = 1e7 }; Memory = @{} }
$last = @{ Engines = @{ "pid_10_${luid}_phys_0_eng_0_engtype_3D" = 2e7; "pid_11_${luid}_phys_0_eng_0_engtype_3D" = 1e7; "pid_99_${luid}_phys_0_eng_0_engtype_3D" = 9e7
        'pid_10_luid_0x00000000_0x0000bbbb_phys_0_eng_1_engtype_Copy' = 5e6 }
    Memory = @{ "pid_10_${luid}_phys_0" = @(100, 5); "pid_99_${luid}_phys_0" = @(900, 5); 'pid_11_luid_0x00000000_0x0000bbbb_phys_0' = @(1, 7) } }
$use = Get-GpuUse $first $last 10 @{ 10 = $true; 11 = $true } $luid
Assert 'same engine summed over the family' ([Math]::Abs($use.Engine - 20) -lt 0.001 -and $use.EngineName -eq '3D') $use.Engine
Assert 'other adapter kept apart' ([Math]::Abs($use.OtherEngine - 5) -lt 0.001 -and $use.OtherShared -eq 8)
Assert 'graphics memory of the family only' ($use.Dedicated -eq 100 -and $use.Shared -eq 5)

Assert 'median' ((Get-Median 3, 1, 2) -eq 2 -and (Get-Median 1, 2, 3, 4) -eq 2.5 -and $null -eq (Get-Median @([double]::NaN)))
$a = [pscustomobject]@{ Minimum = 1; Maximum = 2 }; $b = [pscustomobject]@{ Minimum = 2; Maximum = 3 }; $c = [pscustomobject]@{ Minimum = 2.5; Maximum = 3 }
Assert 'overlapping ranges are equivalent' ((Get-Verdict $a $b) -eq 'equivalent')
Assert 'separate ranges' ((Get-Verdict $a $c) -eq 'NexusWpp lower' -and (Get-Verdict $c $a) -eq 'NexusWpp higher')
Assert 'gives up the next morning' ((Get-GiveUpTime ([datetime]'2026-12-25T23:00') '07:00') -eq [datetime]'2026-12-26T07:00')
Assert 'gives up the same morning' ((Get-GiveUpTime ([datetime]'2026-12-26T01:00') '07:00') -eq [datetime]'2026-12-26T07:00')
Assert 'each application starts a round once' (((1..4 | ForEach-Object { (Get-RoundOrder $_)[0] } | Sort-Object -Unique).Count) -eq 4 -and (Get-RoundOrder 3).Count -eq 4)

$journal = @('[2026-12-25 22:00:00] Runtime suspended: old.', '[2026-12-25 23:00:01] NexusWpp 1.1.12.0 (Store) starting on Windows 10.0.1 (x).',
    '[2026-12-25 23:02:00] Runtime suspended: desktop covered on all monitors by pwsh/x 1x1@0,0.')
$start = [datetime]'2026-12-25T23:00:01.500'
$fact = Get-JournalFact $journal $start '2026-12-25T23:01:00' '2026-12-25T23:01:50'
Assert 'journal: running without any line' ($fact.Started -and $fact.State -eq 'resumed' -and -not $fact.ChangedDuring)
$fact = Get-JournalFact $journal $start '2026-12-25T23:02:30' '2026-12-25T23:03:30'
Assert 'journal: suspended before the measurement' ($fact.State -eq 'suspended' -and -not $fact.ChangedDuring)
$fact = Get-JournalFact $journal $start '2026-12-25T23:01:30' '2026-12-25T23:02:30'
Assert 'journal: change during the measurement' $fact.ChangedDuring

$row = [pscustomobject]@{ Seconds = 60; Processes = 3; RestOfPcPercent = 2 }
$good = @{ PlannedSeconds = 60; ScreenMode = 'm'; ExpectedScreenMode = 'm'; HasWindow = $true; DrawnPercent = 5; MovingPercent = 1; CoverPercent = 100
    Journal = [pscustomobject]@{ Started = $true; State = 'resumed'; ChangedDuring = $false } }
Assert 'valid run' (@(Get-InvalidReason 'NexusWpp' 'visible' $row $good).Count -eq 0)
Assert 'covered but journal says resumed' (@(Get-InvalidReason 'NexusWpp' 'covered' $row $good).Count -eq 1)
foreach ($case in @{ Toast = $true }, @{ DrawnPercent = 0 }, @{ MovingPercent = 0 }, @{ HasWindow = $false }, @{ OtherWindows = @('x') }, @{ Strangers = @('Lively') }, @{ ScreenMode = 'n' }) {
    $bad = $good.Clone(); foreach ($key in $case.Keys) { $bad[$key] = $case[$key] }
    Assert "invalid: $($case.Keys)" (@(Get-InvalidReason 'NexusWpp' 'visible' $row $bad).Count -eq 1)
}

# 26/12/2026: the two real Rainmeter widgets change 0.23 % of a black desktop.
$small = $good.Clone(); $small.DrawnPercent = 0.23
Assert 'Rainmeter: two small widgets count as drawn' (@(Get-InvalidReason 'Rainmeter' 'visible' $row $small).Count -eq 0)
Assert 'a live wallpaper that small is not drawn' (@(Get-InvalidReason 'Lively' 'visible' $row $small).Count -eq 1)
$small.DrawnPercent = 0.05
Assert 'Rainmeter: nothing drawn' (@(Get-InvalidReason 'Rainmeter' 'visible' $row $small).Count -eq 1)

$behind = $good.Clone(); $behind.NotInFront = $true; $behind.Journal = [pscustomobject]@{ Started = $true; State = 'suspended'; ChangedDuring = $false }
Assert 'cover behind another window' (@(Get-InvalidReason 'NexusWpp' 'covered' $row $behind).Count -eq 1)

# ---- A real window on a hidden desktop, put back by a process that is not DPI-aware (at 100 % scaling this proves nothing)
Add-Type -TypeDefinition @'
using System; using System.Linq; using System.Runtime.InteropServices; using System.Threading;
public static class HiddenDesktop {
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateDesktop(string name, IntPtr a, IntPtr b, int flags, int access, IntPtr c);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out RECT rect);
    [DllImport("user32.dll")] static extern bool PeekMessage(byte[] message, IntPtr window, int a, int b, int remove);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(byte[] message);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClass(ref WNDCLASS c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr w, int m, IntPtr a, IntPtr b);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int command);
    delegate IntPtr Proc(IntPtr w, int m, IntPtr a, IntPtr b);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WNDCLASS { public int Style; public Proc Proc; public int A, B; public IntPtr Instance, Icon, Cursor, Brush; public string Menu, Name; }
    static readonly Proc Default = DefWindowProc;
    // A window of the class of notifications: how many are found while it is shown, of another process, hidden, closed.
    public static string FindToast(Type native, string process) {
        string result = "";
        IntPtr desktop = CreateDesktop("ToastTest" + Environment.ProcessId, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
        if (desktop == IntPtr.Zero) return "no hidden desktop";
        var thread = new Thread(() => {
            try {
                if (!SetThreadDesktop(desktop)) { result = "desktop not set"; return; }
                Func<string, int> count = name => ((Array)native.GetMethod("Toasts").Invoke(null, new object[] { name })).Length;
                var c = new WNDCLASS { Proc = Default, Name = "Windows.UI.Core.CoreWindow" };
                if (RegisterClass(ref c) == 0) { result = "class refused"; return; }
                result = "" + count(process);
                IntPtr window = CreateWindowEx(0, c.Name, "Nouvelle notification", 0x90000000, 100, 100, 400, 150, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                Pump(); result += "," + count(process) + "," + count("another");
                ShowWindow(window, 0); Pump(); result += "," + count(process);
                ShowWindow(window, 4); Pump(); result += "," + count(process);
                DestroyWindow(window); result += "," + count(process);
            } catch (Exception e) { result = e.ToString(); }
        });
        thread.Start(); thread.Join(); CloseDesktop(desktop);
        return result;
    }
    static void Pump() { var m = new byte[64]; for (int i = 0; i < 20; i++) { while (PeekMessage(m, IntPtr.Zero, 0, 0, 1)) DispatchMessage(m); Thread.Sleep(10); } }
    public static string RoundTrip(Type native, bool keepPlacement) {
        string result = "";
        IntPtr desktop = CreateDesktop("WallpaperTest" + Environment.ProcessId, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
        if (desktop == IntPtr.Zero) return "no hidden desktop";
        var thread = new Thread(() => {
            try {
                if (!SetThreadDesktop(desktop)) { result = "desktop not set"; return; }
                SetThreadDpiAwarenessContext(new IntPtr(-4));
                IntPtr window = CreateWindowEx(0, "Static", "test", 0x10CF0000, 200, 150, 1000, 600, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                Pump();
                object info = ((Array)native.GetMethod("Windows").Invoke(null, null)).Cast<object>().First(w => (long)w.GetType().GetField("Handle").GetValue(w) == window.ToInt64());
                Func<string, object> field = name => info.GetType().GetField(name).GetValue(info);
                native.GetMethod("Minimize").Invoke(null, new object[] { window.ToInt64() }); Pump();
                if (!IsIconic(window)) { result = "not minimized"; return; }
                SetThreadDpiAwarenessContext(new IntPtr(-1));
                native.GetMethod("Restore").Invoke(null, new object[] { window.ToInt64(), field("Pid"), field("Class"), keepPlacement ? field("Placement") : "" }); Pump();
                SetThreadDpiAwarenessContext(new IntPtr(-4));
                RECT r; GetWindowRect(window, out r);
                result = r.L + "," + r.T + " " + (r.R - r.L) + "x" + (r.B - r.T);
                DestroyWindow(window);
            } catch (Exception e) { result = e.ToString(); }
        });
        thread.Start(); thread.Join(); CloseDesktop(desktop);
        return result;
    }
}
'@
foreach ($keep in $true, $false) {
    $place = [HiddenDesktop]::RoundTrip([WallpaperBench.Native], $keep)
    Assert "window back at the same place (saved position: $keep)" ($place -eq '200,150 1000x600') $place
}

$found = [HiddenDesktop]::FindToast([WallpaperBench.Native], (Get-Process -Id $PID).ProcessName)
Assert 'notification found by class and process, only while shown' ($found -eq '0,1,0,0,1,0') $found
$display = [WallpaperBench.Native]::DisplayState()
Assert 'display state read' ($display -in 0, 1, 2) $display

# ---- Preparation of the rivals, in copies
if (Test-Path "$RainmeterFolder\Defaults") {
    Copy-Item "$RainmeterFolder\Defaults" "$work\rainmeter\Defaults" -Recurse
    Initialize-Rainmeter "$work\rainmeter"
    $network = Get-Content "$work\rainmeter\BenchSkins\illustro\Network\Network.ini" -Raw
    Assert 'Network skin without the public address' ($network -match 'measureNetIn\]' -and $network -match 'meterDownloadBar\]' -and $network -notmatch 'https://checkip|\[measureIP\]|\[meterIP')
    Assert 'System skin copied with its resources' ((Test-Path "$work\rainmeter\BenchSkins\illustro\System\System.ini") -and (Test-Path "$work\rainmeter\BenchSkins\illustro\@Resources\Background.png"))
}
if (Get-AppxPackage -Name '12030rocksdanister.LivelyWallpaper') {
    $realData = $env:LOCALAPPDATA
    try {
        $env:LOCALAPPDATA = "$work\appdata"
        Initialize-Lively; Initialize-Lively
        $data = "$work\appdata\Packages\$LivelyFamily\LocalCache\Local\Lively Wallpaper"
        $settings = Get-Content "$data\Settings.json" -Raw | ConvertFrom-Json
        Assert 'Lively settings' (-not $settings.IsFirstRun -and -not $settings.Startup -and $null -ne $settings.Startup)
        $example = Get-Content "$data\Library\wallpapers\$LivelyExample\LivelyInfo.json" -Raw | ConvertFrom-Json
        Assert 'Lively example is system-stats' ($example.Contact -like '*system-stats-wallpaper' -and (Test-Path "$data\Library\wallpapers\$LivelyExample\js\chart.js"))
    } finally { $env:LOCALAPPDATA = $realData }
}

# ---- Complete runs on a fake desktop
function Get-Info { [ordered]@{ Test = 'fake' } }
function Get-MainAdapter { [pscustomobject]@{ Name = 'fake'; Luid = $luid; Memory = 1 } }
function Initialize-Lively { }
function Initialize-Rainmeter { }
function Reset-World {
    $script:World = @{ Now = [datetime]'2026-12-25T23:00:00'; Idle = 5000.0; Running = @{ 'nexuswpp.exe' = 900 }; Next = 1000; Cover = $false; Watch = $false
        InputAt = $null; Hidden = @{}; Focus = 0; Wallpaper = 'C:\user.png'; Startup = @([pscustomobject]@{ Kind = 'Run'; Name = 'OneDrive'; Value = 'x' })
        Journal = [Collections.Generic.List[string]]::new(); Events = [Collections.Generic.List[string]]::new(); NotShown = ''; Stuck = ''; Frame = 1; Awake = $false; Sound = 0
        DisplayOffAt = $null; DisplayOnAt = $null; WokenWhileOff = $false; Toasts = @(); Closed = 0; CloseFails = $false }
    $script:GiveUp = Get-GiveUpTime $World.Now $GiveUpAt
    $script:LogPath = $null; $script:Deadline = $null; $script:Reference = $null; $script:Restoring = $false
    Get-ChildItem $work -Filter 'state*' | ForEach-Object { [IO.File]::Delete($_.FullName) }
    $script:Folder = Join-Path $work "run-$(New-Guid)"; New-Item -ItemType Directory $script:Folder | Out-Null
}
function Add-Journal($Text) { $World.Journal.Add("[$($World.Now.ToString('yyyy-MM-dd HH:mm:ss'))] $Text") }
$roots = @{ NexusWpp = 'nexuswpp.exe'; Lively = 'Lively.exe'; Rainmeter = 'Rainmeter.exe' }
$fake = @{
    Now = { $World.Now }
    Sleep = { param($Milliseconds) $World.Now = $World.Now.AddMilliseconds($Milliseconds); $World.Idle += $Milliseconds / 1000 }
    IdleSeconds = { $World.Idle }; OnUserDesktop = { $true }; Sound = { $World.Sound }
    StartWatch = { $World.Watch = $true }; StopWatch = { $World.Watch = $false }
    InputSeen = { $seen = $World.InputAt -and $World.Now -ge $World.InputAt; if ($seen) { $World.Cover = $false }; [bool]$seen }
    KeepAwake = { param($On, $Display) $World.Awake = $On; if ($Display -and -not (& $fake.DisplayOn)) { $World.WokenWhileOff = $true } }
    DisplayOn = { -not ($World.DisplayOffAt -and $World.Now -ge $World.DisplayOffAt -and -not ($World.DisplayOnAt -and $World.Now -ge $World.DisplayOnAt)) }
    # Each notification: when it comes, when it leaves by itself (never when the pointer rests on it).
    Toasts = { foreach ($toast in $World.Toasts) { if ($World.Now -ge $toast.From -and $World.Now -lt $toast.To) { [WallpaperBench.WindowInfo]@{ Pid = 77; PixelsOnScreen = 94000 } } } }
    CloseToast = { if ($World.CloseFails) { throw 'refused' }; $World.Closed++; $open = $World.Toasts | Where-Object { $World.Now -ge $_.From -and $World.Now -lt $_.To } | Select-Object -First 1; $open.To = $World.Now }
    Samples = { foreach ($name in $World.Running.Keys) { New-Sample $World.Running[$name] 1 $name 1 ([long](($World.Now - [datetime]'2026-12-25').TotalSeconds * 1e6)) } }
    BusyTime = { ($World.Now - [datetime]'2026-12-25').TotalSeconds * 1e6 }
    Watts = { 5.0 + $World.Running.Count }; Gpu = { @{ Engines = @{}; Memory = @{} } }; ScreenMode = { 'fake' }
    Windows = { foreach ($id in 1, 2) { [WallpaperBench.WindowInfo]@{ Handle = $id; Pid = 5; Class = 'App'; Width = 900; Height = 900; PixelsOnScreen = 810000; Minimized = [bool]$World.Hidden[$id]; Placement = 'AA==' } } }
    DesktopChildren = { foreach ($name in $World.Running.Keys) { if ($name -ne $World.NotShown) { [WallpaperBench.WindowInfo]@{ Pid = $World.Running[$name]; PixelsOnScreen = 9999 } } } }
    MinimizeWindow = { param($Window) $World.Hidden[[int]$Window.Handle] = $true }
    RestoreWindow = { param($Window) $World.Hidden[[int]$Window.Handle] = $false; $World.Events.Add("window $($Window.Handle)"); $true }
    Foreground = { 2 }; Focus = { param($Handle) $World.Focus = $Handle }
    ShowCover = { $World.Cover = $true; if ($World.Running['nexuswpp.exe']) { Add-Journal 'Runtime suspended: test.' } }
    CoverInFront = { $World.Cover }
    HideCover = { if ($World.Cover -and $World.Running['nexuswpp.exe']) { Add-Journal 'Runtime resumed: test.' }; $World.Cover = $false }
    Capture = { param($Path)
        $pixels = [int[]]::new(1000)
        if ($World.Cover) { [array]::Fill($pixels, 0x1C1E23); if (@(& $fake.Toasts).Count) { for ($i = 0; $i -lt 25; $i++) { $pixels[$i] = 7 } } }
        elseif ($World.Running.Count) { $World.Frame++; for ($i = 0; $i -lt 100; $i++) { $pixels[$i] = $World.Frame } }
        , $pixels }
    Wallpaper = { $World.Wallpaper }; PaintWallpaper = { param($Path, $Save) if ($Save) { $World.Wallpaper = $Path } }
    Journal = { $World.Journal }
    StartupEntries = { $World.Startup }
    RemoveStartup = { param($Entry) $World.Startup = @($World.Startup | Where-Object Name -NE $Entry.Name) }
    StartApp = { param($Name) $World.Running[$roots[$Name]] = $World.Next++; $World.Events.Add("start $Name"); if ($Name -eq 'NexusWpp') { Add-Journal 'NexusWpp 1 (Store) starting on Windows 10.' } }
    AskToQuit = { param($Name) if ($World.Stuck -ne $Name) { $World.Running.Remove($roots[$Name]) } }
    Kill = { param($Sample) if ($roots[$World.Stuck] -ne $Sample.Name) { $World.Running.Remove($Sample.Name) } }
}
foreach ($key in $fake.Keys) { $Desktop[$key] = $fake[$key] }
Assert 'every desktop action is faked' (@($Desktop.Keys | Where-Object { -not $fake.ContainsKey($_) }).Count -eq 0)
function Assert-DesktopBack([string]$Case) {
    Assert "${Case}: windows back" (-not $World.Hidden[1] -and -not $World.Hidden[2] -and $World.Focus -eq 2)
    Assert "${Case}: only NexusWpp running" (($World.Running.Keys -join ',') -eq 'nexuswpp.exe') ($World.Running.Keys -join ',')
    Assert "${Case}: cover, wallpaper, sleep" (-not $World.Cover -and $World.Wallpaper -eq 'C:\user.png' -and -not $World.Awake -and -not $World.Watch)
    Assert "${Case}: state file closed" (-not (Test-Path $StatePath))
}

Reset-World
$code = @(Invoke-Comparison $Folder)[-1]
$runs = @(Import-Csv "$Folder\runs.csv")
Assert 'complete: finished' ($code -eq 0) $code
Assert 'complete: 32 valid runs' ($runs.Count -eq 32 -and @($runs | Where-Object Valid -NE 'True').Count -eq 0) (($runs.Invalid | Select-Object -Unique) -join ' / ')
Assert 'complete: CPU, 10 % of a core' (@($runs | Where-Object { $_.App -ne 'Fixed' -and [Math]::Abs([double]$_.CpuPercentOfOneCore - 10) -gt 0.01 }).Count -eq 0) $runs[2].CpuPercentOfOneCore
Assert 'complete: watts above the plain wallpaper' (@($runs | Where-Object { $_.App -eq 'Lively' -and $_.CardWattsAbovePlain -ne '1' }).Count -eq 0)
Assert 'complete: summary' ((Get-Content "$Folder\summary.md" -Raw) -match 'Other graphics adapter, memory' -and (Get-Content "$Folder\summary.md" -Raw) -match 'equivalent' -and (Get-Content "$Folder\runs.json" -Raw | ConvertFrom-Json).Runs.Count -eq 32)
Assert 'complete: under 80 minutes' (($World.Now - [datetime]'2026-12-25T23:00:00').TotalMinutes -lt 80) ($World.Now)
Assert-DesktopBack 'complete'

# Notifications. Times count from the start of the script; the trials begin after two minutes of calm.
function Add-Toast([double]$Seconds, [double]$Lasts = 1e6) { $from = $World.Now.AddSeconds($Seconds); $World.Toasts += [pscustomobject]@{ From = $from; To = $from.AddSeconds($Lasts) } }
function Read-Log { Get-Content -LiteralPath $script:LogPath -Raw }
function Start-Fake { $script:LogPath = Join-Path $Folder 'journal.log'; @(Invoke-Comparison $Folder)[-1] }

Reset-World; Add-Toast 60; Add-Toast 90
$code = Start-Fake; $runs = @(Import-Csv "$Folder\runs.csv")
Assert 'notifications that stay before the trials: closed one after another, nothing marked' ($code -eq 0 -and $World.Closed -eq 2 -and $runs.Count -eq 32 -and @($runs | Where-Object Valid -NE 'True').Count -eq 0) "$code $($World.Closed)"
Assert-DesktopBack 'notifications before the trials'

Reset-World; Add-Toast 118 6
$code = Start-Fake
Assert 'notification that leaves by itself: not closed' ($code -eq 0 -and $World.Closed -eq 0 -and (Read-Log) -match 'waiting for it to leave' -and (Read-Log) -notmatch 'Notification closed') $code

# Second 138: inside the first trial, once its scene is being measured.
Reset-World; Add-Toast 138
$code = Start-Fake
Assert 'notification during a trial: tried again, then complete' ($code -eq 0 -and (Read-Log) -match 'trying again' -and @(Import-Csv "$Folder\runs.csv").Count -eq 32) $code

# One in the middle of a measurement, leaving before its end: neither the first nor the last look would see it.
Reset-World; $World.ToastInRun = $true
$measure = $Desktop.Watts
$Desktop.Watts = { if ($World.ToastInRun -and $script:LogPath -and (Read-Log) -match 'Round 2/' ) { $World.ToastInRun = $false; Add-Toast 20 5 }; & $measure }
$code = Start-Fake; $runs = @(Import-Csv "$Folder\runs.csv"); $marked = @($runs | Where-Object Valid -NE 'True')
Assert 'notification during a run: that run only is marked' ($code -eq 0 -and $marked.Count -eq 1 -and $marked[0].Round -eq '2' -and $marked[0].Invalid -eq 'notification on screen' -and (Read-Log) -match '1 of 32 runs marked') (($marked | ForEach-Object { "$($_.Round) $($_.App) $($_.Invalid)" }) -join ' / ')
$Desktop.Watts = $fake.Watts

Reset-World; Add-Toast 60; $World.CloseFails = $true
$code = Start-Fake
Assert 'notification that cannot be closed: stops at the trial, says why' ($code -eq 1 -and (Read-Log) -match 'Trial failed for Plain Windows wallpaper: .*notification on screen' -and (Read-Log) -match 'not closed: refused') $code
Assert-DesktopBack 'notification that cannot be closed'

# Display: never woken, waited for.
Reset-World; $World.DisplayOffAt = $World.Now; $World.DisplayOnAt = $World.Now.AddHours(2)
$code = Start-Fake
Assert 'display off: waits, says so, starts once it is on' ($code -eq 0 -and (Read-Log) -match 'Waiting: display off' -and $World.Now -gt [datetime]'2026-12-26T01:50:00') "$code $($World.Now)"
Assert 'display off: never asked to light' (-not $World.WokenWhileOff)
Assert-DesktopBack 'display off'
Reset-World; $World.DisplayOffAt = $World.Now
$code = Start-Fake
Assert 'display off until the limit: nothing touched' ($code -eq 3 -and -not $World.Events.Count -and -not $World.WokenWhileOff -and -not (Test-Path $StatePath)) $code
Reset-World; $ResultsRoot = $Folder; $World.DisplayOffAt = $World.Now.AddMinutes(10); $World.DisplayOnAt = $World.Now.AddMinutes(40)
$code = @(Invoke-Night)[-1]; $folders = @(Get-ChildItem $Folder -Directory | Sort-Object Name)
Assert 'display off during the comparison: put back, then a new start once it is on' ($code -eq 0 -and $folders.Count -eq 2 -and -not $World.WokenWhileOff -and (Get-Content "$($folders[0].FullName)\summary.md" -Raw) -match 'display went off' -and @(Import-Csv "$($folders[1].FullName)\runs.csv").Count -eq 32) "$code $($folders.Count)"
Assert-DesktopBack 'display off during the comparison'

# The user comes back at any moment: settling, covered, start of a rival, trial.
foreach ($minutes in 2.05, 2.6, 3.3, 4.2, 6, 11, 17.5, 30) {
    Reset-World
    $World.InputAt = $World.Now.AddMinutes($minutes)
    $code = @(Invoke-Comparison $Folder)[-1]
    Assert "input after $minutes min: code 2" ($code -eq 2) $code
    Assert "input after $minutes min: everything back within 10 s" (($World.Now - $World.InputAt).TotalSeconds -lt 10 -and $World.Events.IndexOf('window 2') -ge 0)
    Assert "input after $minutes min: back window first" ($World.Events.IndexOf('window 2') -lt $World.Events.IndexOf('window 1'))
    Assert-DesktopBack "input after $minutes min"
}

Reset-World; $World.NotShown = 'Lively.exe'
$code = @(Invoke-Comparison $Folder)[-1]
Assert 'rival not drawn: stops at the trial' ($code -eq 1 -and (Get-Content "$Folder\summary.md" -Raw) -match 'Trial failed for Lively.*no window') $code
Assert-DesktopBack 'rival not drawn'

Reset-World; $World.Stuck = 'Rainmeter'
$code = @(Invoke-Comparison $Folder)[-1]
Assert 'rival cannot be closed: message and state kept' ($code -eq 1 -and (Get-Content "$Folder\summary.md" -Raw) -match 'could not be closed' -and (Test-Path $StatePath))
Assert 'rival cannot be closed: the rest is back' (-not $World.Hidden[1] -and $World.Running['nexuswpp.exe'])
# -Restore after a crash: the same state file, from another process.
$World.Stuck = ''; $World.Hidden = @{ 1 = $true; 2 = $true }; $World.Running.Remove('nexuswpp.exe'); $World.Wallpaper = 'C:\other.png'
$World.Startup += [pscustomobject]@{ Kind = 'Run'; Name = 'Lively'; Value = 'C:\Lively.exe' }, [pscustomobject]@{ Kind = 'Run'; Name = 'NewByUser'; Value = 'y' }
Assert 'restore: succeeds' (Restore-Desktop $StatePath)
Assert-DesktopBack 'restore'
Assert 'restore: only the rival autostart is removed' ((($World.Startup.Name | Sort-Object) -join ',') -eq 'NewByUser,OneDrive')

# One window that cannot come back does not keep the others down.
Reset-World
$Desktop.RestoreWindow = { param($Window) if ($Window.Handle -eq 2) { throw 'refused' }; & $fake.RestoreWindow $Window }
$code = @(Invoke-Comparison $Folder)[-1]
Assert 'window failing: the others are back, state kept' ($code -eq 1 -and $World.Hidden[2] -and -not $World.Hidden[1] -and $World.Focus -eq 2 -and (Test-Path $StatePath)) $code
$Desktop.RestoreWindow = $fake.RestoreWindow

# Interrupted, then away again: a new start from the beginning, in its own folder.
$Desktop.InputSeen = { $seen = & $fake.InputSeen; if ($seen) { $World.Idle = 0 }; $seen }
$Desktop.StartWatch = { $World.Watch = $true; $World.InputAt = if ($World.Inputs.Count) { $World.Now.AddMinutes($World.Inputs.Dequeue()) } }
Reset-World; $ResultsRoot = $Folder; $World.Inputs = [Collections.Generic.Queue[double]]@(6.0)
$code = @(Invoke-Night)[-1]
$folders = @(Get-ChildItem $Folder -Directory | Sort-Object Name)
Assert 'interrupted once: the second start finishes' ($code -eq 0 -and $folders.Count -eq 2 -and @(Import-Csv "$($folders[1].FullName)\runs.csv").Count -eq 32) "$code, $($folders.Count)"
Assert-DesktopBack 'interrupted once'
Reset-World; $ResultsRoot = $Folder; $World.Inputs = [Collections.Generic.Queue[double]]@(6.0, 6.0, 6.0, 6.0)
$code = @(Invoke-Night)[-1]
Assert 'always interrupted: three starts at most' ($code -eq 2 -and @(Get-ChildItem $Folder -Directory).Count -eq 3) $code
Assert-DesktopBack 'always interrupted'
Reset-World; $ResultsRoot = $Folder; $World.Now = [datetime]'2026-12-26T06:50:00'; $World.Inputs = [Collections.Generic.Queue[double]]@(15.0)
$code = @(Invoke-Night)[-1]
Assert 'interrupted after 07:00: no new start' ($code -eq 2 -and $World.Now -lt [datetime]'2026-12-26T07:15:00') "$code $($World.Now)"
Assert-DesktopBack 'interrupted after 07:00'
$Desktop.InputSeen = $fake.InputSeen; $Desktop.StartWatch = $fake.StartWatch

Reset-World; $World.Idle = 0
$Desktop.Sleep = { param($Milliseconds) $World.Now = $World.Now.AddMilliseconds($Milliseconds) }
$code = @(Invoke-Comparison $Folder)[-1]
Assert 'user never away: gives up at 07:00, nothing touched' ($code -eq 3 -and $World.Now -lt [datetime]'2026-12-26T07:00:10' -and -not $World.Events.Count -and -not (Test-Path $StatePath)) $code
Reset-World; $World.Sound = 0.2
$code = @(Invoke-Comparison $Folder)[-1]
Assert 'film playing without input: never starts' ($code -eq 3 -and -not $World.Events.Count)
$Desktop.Sleep = $fake.Sleep

Reset-World
$Desktop.Gpu = { $World.Now = $World.Now.AddSeconds(20); @{ Engines = @{}; Memory = @{} } }
$LimitMinutes = 76
$code = @(Invoke-Comparison $Folder)[-1]
Assert 'time limit: stops and restores' ($code -eq 1 -and (Get-Content "$Folder\summary.md" -Raw) -match 'Time limit') $code
Assert-DesktopBack 'time limit'

Add-Type -AssemblyName Microsoft.VisualBasic
[Microsoft.VisualBasic.FileIO.FileSystem]::DeleteDirectory($work, 'OnlyErrorDialogs', 'SendToRecycleBin')
Write-Host "$passed checks passed, $failed failed."
exit [int]($failed -gt 0)
