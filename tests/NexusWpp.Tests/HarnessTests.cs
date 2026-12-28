using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.VisualBasic.FileIO;

namespace NexusWpp.Tests;

// The host's WinForms and WebView2 harnesses (Harnesses\), each one a test. They create only windows of this process,
// off screen and never activated, and keep their images and logs under work\. The ones that need the real desktop
// (a window on screen, the user's windows minimized) are explicit: `dotnet test` runs them only when asked
// (scripts\store_screenshots.ps1, scripts\test_desktop_visual_resume.ps1, or --explicit only with a filter).
[Collection(WindowHarnesses.Name)]
public sealed class HarnessTests
{
    // Window placement below WorkerW, recovery rules, shell events, the host message loop and one live telemetry read.
    [Fact]
    public void Host() => Assert.Equal(0, Sta.Run(() => HostRegression.Run(Repository.Output("feature-tests"))));

    // Custom logo import and the settings window (isolated output folder; the user's settings are untouched).
    [Fact]
    public void Settings() => Assert.Equal(0, Sta.Run(() => SettingsRegression.Run(Repository.Output("settings-tests"), Repository.Root)));

    // The shipped page in a real WebView2: pause, resume, scene kept, Content-Security-Policy.
    [Fact]
    public void RuntimePause() => Assert.Equal(0, Sta.Run(() => RuntimePauseRegression.Run(Repository.Root), dpiUnaware: true));

    // Click forwarding and the mouse hook life cycle, on hidden windows of this process and without injecting input.
    [Fact]
    public void MouseHook() => Assert.Equal(0, Sta.Run(() => MouseHookRegression.Run()));

    // Screen formats, Windows scales, portrait and hardware variants, in both interface languages.
    [Fact]
    public void ResponsiveLayoutQuick() => ResponsiveLayoutRun("quick", quick: true);

    // Every resolution and scale (several minutes).
    [Fact(Explicit = true), Trait("Category", "Exhaustive")]
    public void ResponsiveLayoutFull() => ResponsiveLayoutRun("full", quick: false);

    static void ResponsiveLayoutRun(string label, bool quick)
    {
        string output = Repository.Output("responsive", label);
        string cases = Path.Combine(output, "cases.json");
        File.WriteAllText(cases, ResponsiveCases.Build(quick).ToJsonString());
        // English labels have other lengths than French ones.
        foreach (string language in new[] { "fr", "en" })
        {
            string languageOutput = Repository.Output("responsive", label, language);
            int result = Sta.Run(() => ResponsiveLayout.Run(Repository.Root, languageOutput, cases, language), dpiUnaware: true);
            Assert.True(result == 0, $"Responsive layout failures ({language}, code {result}): see {Path.Combine(languageOutput, "results.json")}");
        }
    }

