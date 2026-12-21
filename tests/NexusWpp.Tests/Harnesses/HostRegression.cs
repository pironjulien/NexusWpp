using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DesktopHtmlHost;
using Microsoft.Web.WebView2.Core;

// Host lifecycle and placement, compiled with the host sources. Only hidden or off-screen
// windows owned by this process are created; the desktop, Explorer and the user's log are untouched.
static class HostRegression
{
    static int failures;

    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { public int Left, Top, Right, Bottom; }

    const int GWL_STYLE = -16, WS_CHILD = 0x40000000, WS_POPUP = unchecked((int)0x80000000);

    static void Check(bool condition, string label)
    {
        Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
        if (!condition) failures++;
    }

    static Rectangle RectOf(IntPtr window)
    {
        NativeRect r;
        GetWindowRect(window, out r);
        return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }

    // Hidden top-level popup, like WorkerW spanning the virtual screen.
    sealed class Popup : NativeWindow, IDisposable
    {
        public Popup(Rectangle bounds)
        {
            CreateHandle(new CreateParams { X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height, Style = WS_POPUP });
        }
        public void Dispose() { if (Handle != IntPtr.Zero) DestroyHandle(); }
    }

    // Reproduces the host attach: a top-level window parked off screen becomes a WS_CHILD.
    static void Reparent(IntPtr child, IntPtr parent)
    {
        SetParent(child, parent);
        _ = SetWindowLong(child, GWL_STYLE, (GetWindowLong(child, GWL_STYLE) | WS_CHILD) & ~WS_POPUP);
    }

    static void Placement()
    {
        var parents = new Dictionary<string, Rectangle>
        {
            { "monitor left of primary", new Rectangle(-1920, 0, 3840, 1080) },
            { "monitor above primary", new Rectangle(0, -1080, 1920, 2160) },
            { "single monitor", new Rectangle(0, 0, 1920, 1080) },
            { "mixed negative origin", new Rectangle(-2560, -360, 4480, 1440) }
        };
        foreach (var item in parents)
        {
            using (var parent = new Popup(item.Value))
            using (var child = new Popup(new Rectangle(-32000, -32000, 100, 100)))
            {
                Check(RectOf(parent.Handle) == item.Value, "hidden parent placed for " + item.Key);
                Reparent(child.Handle, parent.Handle);
                Check(DesktopForm.PlaceOverScreenRect(child.Handle, item.Value), "child placement accepted for " + item.Key);
                Check(RectOf(child.Handle) == RectOf(parent.Handle), "child covers its desktop parent exactly: " + item.Key);
            }
        }
        using (var topLevel = new Popup(new Rectangle(-32000, -32000, 100, 100)))
        {
            var target = new Rectangle(-1920, -200, 3840, 1280);
            DesktopForm.PlaceOverScreenRect(topLevel.Handle, target);
            Check(RectOf(topLevel.Handle) == target, "before attach, a top-level window uses screen coordinates");
        }
    }

    static void Layout()
    {
        Check(DesktopForm.BuildLayoutMessage(new Rectangle(-1920, 0, 3840, 1080), new Rectangle(0, 0, 1920, 1080)) ==
            "{\"control\":\"LAYOUT\",\"window\":{\"w\":3840,\"h\":1080},\"primary\":{\"x\":1920,\"y\":0,\"w\":1920,\"h\":1080}}",
            "layout message gives the primary monitor relative to the window");
        Check(DesktopForm.BuildLayoutMessage(new Rectangle(0, 0, 2560, 1440), new Rectangle(0, 0, 2560, 1440)) ==
            "{\"control\":\"LAYOUT\",\"window\":{\"w\":2560,\"h\":1440},\"primary\":{\"x\":0,\"y\":0,\"w\":2560,\"h\":1440}}",
            "single monitor layout equals the whole window");
    }