    // Microsoft Store screenshots from the real page with this PC's real telemetry, then the real settings window, shown
    // away from the visible desktop for its capture. NEXUSWPP_STORE_WARMUP (seconds of telemetry before the first
    // shot, 70 by default) and NEXUSWPP_STORE_OUTPUT (dist\store-screenshots by default) come from store_screenshots.ps1.
    [Fact(Explicit = true), Trait("Category", "Desktop")]
    public void StoreScreenshotCapture()
    {
        string warmup = Environment.GetEnvironmentVariable("NEXUSWPP_STORE_WARMUP") is { Length: > 0 } seconds ? seconds : "70";
        string output = Environment.GetEnvironmentVariable("NEXUSWPP_STORE_OUTPUT") is { Length: > 0 } folder ? folder : Path.Combine(Repository.Root, "dist", "store-screenshots");
        Directory.CreateDirectory(output);
        foreach (string old in Directory.GetFiles(output, "*.png"))
            FileSystem.DeleteFile(old, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        string samples = Repository.Output("store-screenshots");
        foreach (string language in new[] { "fr", "en" })
        {
            // Neutral example image for the custom-logo screenshot (clearly not the brand logo).
            string sample = Path.Combine(samples, $"sample-logo-{language}.png");
            SampleLogo(sample, language == "fr" ? "MON\nLOGO" : "MY\nLOGO");
            Assert.True(Sta.Run(() => StoreScreenshots.Run(Repository.Root, output, language, warmup, sample), dpiUnaware: true) == 0, $"Store screenshot capture failed ({language}).");
            Sta.Run(() =>
            {
                StoreSettingsShot.Run(Path.Combine(Repository.Root, "julienpiron.png"), Path.Combine(output, $"nexuswpp-3840x2160-{language}.png"),
                    Path.Combine(output, $"nexuswpp-settings-3840x2160-{language}.png"), language);
                return 0;
            });
        }
        foreach (string shot in Directory.GetFiles(output, "*.png").Order())
            Console.WriteLine($"{Path.GetFileName(shot)} {new FileInfo(shot).Length}");
    }

    static void SampleLogo(string path, string text)
    {
        using var bitmap = new Bitmap(512, 512);
        using (var g = Graphics.FromImage(bitmap))
        using (var brush = new LinearGradientBrush(new Point(0, 0), new Point(512, 512), Color.FromArgb(255, 140, 30), Color.FromArgb(210, 40, 120)))
        using (var font = new Font("Bahnschrift", 88, FontStyle.Bold))
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.FillRectangle(brush, 0, 0, 512, 512);
            g.DrawString(text, font, Brushes.White, new RectangleF(0, 0, 512, 512), format);
        }
        bitmap.Save(path, ImageFormat.Png);
    }

    // Physical return of the desktop after it was covered, measured on the screen with the running NexusWpp: the user's
    // windows are minimized (never activated) and restored. Arguments from scripts\test_desktop_visual_resume.ps1, which
    // checks the running package first (NEXUSWPP_VISUAL_RESUME_ARGS, a JSON array of option/value pairs).
    [Fact(Explicit = true), Trait("Category", "Desktop")]
    public void DesktopVisualResumeMeasure()
    {
        string json = Environment.GetEnvironmentVariable("NEXUSWPP_VISUAL_RESUME_ARGS")
            ?? throw new InvalidOperationException("Run scripts\\test_desktop_visual_resume.ps1: it checks the running NexusWpp and passes the options.");
        string[] arguments = JsonSerializer.Deserialize<string[]>(json) ?? [];
        Assert.Equal(0, Sta.Run(() => DesktopVisualResume.Run(arguments)));
    }
}

// The test assembly starts like the host: same DPI mode, set by the same generated startup configuration.
public sealed class HostSourceTests
{
    static string HighDpiMode(string project) =>
        XDocument.Load(Path.Combine(Repository.Root, project)).Descendants("ApplicationHighDpiMode").Single().Value;

    [Fact]
    public void TestsStartWithTheHostDpiMode()
    {
        Assert.Equal(HighDpiMode("NexusWpp.csproj"), HighDpiMode(Path.Combine("tests", "NexusWpp.Tests", "NexusWpp.Tests.csproj")));
        Assert.Contains("ApplicationConfiguration.Initialize();", File.ReadAllText(Path.Combine(Repository.Root, "Program.cs")), StringComparison.Ordinal);
    }

    // A Store picture never reads the user's screen: whatever is on top would end up in it.
    [Fact]
    public void StorePicturesNeverReadTheScreen()
    {
        foreach (string file in new[] { "StoreSettingsShot.cs", "StoreScreenshots.cs" })
            Assert.DoesNotContain("CopyFromScreen(", File.ReadAllText(Path.Combine(Repository.Root, "tests", "NexusWpp.Tests", "Harnesses", file)), StringComparison.Ordinal);
    }

    // The settings picture shows the original logo, never the one the user of this PC has chosen.
    [Fact]
    public void StoreSettingsPictureIgnoresTheCustomLogo() =>
        Assert.Contains("ignoreCustomLogo: true", File.ReadAllText(Path.Combine(Repository.Root, "tests", "NexusWpp.Tests", "Harnesses", "StoreSettingsShot.cs")), StringComparison.Ordinal);