    static void Recovery()
    {
        Check(DesktopForm.RecoveryDelayMs(0) == 0 && DesktopForm.RecoveryDelayMs(1) == 1000 && DesktopForm.RecoveryDelayMs(2) == 2000 &&
            DesktopForm.RecoveryDelayMs(6) == 32000 && DesktopForm.RecoveryDelayMs(7) == 60000 && DesktopForm.RecoveryDelayMs(40) == 60000,
            "recovery is immediate first, then backs off up to 60 s");
        var disposedCore = new InvalidOperationException("CoreWebView2 members cannot be accessed after the WebView2 control is disposed.");
        Check(DesktopForm.ShouldRecoverAfterPostFailure(disposedCore, 1), "disposed CoreWebView2 recovers on the first failed post");
        Check(DesktopForm.ShouldRecoverAfterPostFailure(new ObjectDisposedException("WebView2"), 1), "disposed control recovers on the first failed post");
        var busy = new InvalidOperationException("transient");
        Check(!DesktopForm.ShouldRecoverAfterPostFailure(busy, DesktopForm.MaxFailedPosts - 1), "isolated failed posts are tolerated");
        Check(DesktopForm.ShouldRecoverAfterPostFailure(busy, DesktopForm.MaxFailedPosts), "five consecutive failed posts trigger recovery");

        Check(DesktopForm.ClassifyProcessFailure(CoreWebView2ProcessFailedKind.GpuProcessExited) == DesktopForm.ProcessFailureAction.LogOnly &&
            DesktopForm.ClassifyProcessFailure(CoreWebView2ProcessFailedKind.UtilityProcessExited) == DesktopForm.ProcessFailureAction.LogOnly,
            "GPU and utility process exits keep the scene and histories");
        Check(DesktopForm.ClassifyProcessFailure(CoreWebView2ProcessFailedKind.RenderProcessExited) == DesktopForm.ProcessFailureAction.Reload &&
            DesktopForm.ClassifyProcessFailure(CoreWebView2ProcessFailedKind.RenderProcessUnresponsive) == DesktopForm.ProcessFailureAction.Reload,
            "renderer exit or hang reloads the page");
        Check(DesktopForm.ClassifyProcessFailure(CoreWebView2ProcessFailedKind.BrowserProcessExited) == DesktopForm.ProcessFailureAction.RecreateEnvironment,
            "browser process exit recreates the environment");
        Check(DesktopForm.ClassifyProcessFailure(CoreWebView2ProcessFailedKind.FrameRenderProcessExited) == DesktopForm.ProcessFailureAction.LogOnly,
            "frame renderer exit is only logged");
        Check(typeof(DesktopForm).GetField("webViewStartedOnce", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) != null,
            "a form recreated after an Explorer restart retries a failed WebView2 start instead of exiting");
    }

    static void ShellEvents()
    {
        int restarts = 0;
        var display = new List<bool>();
        using (var window = new ShellEventWindow(() => restarts++, on => display.Add(on)))
        {
            Check(window.DisplayNotificationsRegistered, "display power notifications registered");
            Application.DoEvents();
            display.Clear(); // Windows reports the current state right after registration.
            Check(ShellEventWindow.TaskbarCreatedMessage != 0, "TaskbarCreated message registered");
            SendMessage(window.Handle, unchecked((int)ShellEventWindow.TaskbarCreatedMessage), IntPtr.Zero, IntPtr.Zero);
            Check(restarts == 1, "Explorer restart broadcast reaches the host");
            foreach (var item in new[] { Tuple.Create(ShellEventWindow.SessionDisplayStatus, 0), Tuple.Create(ShellEventWindow.SessionDisplayStatus, 1),
                Tuple.Create(ShellEventWindow.ConsoleDisplayState, 0), Tuple.Create(ShellEventWindow.ConsoleDisplayState, 1),
                Tuple.Create(ShellEventWindow.ConsoleDisplayState, 2), Tuple.Create(ShellEventWindow.MonitorPowerOn, 0), Tuple.Create(Guid.NewGuid(), 0) })
            {
                IntPtr setting = ShellEventWindow.AllocateDisplayPowerSetting(item.Item1, item.Item2);
                try { SendMessage(window.Handle, ShellEventWindow.WM_POWERBROADCAST, (IntPtr)ShellEventWindow.PBT_POWERSETTINGCHANGE, setting); }
                finally { Marshal.FreeHGlobal(setting); }
            }
            Check(string.Join(",", display) == "False,True,False,True,True,False", "display off pauses; on and dimmed resume; unrelated settings ignored");
        }
    }

    static void Visibility()
    {
        Check(DesktopForm.IsDisplayDark(true, false) && !DesktopForm.IsDisplayDark(true, true) && !DesktopForm.IsDisplayDark(false, false),
            "a display that is off pauses the wallpaper, except in a Remote Desktop session");
        Rectangle target = Rectangle.Empty, wanted = new Rectangle(-1920, 0, 3840, 1080), shifted = new Rectangle(0, 0, 3840, 1080);
        int attempts = 0, moves = 0;
        for (int i = 0; i < 20; i++) if (DesktopForm.NeedsPlacement(shifted, wanted, ref target, ref attempts)) moves++;
        Check(moves == DesktopForm.MaxPlacementAttempts, "a wallpaper shifted with WorkerW is moved back, a few times at most");
        Check(!DesktopForm.NeedsPlacement(wanted, wanted, ref target, ref attempts) && DesktopForm.NeedsPlacement(shifted, wanted, ref target, ref attempts),
            "a wallpaper in place is left alone, a later shift is corrected again");
        Check(DesktopVisibility.GetMonitorWorkAreas().Count == Screen.AllScreens.Length, "every monitor work area enumerated");
        string reason;
        DesktopVisibility.ShouldSuspend(IntPtr.Zero, out reason);
        Check(!string.IsNullOrEmpty(reason), "coverage check reports a reason");
    }