    // Tests never write the user's own log: the installed wallpaper may share that file.
    [Fact]
    public void TestsLogUnderWork()
    {
        string? log = DesktopHtmlHost.Program.LogPathOverride;
        Assert.NotNull(log);
        Assert.StartsWith(Path.Combine(Repository.Root, "work") + Path.DirectorySeparatorChar, log, StringComparison.OrdinalIgnoreCase);
    }

    // The test log keeps growing across runs: a rotation between two writes moves the first one to the .old file.
    // Read while other tests may be writing it.
    static string WithRotated(string path) => ReadShared(path + ".old") + ReadShared(path);

    static string ReadShared(string path)
    {
        if (!File.Exists(path)) return "";
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    // Only the app writes the user's log: a test runner or a tool that compiles the host sources without setting the
    // override logs next to its own executable (the user's log held lines from work\tests\bin\Debug).
    [Fact]
    public void OnlyTheAppWritesTheUserLog()
    {
        const string appData = @"C:\Users\u\AppData\Local\NexusWpp", testBin = @"C:\repo\work\tests\bin\Debug";
        Assert.Equal(Path.Combine(appData, "webview_debug.log"), DesktopHtmlHost.Program.ResolveLogPath(null, "nexuswpp", appData, testBin));
        Assert.Equal(Path.Combine(testBin, "webview_debug.log"), DesktopHtmlHost.Program.ResolveLogPath(null, "NexusWpp.Tests", appData, testBin));
        Assert.Equal(Path.Combine(testBin, "webview_debug.log"), DesktopHtmlHost.Program.ResolveLogPath(null, "testhost", appData, testBin));
        Assert.Equal(Path.Combine(testBin, "webview_debug.log"), DesktopHtmlHost.Program.ResolveLogPath(null, null, appData, testBin));
        Assert.Equal(@"C:\o\host.log", DesktopHtmlHost.Program.ResolveLogPath(@"C:\o\host.log", "nexuswpp", appData, testBin));
        // This very process is a test: even without the override, it would not reach the user's folder.
        Assert.False(DesktopHtmlHost.Program.ResolveLogPath(null, System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name,
            DesktopHtmlHost.Program.GetAppDataFolder(), AppContext.BaseDirectory).StartsWith(DesktopHtmlHost.Program.GetAppDataFolder(), StringComparison.OrdinalIgnoreCase));
    }

    // Startup names the log file it writes, so a log sent by a user says which of the two folders it came from.
    [Fact]
    public void StartupNamesTheLogFile()
    {
        Assert.Equal(DesktopHtmlHost.Program.LogPath, DesktopHtmlHost.Program.LogPathForShell());
        Assert.Contains("LogDebug(\"Log file: \" + LogPathForShell());", File.ReadAllText(Path.Combine(Repository.Root, "Program.cs")), StringComparison.Ordinal);
    }

    // Each crash is added to crash.txt (date, version, exception) instead of replacing the previous one, and named in the log.
    [Fact]
    public void CrashesAreKeptInHistory()
    {
        string crash = Path.Combine(Path.GetDirectoryName(DesktopHtmlHost.Program.LogPath)!, DesktopHtmlHost.Program.CrashFileName);
        string first = "first-" + Guid.NewGuid().ToString("N"), second = "second-" + Guid.NewGuid().ToString("N");
        DesktopHtmlHost.Program.WriteCrashLog(new InvalidOperationException(first));
        DesktopHtmlHost.Program.WriteCrashLog(new InvalidOperationException(second));
        string history = WithRotated(crash);
        Assert.Contains(first, history, StringComparison.Ordinal);
        Assert.Contains(second, history, StringComparison.Ordinal);
        Assert.Contains("] NexusWpp " + NexusWpp.ReleaseVersion.Value, history, StringComparison.Ordinal);
        Assert.Contains("Crash: System.InvalidOperationException: " + second, WithRotated(DesktopHtmlHost.Program.LogPath), StringComparison.Ordinal);
    }

    // Routine page messages (panel bounds, the telemetry request of every resume) stay out of the log; errors stay in.
    [Fact]
    public void RoutinePageMessagesAreNotLogged()
    {
        Assert.False(DesktopHtmlHost.DesktopForm.ShouldLogPageMessage("BOUNDS:1,2,3,4,1.2500"));
        Assert.False(DesktopHtmlHost.DesktopForm.ShouldLogPageMessage("REQUEST_TELEMETRY"));
        Assert.True(DesktopHtmlHost.DesktopForm.ShouldLogPageMessage("ERROR: x is not defined at app.js:12"));
        Assert.True(DesktopHtmlHost.DesktopForm.ShouldLogPageMessage("CONSOLE_ERROR: failed"));
        Assert.True(DesktopHtmlHost.DesktopForm.ShouldLogPageMessage("REQUEST_RUNTIME_STATE"));
        Assert.True(DesktopHtmlHost.DesktopForm.ShouldLogPageMessage("SET_POWER:381b4222-f694-41f0-9685-ff5bb260df2e"));
    }

    // A telemetry failure that repeats on every tick is logged once per cause, never silently swallowed.
    [Fact]
    public void RepeatedTelemetryFailuresAreLoggedOnce()
    {
        string cause = "cause-" + Guid.NewGuid().ToString("N"), other = "other-" + Guid.NewGuid().ToString("N");
        Assert.True(DesktopHtmlHost.Program.LogOnce(cause, "failure " + cause));
        Assert.False(DesktopHtmlHost.Program.LogOnce(cause, "failure " + cause));
        Assert.True(DesktopHtmlHost.Program.LogOnce(other, "failure " + other));
        string log = WithRotated(DesktopHtmlHost.Program.LogPath);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(log, "failure " + cause));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(log, "failure " + other));
        Assert.DoesNotMatch(@"(?m)^\s*catch\s*\{\s*\}\s*$", File.ReadAllText(Path.Combine(Repository.Root, "TelemetryCollector.cs")));
    }

    // The settings window opens the folder that really holds the log. A Store process uses its package copy of the
    // file when there is one, else the real file when an EXE install left one, else creates it in the package.
    [Fact]
    public void LogsFolderIsTheOneHoldingTheLog()
    {
        string root = Repository.Output("tests", "logs-folder-" + Guid.NewGuid().ToString("N"));
        string real = Directory.CreateDirectory(Path.Combine(root, "real")).FullName, package = Path.Combine(root, "package");
        Assert.Equal(real, DesktopHtmlHost.Program.ChooseLogsFolder(real, package)); // not packaged, or nothing redirected yet
        Directory.CreateDirectory(package);
        Assert.Equal(package, DesktopHtmlHost.Program.ChooseLogsFolder(real, package)); // no log yet: created in the package
        File.WriteAllText(Path.Combine(real, DesktopHtmlHost.Program.LogFileName), "");
        Assert.Equal(real, DesktopHtmlHost.Program.ChooseLogsFolder(real, package)); // only the real folder has the log
        File.WriteAllText(Path.Combine(package, DesktopHtmlHost.Program.LogFileName), "");
        Assert.Equal(package, DesktopHtmlHost.Program.ChooseLogsFolder(real, package)); // the package copy wins
        Directory.Delete(root, true);
    }

    // Behind a lock screen or with the display off, the pause is certain: the windows are not enumerated.
    [Fact]
    public void LockedSessionOrDisplayOffSkipsTheWindowScan()
    {
        int scans = 0;
        DesktopHtmlHost.DesktopForm.CoverageScan scan = (out string why) => { scans++; why = "desktop visible"; return false; };
        Assert.True(DesktopHtmlHost.DesktopForm.IsDesktopHidden(true, false, scan, out string reason));
        Assert.Equal("session inactive", reason);
        Assert.True(DesktopHtmlHost.DesktopForm.IsDesktopHidden(true, true, scan, out reason));
        Assert.Equal("session inactive", reason);
        Assert.True(DesktopHtmlHost.DesktopForm.IsDesktopHidden(false, true, scan, out reason));
        Assert.Equal("display off", reason);
        Assert.Equal(0, scans);
        Assert.False(DesktopHtmlHost.DesktopForm.IsDesktopHidden(false, false, scan, out reason));
        Assert.Equal("desktop visible", reason);
        Assert.Equal(1, scans);
    }

    // Explorer destroys the wallpaper window when a Remote Desktop session is disconnected; the new window gets no
    // event before the return and ran for hours with nobody there. It reads the state itself, once subscribed.
    [Fact]
    public void ARecreatedWindowKnowsTheSessionIsInactive()
    {
        const int active = 0, connecting = 1, disconnected = 4, locked = 0, unlocked = 1, unknown = -1;
        Assert.False(DesktopHtmlHost.DesktopForm.IsSessionInactive(active, unlocked));
        Assert.False(DesktopHtmlHost.DesktopForm.IsSessionInactive(active, unknown));
        Assert.False(DesktopHtmlHost.DesktopForm.IsSessionInactive(connecting, unlocked));
        Assert.True(DesktopHtmlHost.DesktopForm.IsSessionInactive(active, locked));
        Assert.True(DesktopHtmlHost.DesktopForm.IsSessionInactive(disconnected, unlocked));
        Assert.True(DesktopHtmlHost.DesktopForm.IsSessionInactive(disconnected, unknown));
        // The real call: the session number next to the state proves the offsets.
        Assert.True(DesktopHtmlHost.Win32.TryGetSessionState(out int session, out int state, out int flags));
        using (var current = System.Diagnostics.Process.GetCurrentProcess()) Assert.Equal(current.SessionId, session);
        Assert.InRange(state, 0, 9);
        Assert.InRange(flags, -1, 1);
        Assert.Matches(@"SessionSwitch \+= SystemEvents_SessionSwitch;[^;]*\s+sessionInactive = ReadSessionInactive\(\);",
            File.ReadAllText(Path.Combine(Repository.Root, "DesktopForm.cs")));
    }

    // Explorer down for more than 30 s (crash, slow restart): the wallpaper keeps looking for the desktop layer,
    // every 2 s, instead of ending the app until the next sign-in.
    [Fact]
    public void DesktopSearchSlowsDownInsteadOfEnding()
    {
        Assert.Equal(100, DesktopHtmlHost.DesktopForm.SearchIntervalMs(0));
        Assert.Equal(100, DesktopHtmlHost.DesktopForm.SearchIntervalMs(299));
        Assert.Equal(2000, DesktopHtmlHost.DesktopForm.SearchIntervalMs(300));
        Assert.Equal(2000, DesktopHtmlHost.DesktopForm.SearchIntervalMs(100000));
        Assert.DoesNotContain("Application.Exit()", File.ReadAllText(Path.Combine(Repository.Root, "DesktopForm.cs")), StringComparison.Ordinal);
    }

    // The settings window names the control that really decides the startup, and the limits an image must meet.
    [Fact]
    public void SettingsTextsMatchTheRules()
    {
        Assert.NotEqual(DesktopHtmlHost.SettingsForm.StartupNoteText(false), DesktopHtmlHost.SettingsForm.StartupNoteText(true));
        string settings = File.ReadAllText(Path.Combine(Repository.Root, "SettingsForm.cs")), import = File.ReadAllText(Path.Combine(Repository.Root, "UserSettings.cs"));
        Assert.Contains("25 MB and 40 megapixels", settings, StringComparison.Ordinal);
        Assert.Matches(@"25L? \* 1024 \* 1024", import);
    }

    [Fact]
    public void QuickResponsiveCasesKeepTheirCount()
    {
        JsonArray quick = ResponsiveCases.Build(quick: true), full = ResponsiveCases.Build(quick: false);
        Assert.Equal(921, quick.Count);
        Assert.True(full.Count > quick.Count);
        Assert.Equal(quick.Count, quick.Select(c => (string)c!["id"]!).Distinct().Count());
    }
}