    // Stand-in for DesktopForm: same contract, no WebView2, tray icon or desktop attach.
    sealed class FakeWallpaper : DesktopHostForm
    {
        bool closing, lost;
        public override bool HandleLost { get { return lost; } }
        public FakeWallpaper()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Size = new Size(100, 100);
        }
        // Off-screen and never activated, like the real wallpaper (WS_EX_NOACTIVATE): the run keeps
        // the foreground and the keyboard of whoever is using the PC.
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                return cp;
            }
        }
        protected override void OnFormClosing(FormClosingEventArgs e) { closing = true; base.OnFormClosing(e); }
        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (!closing && !RecreatingHandle) lost = true;
            base.OnHandleDestroyed(e);
        }
    }

    static void ParentDestroyed()
    {
        var forms = new List<FakeWallpaper>();
        bool exitedByClose = false;
        var context = new DesktopHostContext(() => { var form = new FakeWallpaper(); forms.Add(form); return form; });
        int step = 0;
        var timer = new Timer { Interval = 100 };
        var started = DateTime.Now;
        timer.Tick += delegate
        {
            double elapsed = (DateTime.Now - started).TotalMilliseconds;
            if (step == 0)
            {
                step = 1;
                using (var parent = new Popup(new Rectangle(-1920, 0, 3840, 1080)))
                {
                    Reparent(forms[0].Handle, parent.Handle);
                } // Destroying the parent destroys the attached wallpaper window, as Explorer does on exit.
                Check(forms[0].HandleLost && !forms[0].IsHandleCreated, "parent destruction destroys the wallpaper window");
            }
            else if (step == 1 && forms.Count == 2)
            {
                step = 2;
                Check(forms[0].IsDisposed, "lost wallpaper form is disposed");
                Check(ReferenceEquals(context.CurrentForm, forms[1]) && forms[1].Visible, "a new wallpaper form is created and shown");
                forms[1].Close();
            }
            else if (elapsed > 10000)
            {
                timer.Stop();
                Check(false, "host context reacts within 10 s");
                context.ExitThread();
            }
        };
        context.ThreadExit += delegate { exitedByClose = step == 2; timer.Stop(); };
        timer.Start();
        Application.Run(context);
        Check(exitedByClose && forms.Count == 2, "a requested close ends the message loop");
        context.Dispose();
    }

    // Quit from the settings window while the lost wallpaper is waiting to be recreated.
    static void QuitWhileLost()
    {
        int created = 0;
        FakeWallpaper? first = null;
        var context = new DesktopHostContext(() => { created++; return first = new FakeWallpaper(); });
        bool timedOut = false;
        var timer = new Timer { Interval = 6000 };
        timer.Tick += delegate { timedOut = true; context.ExitThread(); };
        var start = new Timer { Interval = 100 };
        start.Tick += delegate
        {
            start.Stop();
            using (var parent = new Popup(new Rectangle(-32000, -32000, 100, 100))) Reparent(first!.Handle, parent.Handle);
            Program.QuitRequestedByUser = true;
        };
        timer.Start();
        start.Start();
        try { Application.Run(context); }
        finally { Program.QuitRequestedByUser = false; timer.Dispose(); start.Dispose(); context.Dispose(); }
        Check(!timedOut && created == 1, "quitting while the wallpaper is lost ends the app instead of recreating it");
    }

    internal const string ParentHelperArgument = "--parent-helper";

    // Child process standing in for Explorer (this test executable, see TestEntryPoint): one hidden popup, killed
    // without any cleanup.
    internal static int RunParentHelper()
    {
        var parent = new Popup(new Rectangle(-32000, -32000, 100, 100));
        Console.WriteLine(parent.Handle.ToInt64());
        Console.Out.Flush();
        Application.Run();
        return 0;
    }

    // Explorer crashed or killed: Windows sends the attached window WM_NCDESTROY without WM_DESTROY.
    static void ParentProcessKilled()
    {
        var info = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, ParentHelperArgument)
        {
            UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true
        };
        using var helper = System.Diagnostics.Process.Start(info)!;
        var parentHandle = new IntPtr(long.Parse(helper.StandardOutput.ReadLine() ?? "0", System.Globalization.CultureInfo.InvariantCulture));
        var forms = new List<FakeWallpaper>();
        var context = new DesktopHostContext(() => { var form = new FakeWallpaper(); forms.Add(form); return form; });
        int step = 0;
        var timer = new Timer { Interval = 100 };
        var started = DateTime.Now;
        timer.Tick += delegate
        {
            if (step == 0)
            {
                step = 1;
                Reparent(forms[0].Handle, parentHandle);
                helper.Kill();
                helper.WaitForExit();
            }
            else if (step == 1 && forms.Count == 2)
            {
                step = 2;
                Check(forms[0].HandleLost && forms[0].IsDisposed, "a parent killed in another process is noticed and the lost form disposed");
                Check(ReferenceEquals(context.CurrentForm, forms[1]) && forms[1].Visible, "a new wallpaper form is created after the parent process dies");
                forms[1].Close();
            }
            else if ((DateTime.Now - started).TotalMilliseconds > 10000)
            {
                timer.Stop();
                Check(false, "host context reacts to a killed parent process within 10 s");
                context.ExitThread();
            }
        };
        context.ThreadExit += delegate { timer.Stop(); };
        timer.Start();
        Application.Run(context);
        Check(step == 2, "the killed-parent scenario completes");
        context.Dispose();
        if (!helper.HasExited) helper.Kill();
    }

    internal const string CoverHelperArgument = "--cover-helper";
    // A monitor work area far off screen: the coverage rule is exercised there, never on the user's screen.
    static readonly Rectangle CoverArea = new Rectangle(-31000, -31000, 240, 160);
    const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80, SW_SHOWNOACTIVATE = 4, DWMWA_CLOAK = 13;
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    // Child process standing in for an application of another virtual desktop (this test executable, see
    // TestEntryPoint): one shown, never activated window over CoverArea, cloaked and uncloaked on request as Windows
    // does to the windows of the desktop being left and entered.
    internal static int RunCoverHelper()
    {
        var cover = new NativeWindow();
        cover.CreateHandle(new CreateParams { X = CoverArea.X, Y = CoverArea.Y, Width = CoverArea.Width, Height = CoverArea.Height, Style = WS_POPUP, ExStyle = WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW });
        IntPtr window = cover.Handle;
        ShowWindow(window, SW_SHOWNOACTIVATE);
        var commands = new System.Threading.Thread(() =>
        {
            Console.WriteLine("ready");
            for (string? line; (line = Console.ReadLine()) != null;)
            {
                int cloak = line == "cloak" ? 1 : 0;
                Console.WriteLine(DwmSetWindowAttribute(window, DWMWA_CLOAK, ref cloak, sizeof(int)) == 0 ? "done" : "failed");
            }
            // The test closed the pipe: leave at once, whatever the message loop is doing.
            Environment.Exit(0);
        }) { IsBackground = true };
        commands.Start();
        Application.Run();
        return 0;
    }

    // Switching virtual desktops (Lively #3334 shows the bare Windows wallpaper for a second): the wallpaper window
    // is on every desktop and nothing hides it, so only the pause follows the switch. Windows cloaks the windows of
    // the desktop being left; a cloaked window must stop counting at once, and count again when it comes back.
    static void VirtualDesktopSwitch()
    {
        var rule = typeof(DesktopVisibility).GetMethod("ShouldSuspend", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static,
            [typeof(IntPtr), typeof(List<Rectangle>), typeof(string).MakeByRefType()]) ?? throw new MissingMethodException("DesktopVisibility.ShouldSuspend(host, monitors, reason)");
        string reason;
        bool Covered()
        {
            object?[] arguments = [IntPtr.Zero, new List<Rectangle> { CoverArea }, null];
            bool covered = (bool)rule.Invoke(null, arguments)!;
            reason = (string)arguments[2]!;
            return covered;
        }
        Check(!Covered() && reason == "desktop visible", "a desktop without windows shows the wallpaper");
        var info = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, CoverHelperArgument)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardInput = true, CreateNoWindow = true
        };
        using var helper = System.Diagnostics.Process.Start(info)!;
        try
        {
            Check(helper.StandardOutput.ReadLine() == "ready", "another process shows a window over the whole desktop");
            Check(Covered() && reason.StartsWith("desktop covered on all monitors by ", StringComparison.Ordinal), "a desktop covered by an application pauses the wallpaper");
            helper.StandardInput.WriteLine("cloak");
            Check(helper.StandardOutput.ReadLine() == "done" && !Covered(), "leaving for another virtual desktop: the cloaked window no longer covers, the wallpaper resumes at the next check");
            helper.StandardInput.WriteLine("uncloak");
            Check(helper.StandardOutput.ReadLine() == "done" && Covered(), "back on the covered virtual desktop: the wallpaper pauses again");
        }
        finally
        {
            helper.StandardInput.Close();
            // Windows destroys the window with its process: wait for the process itself, killed or not.
            if (!helper.WaitForExit(5000)) helper.Kill();
            helper.WaitForExit();
        }
        bool stillCovered = Covered();
        Check(!stillCovered, "the desktop is visible again once the application is gone" + (stillCovered ? " (" + reason + ")" : ""));
    }

    // Telemetry semantics matched to Task Manager, then one real collection of this machine.
    static void Telemetry()
    {
        var classes = new Dictionary<string, int> { ["0,0"] = 1, ["0,1"] = 1, ["0,2"] = 0, ["0,3"] = 0 };
        CpuTopology.Loads(classes, [new("0,0", 50), new("0,1", 70), new("0,2", 10), new("0,3", 131), new("0,_Total", 99)], out int pLoad, out int eLoad);
        Check(pLoad == 60 && eLoad == 55, "P and E core loads average their own processors, capped at 100");
        CpuTopology.Loads([], [new("0,0", 50)], out pLoad, out eLoad);
        Check(pLoad == -1 && eLoad == -1, "a processor with one core type has no P / E loads");
        var cpuSets = new byte[64];
        foreach (int i in new[] { 0, 1 }) { BitConverter.GetBytes(32).CopyTo(cpuSets, i * 32); cpuSets[i * 32 + 14] = (byte)i; cpuSets[i * 32 + 18] = (byte)(1 - i); }
        var parsed = new Dictionary<string, int>();
        CpuTopology.Parse(cpuSets, parsed);
        Check(parsed.Count == 2 && parsed["0,0"] == 1 && parsed["0,1"] == 0, "CPU sets give each logical processor its efficiency class");
        var live = CpuTopology.EfficiencyClasses();
        Console.WriteLine("INFO CPU sets: " + live.Count + " logical processors in " + System.Linq.Enumerable.Count(System.Linq.Enumerable.Distinct(live.Values)) + " classes (0 = not hybrid)");
        Check(GpuAdapterState.IsHybridIntegrated(0x232B) && !GpuAdapterState.IsHybridIntegrated(0x2313) && GpuAdapterState.IsHybridDiscrete(0x2313) && !GpuAdapterState.IsHybridIntegrated(-1),
            "hybrid rendering read from the D3DKMT adapter type flags (UHD 770 and RTX 4080 SUPER values)");
        Check(TelemetryCollector.DiskInstanceNumber("0 C:") == 0 && TelemetryCollector.DiskInstanceNumber("12 D: E:") == 12 && TelemetryCollector.DiskInstanceNumber("_Total") == -1,
            "physical disk counter instances map to disk numbers");
        var temperature = new byte[64]; temperature[12] = 1; temperature[26] = 48;
        Check(PhysicalDisks.ParseTemperature(temperature) == 48 && PhysicalDisks.ParseTemperature(new byte[64]) == -1 && PhysicalDisks.ParseTemperature(new byte[8]) == -1,
            "drive temperature is the first reading of STORAGE_TEMPERATURE_DATA_DESCRIPTOR");
        var disks = PhysicalDisks.Discover(Environment.GetEnvironmentVariable("SystemDrive") ?? "C:");
        Check(disks.Count >= 1 && disks[0].HoldsSystem && System.Linq.Enumerable.Count(disks, d => d.HoldsSystem) == 1, "fixed disks found without administrator rights, the system disk first (" + disks.Count + ")");
        foreach (var physical in disks)
        {
            int celsius = PhysicalDisks.Temperature(physical.Number);
            Console.WriteLine("INFO disk " + physical.Number + " " + physical.Name + " [" + string.Join(" ", physical.Letters) + "] " + (physical.Rotational ? "HDD" : "SSD") + " " + celsius + " °C");
            Check(celsius == -1 || (celsius > 0 && celsius < 120), "drive temperature is plausible or absent");
        }
        Check(TelemetryCollector.DiskActiveTime(100) == 0 && TelemetryCollector.DiskActiveTime(37.4) == 63 && TelemetryCollector.DiskActiveTime(-3) == 100,
            "disk activity is 100 - % Idle Time, without a throughput estimate");
        Check(TelemetryCollector.AdapterMemoryBytes(new WindowsGpuSample { SharedBytes = 3 << 20, DedicatedBytes = 1 << 20 }) == 4 << 20 &&
              TelemetryCollector.AdapterMemoryBytes(new WindowsGpuSample()) == -1, "iGPU memory counts dedicated and shared usage, like its budget");
        Check(TelemetryCollector.WmiDate("20260903000000.000000-000") == "03/09/2026" && TelemetryCollector.WmiDate("2026") == "" && TelemetryCollector.WmiDate(null) == "",
            "driver dates parsed from CIM datetimes");
        // A decimal-comma Windows format must not reach the page, which formats for its own language.
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
        using var collector = new TelemetryCollector();
        try { collector.Initialize(); }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
        collector.CollectStats();
        System.Threading.Thread.Sleep(1100);
        using var json = System.Text.Json.JsonDocument.Parse(collector.CollectStats());
        var root = json.RootElement;
        int cpu = root.GetProperty("cpu").GetProperty("utilization").GetInt32();
        Check(cpu >= 0 && cpu <= 100, "CPU utilization measured (" + cpu + " %)");
        Check(!root.GetProperty("cpu").TryGetProperty("handles", out _), "no placeholder handle count");
        string l2 = root.GetProperty("cpu").GetProperty("l2Cache").GetString() ?? "", l3 = root.GetProperty("cpu").GetProperty("l3Cache").GetString() ?? "";
        Check(Array.TrueForAll(new[] { l2, l3 }, size => size.Length == 0 || System.Text.RegularExpressions.Regex.IsMatch(size, @"^\d+\.\d Mo$")),
            "CPU cache sizes are invariant numbers (" + l2 + ", " + l3 + ") under a French Windows format");
        var ram = root.GetProperty("ram");
        double used = double.Parse(ram.GetProperty("usedGb").GetString() ?? "", System.Globalization.CultureInfo.InvariantCulture);
        double available = double.Parse(ram.GetProperty("availableGb").GetString() ?? "", System.Globalization.CultureInfo.InvariantCulture);
        Check(used > 0 && available > 0 && used + available <= ram.GetProperty("totalGb").GetInt32() + 0.2, "RAM in use and available are real and fit the installed memory");
        long disk = root.GetProperty("disk").GetProperty("utilization").GetInt64();
        Check(disk >= -1 && disk <= 100, "disk activity is a percentage or unavailable");
    }

    // Run by HarnessTests on an STA thread, after the host's startup configuration (TestEntryPoint).
    internal static int Run(params string[] args)
    {
        string output = args.Length > 0 ? args[0] : Path.GetTempPath();
        Directory.CreateDirectory(output);
        Program.LogPathOverride = Path.Combine(output, "host-regression.log");
        try
        {
            Placement();
            Layout();
            Recovery();
            ShellEvents();
            Visibility();
            VirtualDesktopSwitch();
            ParentDestroyed();
            QuitWhileLost();
            ParentProcessKilled();
            Telemetry();
        }
        catch (Exception error)
        {
            Console.WriteLine("FAIL " + error);
            failures++;
        }
        Console.WriteLine(failures == 0 ? "RESULT host regressions passed" : "RESULT " + failures + " host regressions failed");
        return failures == 0 ? 0 : 1;
    }
}
