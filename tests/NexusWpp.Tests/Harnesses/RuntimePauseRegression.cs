using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// Executes the shipped page in a real WebView2 renderer, with a test-only host.
// Complements physical desktop captures; this does not measure reveal latency.
sealed class RuntimePauseRegression : Form
{
    readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill };
    readonly string project;
    bool startPaused = true;
    bool pageReady;
    int exitCode = 1;

    // Run by HarnessTests on an STA thread, after the host's startup configuration (TestEntryPoint).
    internal static int Run(params string[] args)
    {
        using (var form = new RuntimePauseRegression(args[0]))
        {
            Application.Run(form);
            return form.exitCode;
        }
    }

    RuntimePauseRegression(string root)
    {
        project = root;
        Text = "NexusWpp — vérification automatique de la pause";
        ClientSize = new Size(1280, 800);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-20000, -20000);
        Controls.Add(view);
        Shown += Run;
    }

    // Off-screen and never activated: the run must not take the keyboard focus or the
    // foreground from whoever is using the PC.
    const int WS_EX_NOACTIVATE = 0x08000000;
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_NOACTIVATE;
            return cp;
        }
    }
    async Task Check(string expression, string label)
    {
        string actual = await view.CoreWebView2.ExecuteScriptAsync("Boolean(" + expression + ")");
        if (actual != "true") throw new InvalidOperationException(label + " (" + actual + ")");
        Console.WriteLine("PASS " + label);
    }

    async Task Ready()
    {
        for (int i = 0; i < 100 && !pageReady; i++) await Task.Delay(100);
        if (!pageReady) throw new InvalidOperationException("Runtime-state handshake missing");
        await Task.Delay(250);
    }

    void Control(bool paused)
    {
        view.CoreWebView2.PostWebMessageAsJson(paused ? "{\"control\":\"SUSPEND\"}" : "{\"control\":\"RESUME\"}");
    }

    delegate bool WindowProc(IntPtr window, IntPtr data);
    [StructLayout(LayoutKind.Sequential)]
    struct GuiThreadInfo { public int Size, Flags; public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret; public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, WindowProc callback, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, char[] name, int size);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Point point);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent, IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

    // Chromium's input window inside the WebView2 control, the one the host's mouse hook posts to.
    IntPtr RenderWindow()
    {
        IntPtr found = IntPtr.Zero;
        EnumChildWindows(Handle, (window, _) =>
        {
            var name = new char[64];
            if (new string(name, 0, GetClassName(window, name, name.Length)) != "Chrome_RenderWidgetHostHWND") return true;
            found = window;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    // The host's own forwarding (DesktopForm.Mouse.cs), from a point of the page in client pixels.
    static void Forward(IntPtr render, Point client, uint message)
    {
        Point screen = client;
        if (!ClientToScreen(render, ref screen)) throw new InvalidOperationException("render window has no screen position");
        var forward = typeof(DesktopHtmlHost.DesktopForm).GetMethod("ForwardMouseClick", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new MissingMethodException("DesktopForm.ForwardMouseClick");
        if (!(bool)forward.Invoke(null, [render, screen.X, screen.Y, message])!) throw new InvalidOperationException("forwarding refused");
    }

    // Whoever is using the PC keeps the foreground, the keyboard focus and the mouse capture: none of them may
    // sit on this harness or on its WebView2 (Chrome_WidgetWin_1) after a forwarded click.
    void CheckInputStaysWithTheUser(string label)
    {
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        GetGUIThreadInfo(0, ref info);
        foreach (IntPtr window in new[] { GetForegroundWindow(), info.Focus, info.Capture })
        {
            if (window == IntPtr.Zero) continue;
            if (GetWindowThreadProcessId(window, out uint process) == 0) continue;
            if (window == Handle || IsChild(Handle, window) || process == view.CoreWebView2.BrowserProcessId)
                throw new InvalidOperationException(label + " (window 0x" + window.ToString("X", System.Globalization.CultureInfo.InvariantCulture) + ")");
        }
        Console.WriteLine("PASS " + label);
    }

    // The graphics process stops (display driver update): Chromium empties the canvases and resets their state. The
    // radar was then drawn smaller, off center, without its background or node bodies, until the app restarted.
    async Task GraphicsLoss(CoreWebView2Environment environment)
    {
        // A fresh page: a canvas read back often is no longer drawn by the GPU, and would lose nothing.
        startPaused = true;
        pageReady = false;
        await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", "{\"width\":1920,\"height\":1080,\"deviceScaleFactor\":1.5,\"mobile\":false}");
        view.CoreWebView2.Reload();
        await Ready();
        await view.CoreWebView2.ExecuteScriptAsync("window.graphicsRestored=0;canvas.addEventListener('contextrestored',()=>graphicsRestored++);");
        int killed = 0;
        foreach (CoreWebView2ProcessInfo info in environment.GetProcessInfos()) // this test's own WebView2 only
        {
            if (info.Kind != CoreWebView2ProcessKind.Gpu) continue;
            using var process = System.Diagnostics.Process.GetProcessById(info.ProcessId);
            process.Kill();
            killed++;
        }
        if (killed == 0) throw new InvalidOperationException("no graphics process to stop");
        string restored = "0";
        for (int i = 0; i < 40 && restored == "0"; i++) { await Task.Delay(250); restored = await view.CoreWebView2.ExecuteScriptAsync("graphicsRestored"); }
        Console.WriteLine("GRAPHICS LOSS canvas restored " + restored + " time(s) (0: canvas drawn without a GPU on this machine)");
        const string complete = "canvasDensity>1.3 && Math.abs(ctx.getTransform().a-canvasDensity)<1e-6 && bgCanvas.getContext('2d').getImageData(0,0,bgCanvas.width,bgCanvas.height).data.some((v,i)=>i%4===3&&v>0) && telemetryNodeList.filter(n=>n.offscreenCanvas).every(n=>{const c=n.offscreenCanvas,m=c.width>>1;return c.getContext('2d').getImageData(m,m,1,1).data[3]>200;})";
        await Check("runtimeSuspended && !canvasFrameTimer && !canvasAnimationFrame && " + complete, "the paused radar is whole again after the graphics process stopped");

        // The same loss made by hand, also exercised where the canvas has no GPU: same image afterwards. The reference is
        // drawn from fresh caches too, a few times: the first readbacks move the canvas off the GPU, which shifts some pixels.
        await view.CoreWebView2.ExecuteScriptAsync(@"for(let i=0;i<4;i++){bgCanvas=null;telemetryNodeList.forEach(renderNodeOffscreen);redrawCanvas();window.beforeLoss=canvas.toDataURL();}
            for(const c of [canvas,bgCanvas,...telemetryNodeList.map(n=>n.offscreenCanvas).filter(Boolean)])c.getContext('2d').reset();
            window.duringLoss=canvas.toDataURL();canvas.dispatchEvent(new Event('contextrestored'));");
        await Check("duringLoss!==beforeLoss && canvas.toDataURL()===beforeLoss && " + complete, "a lost canvas is redrawn exactly as it was");
        await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride", "{}");
    }

    async void Run(object? sender, EventArgs args)
    {
        try
        {
            // The host's own options and settings.
            var environment = await CoreWebView2Environment.CreateAsync(null,
                Path.Combine(project, "work", "runtime-pause-test-profile"), DesktopHtmlHost.DesktopForm.CreateEnvironmentOptions());
            await view.EnsureCoreWebView2Async(environment);
            DesktopHtmlHost.DesktopForm.HardenWebView(view.CoreWebView2);
            if (!DesktopHtmlHost.DesktopForm.CreateEnvironmentOptions().IsCustomCrashReportingEnabled || view.CoreWebView2.Settings.IsReputationCheckingRequired)
                throw new InvalidOperationException("WebView2 still sends crash data or site reputation checks to Microsoft");
            Console.WriteLine("PASS WebView2 sends neither crash data nor reputation checks");
            view.CoreWebView2.SetVirtualHostNameToFolderMapping("nexuswpp.local", project, CoreWebView2HostResourceAccessKind.DenyCors);
            view.CoreWebView2.WebMessageReceived += delegate(object? source, CoreWebView2WebMessageReceivedEventArgs message)
            {
                if (message.TryGetWebMessageAsString() == "REQUEST_RUNTIME_STATE")
                {
                    Control(startPaused);
                    pageReady = true;
                }
            };
            // Records any resource or inline code blocked by the page's Content-Security-Policy.
            await view.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                "window.cspViolations=[];document.addEventListener('securitypolicyviolation',e=>cspViolations.push(e.violatedDirective+' '+e.blockedURI));");
            view.Source = new Uri("http://nexuswpp.local/index.html");
            await Ready();
            await Check("document.querySelector('meta[http-equiv=\"Content-Security-Policy\"]') !== null", "page declares a Content-Security-Policy");
            await Check("runtimeSuspended && hostRuntimeSuspended && telemetryNodesInitialized", "startup covered paints real canvas and receives host pause");
            await Check("ctx.getImageData(0,0,width,height).data.some((v,i) => i % 4 === 3 && v > 0)", "startup covered contains painted scene pixels before resume");
            await Check("getComputedStyle(document.querySelector('.dashboard')).opacity === '1'", "startup covered keeps dashboard readable");
            await Check("!canvasFrameTimer && !canvasAnimationFrame && !clockTimer", "startup covered has no animation or clock callbacks");

            Control(false);
            await Task.Delay(300);
            await Check("!runtimeSuspended && clockTimer !== 0", "resume restarts clock");
            await view.CoreWebView2.ExecuteScriptAsync(@"
                document.querySelector('.gauge-card').classList.add('high-load');
                setCircularProgress(cpuRing, 75);
                spawnCoreSplash(telemetryNodes.npu.x, telemetryNodes.npu.y, '#ffffff');
                dataPackets.push(new DataPacket(telemetryNodes.cpu, '#ffffff'));
                wakeCanvas();");
            await Task.Delay(50);
            Control(true);
            await Task.Delay(150);
            await view.CoreWebView2.ExecuteScriptAsync(@"
                window.pauseTest = {
                    pixels: canvas.toDataURL(), particles: JSON.stringify(coreParticles),
                    packets: JSON.stringify(dataPackets), angles: telemetryNodeList.map(n => n.rotAngle).join(','),
                    clock: document.getElementById('clock-s').textContent,
                    border: getComputedStyle(document.querySelector('.gauge-card')).borderColor,
                    ring: cpuRing.style.strokeDashoffset,
                    spinners: logoSpinners.map(s => s.element.style.transform).join(',')
                };");
            await Task.Delay(1200);
            await Check("cpuRing.style.strokeDashoffset === pauseTest.ring && logoSpinners.map(s => s.element.style.transform).join(',') === pauseTest.spinners", "pause holds gauge rings and logo spinners where they are");
            await Check("canvas.toDataURL() === pauseTest.pixels", "paused canvas preserves exact pixel buffer");
            await Check("coreParticles.length > 0 && dataPackets.length > 0 && JSON.stringify(coreParticles) === pauseTest.particles && JSON.stringify(dataPackets) === pauseTest.packets", "pause retains particles and packets without advancing them");
            await Check("telemetryNodeList.map(n => n.rotAngle).join(',') === pauseTest.angles", "pause retains orbit angles");
            await Check("document.getElementById('clock-s').textContent === pauseTest.clock && !clockTimer", "clock stays frozen under cover");
            await Check("document.querySelector('.gauge-card').classList.contains('high-load')", "pause preserves displayed load state");
            Console.WriteLine("ANIMATIONS " + await view.CoreWebView2.ExecuteScriptAsync("JSON.stringify(document.getAnimations().filter(a => a.playState === 'running').map(a => ({type:a.constructor.name,name:a.animationName,property:a.transitionProperty,target:a.effect.target.className})))"));
            await Check("document.getAnimations().every(a => a.playState !== 'running')", "all CSS animations and gauge transitions are paused");
            await Check("getComputedStyle(document.querySelector('.gauge-card')).borderColor === pauseTest.border", "pause retains in-flight CSS transition appearance");

            // Switching virtual desktops (Lively #3334 shows the bare Windows wallpaper for a second) reveals the
            // wallpaper while it is still paused, until the next coverage check resumes it: what the paused
            // WebView2 presents must be the cockpit itself.
            await Check("!document.hidden && document.visibilityState === 'visible'", "the paused page stays visible to Chromium");
            using (var image = new MemoryStream())
            {
                await view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, image);
                using var shot = new Bitmap(image);
                int lit = 0;
                for (int y = 0; y < 40; y++)
                    for (int x = 0; x < 64; x++)
                    {
                        Color sample = shot.GetPixel(x * (shot.Width - 1) / 63, y * (shot.Height - 1) / 39);
                        if (Math.Max(sample.R, Math.Max(sample.G, sample.B)) > 60) lit++;
                    }
                if (lit < 40) throw new InvalidOperationException("the paused wallpaper presents an empty surface (" + lit + " lit samples of 2560)");
                Console.WriteLine("PASS the paused wallpaper still presents the cockpit (" + lit + " lit samples of 2560)");
            }

            await view.CoreWebView2.ExecuteScriptAsync("resizeCanvas();");
            await Check("canvas.toDataURL() === pauseTest.pixels", "same-size resize does not clear canvas");
            ClientSize = new Size(1160, 720);
            await Task.Delay(250);
            await Check("runtimeSuspended && !canvasFrameTimer && !canvasAnimationFrame && coreParticles.length > 0", "real resize repaints without starting animation");
            await Check("ctx.getImageData(0,0,width,height).data.some((v,i) => i % 4 === 3 && v > 0)", "resized paused canvas contains real scene pixels");
            await Check("JSON.stringify(coreParticles) === pauseTest.particles", "resize does not advance particle lifetime");

            // Host RESUME while document is hidden must not start work.
            view.Visible = false;
            await Task.Delay(150);
            Control(false);
            await Task.Delay(150);
            await Check("document.hidden && runtimeSuspended && !clockTimer", "hidden document remains paused despite host resume");
            view.Visible = true;
            await Task.Delay(300);
            await Check("!document.hidden && !runtimeSuspended && clockTimer !== 0", "document visibility resumes the existing scene");
            for (int i = 0; i < 20; i++) { Control(true); Control(false); }
            Control(true);
            await Task.Delay(200);
            await Check("runtimeSuspended && !canvasAnimationFrame && !canvasFrameTimer && !clockTimer", "rapid transitions leave no stale animation callbacks");

            startPaused = true;
            pageReady = false;
            view.CoreWebView2.Reload();
            await Ready();
            await Check("runtimeSuspended && telemetryNodesInitialized && !clockTimer", "navigation while covered re-synchronizes pause");
            await Check("ctx.getImageData(0,0,width,height).data.some((v,i) => i % 4 === 3 && v > 0)", "navigation while covered paints scene pixels before resume");

            // Readings never seen show a dash, on the cards and on the radar.
            await view.CoreWebView2.ExecuteScriptAsync(@"
                window.drawnLabels=[];const firstText=ctx.fillText;
                ctx.fillText=function(text,...args){drawnLabels.push(String(text));firstText.call(this,text,...args);};
                redrawCanvas();ctx.fillText=firstText;");
            await Check("[...document.querySelectorAll('.gauge-value')].every(v=>v.textContent==='—') && cpuGaugeContainer.getAttribute('aria-valuetext')===t('aria.waiting') && drawnLabels.filter(text=>text==='—').length>=5", "readings never seen show a dash on gauges and radar");

            // The fixture is exposed so tests can feed variations of the same sample.
            await view.CoreWebView2.ExecuteScriptAsync(File.ReadAllText(Path.Combine(project,"scripts","tests","responsive_layout.js")).Replace("updateDOM(stats);", "window.fixtureStats = stats; updateDOM(stats);"));
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'stale'});");
            await Check("gpuTempSub.textContent==='—' && gpuTempSub.classList.contains('sensor-unavailable') && gpuTempSub.title===t('sensor.stale')", "a sensor that never produced a value shows a dash");
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});layoutFixture({hardware:'full',plans:4,dpr:1,state:'stale'});");
            await Check("gpuTempSub.textContent===num(76)+' °C' && gpuCoreSub.textContent===num(575)+' W' && gpuTempSub.classList.contains('sensor-unavailable') && gpuTempSub.title===t('sensor.held') && gpuCard.classList.contains('sensor-stale')", "a stale sensor keeps its last value, greyed, with the stale badge");

            // A missing sample keeps the last valid reading everywhere, flagged stale; the history line breaks.
            await view.CoreWebView2.ExecuteScriptAsync(@"
                layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});
                const missing=JSON.parse(JSON.stringify(fixtureStats));
                missing.cpu.utilization=-1;missing.gpu.utilization=null;missing.igpu.usedMb=-1;missing.igpu.sharedUsedMb=-1;missing.ping=-1;
                window.ringBefore=cpuRing.style.strokeDashoffset;updateDOM(missing);
                window.drawnLabels=[];const heldText=ctx.fillText;
                ctx.fillText=function(text,...args){drawnLabels.push(String(text)+'@'+this.fillStyle);heldText.call(this,text,...args);};
                redrawCanvas();ctx.fillText=heldText;");
            await Check("cpuVal.textContent==='48%' && gpuVal.textContent==='73%' && cpuRing.style.strokeDashoffset===ringBefore", "a missing reading keeps the last gauge value and ring");
            await Check("cpuGaugeContainer.getAttribute('aria-valuenow')==='48' && cpuGaugeContainer.getAttribute('aria-valuetext')===t('aria.stale',{value:'48 %'}) && cpuCard.classList.contains('sensor-stale') && cpuCard.querySelector('.critical-alert').textContent===t('alert.sensorsStale')", "a held gauge is badged and announced as stale");
            await Check("drawnLabels.includes('48%@#afb7c7') && drawnLabels.includes('73%@#afb7c7') && !drawnLabels.some(text=>/^(-1|null|—)%?@/.test(text))", "radar keeps held readings in the stale grey instead of negative, fabricated or blank values");
            await Check("vramUsedSub.textContent===num(1.9,1)+' / 32 '+GB && vramUsedSub.classList.contains('sensor-unavailable') && netPingSub.textContent==='124 ms' && netPingSub.classList.contains('sensor-unavailable')", "sub-metrics keep their last text, greyed");
            await Check("cardHistories.find(h=>h.id==='cpu-card').values.slice(-1)[0]===null && cardHistories.find(h=>h.id==='gpu-card').values.slice(-1)[0]===null", "history records the missing sample as a gap");

            // The same rule for the network, whose rates are read apart: it fell to an empty ring, a dash on the map and a zero in its history.
            await view.CoreWebView2.ExecuteScriptAsync(@"
                layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});
                window.netBefore={ring:netRing.style.strokeDashoffset,aria:netGaugeContainer.getAttribute('aria-valuenow'),node:telemetryNodes.net.value};
                const noRates=JSON.parse(JSON.stringify(lastTelemetry));noRates.network.lan=noRates.network.wifi=-1;updateDOM(noRates);finishRingTweens();");
            await Check("netBefore.node>0 && netRing.style.strokeDashoffset===netBefore.ring && telemetryNodes.net.value===netBefore.node && telemetryNodes.net.stale && netGaugeContainer.getAttribute('aria-valuenow')===netBefore.aria && netGaugeContainer.hasAttribute('aria-valuetext')", "unreadable network rates keep the last ring and map value, announced as stale");
            await Check("cardHistories.find(h=>h.id==='net-card').values.slice(-1)[0]===null", "unreadable network rates leave a gap in the history, not a zero");
            await Check("netCard.classList.contains('sensor-stale') && netCard.querySelector('.critical-alert').textContent===t('alert.sensorsStale')", "held network rates get the stale badge, like every other card");
            await view.CoreWebView2.ExecuteScriptAsync("lastValues.values.delete('net.total');updateDOM(noRates);");
            await Check("!netGaugeContainer.hasAttribute('aria-valuenow') && netGaugeContainer.getAttribute('aria-valuetext')===t('aria.unavailable')", "network rates never read are announced as unavailable, not 0 %");

            // A filled circle or a circular clip on the radar makes Chromium keep a four-sample copy of the whole canvas
            // (about 30 MB of graphics memory at 2560 x 1440): the discs are round pen tips.
            await view.CoreWebView2.ExecuteScriptAsync(@"
                layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});
                window.shapeCalls=0;window.discs=0;
                const realFill=ctx.fill,realClip=ctx.clip,realStroke=ctx.stroke;
                ctx.fill=function(...a){shapeCalls++;realFill.apply(this,a);};ctx.clip=function(...a){shapeCalls++;realClip.apply(this,a);};
                ctx.stroke=function(...a){if(this.lineCap==='round')discs++;realStroke.apply(this,a);};
                const packet=new DataPacket(telemetryNodes.cpu,'#bf5aff');packet.progress=0.5;packet.update(0);dataPackets.push(packet);
                spawnCoreSplash(telemetryNodes.npu.x,telemetryNodes.npu.y,'#bf5aff');
                redrawCanvas();delete ctx.fill;delete ctx.clip;delete ctx.stroke;dataPackets.length=0;coreParticles.length=0;redrawCanvas();");
            await Check("shapeCalls===0 && discs>=14 && logoLoaded && getComputedStyle(canvas).borderRadius==='0px'", "the radar draws its discs without a filled path, a clip or rounded canvas corners");
            // A square custom logo is still cut to a disc: opaque red inside, none of it in the corners of the square.
            await view.CoreWebView2.ExecuteScriptAsync(@"
                (()=>{const c=document.createElement('canvas');c.width=c.height=512;const g=c.getContext('2d');g.fillStyle='#ff0000';g.fillRect(0,0,512,512);setCenterLogo(c.toDataURL());})();");
            for (int i = 0; i < 50 && await view.CoreWebView2.ExecuteScriptAsync("logoLoaded") != "true"; i++) await Task.Delay(50);
            await Check(@"(()=>{redrawCanvas();const n=telemetryNodes.npu,r=n.radius-5;
                const at=(dx,dy)=>[...ctx.getImageData(Math.round((n.x+dx)*canvasDensity),Math.round((n.y+dy)*canvasDensity),1,1).data];
                const red=p=>p[0]>250&&p[1]<5&&p[2]<5&&p[3]>250;
                return red(at(0,0))&&red(at(r-3,0))&&red(at(0,3-r))&&!red(at(r*0.8,r*0.8))&&!red(at(-r*0.8,-r*0.8))&&!red(at(r+3,0));})()", "a square logo fills the center disc and nothing outside it");
            await view.CoreWebView2.ExecuteScriptAsync("setCenterLogo(null);");
            for (int i = 0; i < 50 && await view.CoreWebView2.ExecuteScriptAsync("logoLoaded") != "true"; i++) await Task.Delay(50);

            await view.CoreWebView2.ExecuteScriptAsync(@"
                layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});
                window.beforeExpiry={values:[...document.querySelectorAll('.gauge-value, .sub-metric .val')].map(v=>v.textContent).join('|'),
                    rings:[...document.querySelectorAll('.ring-fill')].map(r=>r.style.strokeDashoffset).join('|'),
                    nodes:telemetryNodeList.map(n=>n.value).join('|')};
                lastTelemetryReceived=performance.now()-7000;refreshTelemetryFreshness(true);");
            await Check("[...document.querySelectorAll('.gauge-value, .sub-metric .val')].map(v=>v.textContent).join('|')===beforeExpiry.values && [...document.querySelectorAll('.ring-fill')].map(r=>r.style.strokeDashoffset).join('|')===beforeExpiry.rings && telemetryNodeList.map(n=>n.value).join('|')===beforeExpiry.nodes && ![...document.querySelectorAll('.gauge-value')].some(v=>v.textContent==='—')", "expired stream keeps the last values on every card and on the radar");
            await Check("document.querySelectorAll('.sensor-stale').length===7 && [...document.querySelectorAll('.gauge-card .critical-alert')].every(b=>b.textContent===t('alert.dataExpired')) && telemetryNodeList.every(n=>n.stale) && [...document.querySelectorAll('[role=progressbar][aria-valuenow]')].every(g=>g.getAttribute('aria-valuetext')===t('aria.stale',{value:num(Number(g.getAttribute('aria-valuenow')))+' %'}))", "expired values are badged, greyed on the radar and announced as stale");

            // A long pause is not a telemetry outage: resume keeps the readings until the grace window ends.
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});telemetryExpired=false;lastTelemetryReceived=performance.now()-3600000;");
            Control(true);
            await Task.Delay(150);
            Control(false);
            await Task.Delay(200);
            await Check("document.querySelectorAll('.sensor-stale').length===0 && ![...document.querySelectorAll('.gauge-value')].some(v=>v.textContent==='—')", "resume after a long pause does not mark readings expired");
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});");
            await Check("document.querySelectorAll('.sensor-stale').length===0 && [...document.querySelectorAll('.critical-alert')].every(v=>v.textContent==='')", "fresh stream clears expired badges including disk and network");
            await Check("gpuVal.querySelector('span').textContent==='%' && gpuVal.textContent==='73%'", "recovered gauge restores both real value and unit");
            await Check("telemetryNodeList.every(n=>!n.stale) && ![...document.querySelectorAll('[role=progressbar]')].some(g=>g.hasAttribute('aria-valuetext'))", "fresh stream clears the stale radar and accessible values");

            // The test machine's own "Animation effects" setting must not decide the result
            // (CI runners on Windows Server have it off): pin motion to "allowed" here.
            await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"no-preference\"}]}");
            // One shared clock (24 Hz on mains): the logo rings step once per tick from script, with no CSS animation.
            // The layout fixture freezes the page; release it to observe live motion.
            const string spinnerState = "logoSpinners.map(s => s.element.style.transform).join(',')";
            const string countSpinnerSteps = @"new Promise(resolve => { const seen = []; const start = performance.now();
                const frame = () => { const value = " + spinnerState + @"; if (seen[seen.length - 1] !== value) seen.push(value);
                    if (performance.now() - start < 2000) requestAnimationFrame(frame); else resolve(seen.length - 1); };
                requestAnimationFrame(frame); })";
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});setRuntimeSuspended(false);endResumeSnap();");
            string steps = await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate",
                "{\"expression\":" + System.Text.Json.JsonSerializer.Serialize(countSpinnerSteps) + ",\"awaitPromise\":true,\"returnByValue\":true}");
            Console.WriteLine("SPINNER STEPS IN 2 S " + steps);
            int stepCount = int.Parse(System.Text.RegularExpressions.Regex.Match(steps, "\"value\":(\\d+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (stepCount < 20 || stepCount > 27) throw new InvalidOperationException("logo rings do not step at 12 Hz (" + stepCount + " steps in 2 s)");
            Console.WriteLine("PASS logo rings step at 12 Hz on the shared clock");
            await Check("document.getAnimations().filter(a => a.playState === 'running' && !(a instanceof CSSTransition)).length === 0", "no CSS animation runs at the display refresh rate");
            await view.CoreWebView2.ExecuteScriptAsync(@"window.ringWrites=0;const writeRing=window.writeRingOffset;
                window.writeRingOffset=function(ring,offset){if(ring===cpuRing)ringWrites++;writeRing(ring,offset);};
                window.ringStart=cpuRing.style.strokeDashoffset;setCircularProgress(cpuRing,20);
                window.barSteps=[];const bar=document.querySelector('.sub-progress-fill');window.testBar=bar;
                const writeBar=window.writeBarScale;window.writeBarScale=function(el,s){if(el===bar)barSteps.push(s);writeBar(el,s);};
                bar._nexusScaleTarget=undefined;setBarFill(bar,0);setBarFill(bar,90);");
            await Task.Delay(250);
            await Check("ringTweens.has(cpuRing) && ringTweens.has(testBar)", "rings and bars are still easing a quarter second after a new value");
            await Task.Delay(550);
            await Check("Math.abs(parseFloat(cpuRing.style.strokeDashoffset)-RING_CIRCUMFERENCE*0.8)<0.01 && ringWrites>=4 && ringWrites<=8 && ringTweens.size===0", "gauge rings ease to new values in 4 to 8 steps of the 12 Hz clock");
            await Check("barSteps.length>=4 && barSteps.length<=8 && barSteps[barSteps.length-1]===0.9 && getComputedStyle(testBar).transitionDuration.split(',').every(d=>parseFloat(d)===0)", "bars ease on the same clock and over the same time as the rings, without a CSS transition");
            await view.CoreWebView2.ExecuteScriptAsync("window.writeBarScale=writeBar;");
            await Check("physicsFpsInterval === 1000 / MOTION_FPS && MOTION_FPS === 12 && historyStepsActive()", "the shared clock runs at 12 Hz on mains, history lines glide");
            // Real samples arrive 905 to 1105 ms apart (host timer + collection): the line must keep
            // moving about one step per tick, never stopping on a late sample nor skipping on an early one.
            await Check(@"(()=>{const h=cardHistories.find(x=>x.id==='cpu-card');h.pending=0;h.speed=1;
                const gaps=[905,1105,1000,912,1097,950,1060,921,1083,1000,905,1105,1000,1040,960,905,1105];
                let t=0,next=0,arrived=0,prev=null,prevFrame=0,bad=0,ticks=0;lastHistoryStamp=0;
                for(let tick=0;tick<220;tick++){const now=tick*1000/12;
                    while(arrived<gaps.length&&next<=now){pushCardHistory('cpu-card',50);arrived++;next+=gaps[arrived-1];}
                    if(arrived>=gaps.length)break;const frame=now+(tick%5===0?16.7:0);stepHistories(frame);const shown=arrived*HISTORY_STEPS-h.pending;
                    if(prev!==null&&tick>24){ticks++;const speed=(shown-prev)/((frame-prevFrame)/(1000/12));if(speed<0.88||speed>1.12)bad++;}prev=shown;prevFrame=frame;}
                return ticks>150&&bad===0&&h.pending<=2*HISTORY_STEPS;})()", "history lines keep a steady speed when samples arrive 905 to 1105 ms apart and ticks land a display frame late");
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal',battery:{present:true,percent:60,ac:false,rateW:-9,minutesLeft:90}});");
            await Check("physicsFpsInterval === 1000 / MOTION_FPS_ECONOMY && MOTION_FPS_ECONOMY === 12", "the shared clock keeps 12 Hz on battery");
            await Check("HISTORY_STEPS === 12 && !historyStepsActive() && cardHistories.filter(h => !document.getElementById(h.id).classList.contains('card-hidden')).every(h => parseFloat(h.svg.style.transform.slice(11)) === 0)", "on battery the history lines jump once a second, without steps");
            await view.CoreWebView2.ExecuteScriptAsync("window.writeRingOffset=writeRing;");

            // Windows energy saver holds the logo rings still while visible, and releases them when it ends.
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal',energySaver:true});setRuntimeSuspended(false);window.spinHeld=" + spinnerState + ";");
            await Task.Delay(600);
            await Check("document.body.classList.contains('energy-saver') && !runtimeSuspended && " + spinnerState + "===spinHeld", "energy saver holds the logo rings still");
            await Check("physicsFpsInterval === 1000 / MOTION_FPS_ECONOMY", "the shared clock keeps 12 Hz under energy saver");
            await Check("gpuVal.textContent==='73%' && clockTimer !== 0", "energy saver keeps values and clock live");
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});setRuntimeSuspended(false);window.spinHeld=" + spinnerState + ";");
            await Task.Delay(600);
            await Check("!document.body.classList.contains('energy-saver') && " + spinnerState + "!==spinHeld", "leaving energy saver turns the logo rings again");

            // Windows "Animation effects" off (prefers-reduced-motion): hold decorative motion like energy saver.
            await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"reduce\"}]}");
            await Task.Delay(100);
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});setRuntimeSuspended(false);endResumeSnap();window.spinHeld=" + spinnerState + ";");
            await Task.Delay(600);
            await Check("reducedMotionQuery.matches && !runtimeSuspended && " + spinnerState + "===spinHeld", "reduced motion holds the logo rings still");
            await Check("(setCircularProgress(cpuRing,10), Math.abs(parseFloat(cpuRing.style.strokeDashoffset)-RING_CIRCUMFERENCE*0.9)<0.01) && getComputedStyle(igpuVramBar).transitionDuration==='0s'", "reduced motion shows new gauge values at once");
            await Check("gpuVal.textContent==='73%' && clockTimer !== 0", "reduced motion keeps values and clock live");
            await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"no-preference\"}]}");
            await Task.Delay(100);
            await view.CoreWebView2.ExecuteScriptAsync("window.spinHeld=" + spinnerState + ";");
            await Task.Delay(600);
            await Check("!reducedMotionQuery.matches && " + spinnerState + "!==spinHeld", "restoring animation effects turns the logo rings again");

            // High-density displays: the radar backing store follows devicePixelRatio (capped at 2).
            await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", "{\"width\":1920,\"height\":1080,\"deviceScaleFactor\":1.5,\"mobile\":false}");
            await Task.Delay(400);
            await Check("Math.abs(canvasDensity-Math.max(1,1.5*canvas.getBoundingClientRect().width/width))<0.02 && canvasDensity>1.3 && canvas.width===Math.round(width*canvasDensity) && telemetryNodes.cpu.offscreenCanvas.width===Math.ceil(76*canvasDensity) && bgCanvas && bgCanvas.width===canvas.width", "radar is drawn at 1.5x density on a 150 % display");
            await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", "{\"width\":1900,\"height\":1060,\"deviceScaleFactor\":3,\"mobile\":false}");
            await Task.Delay(400);
            await Check("Math.abs(canvasDensity-Math.max(1,2*canvas.getBoundingClientRect().width/width))<0.02 && canvas.width===Math.round(width*canvasDensity)", "radar density is capped at 2x");
            await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride", "{}");
            await Task.Delay(400);
            // Center logo from the host settings: custom image, unreadable image fallback, then the brand logo again.
            const string pixel = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
            view.CoreWebView2.PostWebMessageAsJson("{\"control\":\"SETTINGS\",\"logo\":\"" + pixel + "\"}");
            await Task.Delay(300);
            await Check("logoImg.getAttribute('src').startsWith('data:image/png') && logoLoaded", "custom center logo replaces the brand logo");
            view.CoreWebView2.PostWebMessageAsJson("{\"control\":\"SETTINGS\",\"logo\":\"data:image/png;base64,AAAA\"}");
            await Task.Delay(300);
            await Check("logoImg.getAttribute('src') === DEFAULT_LOGO && logoLoaded", "unreadable custom logo falls back to the brand logo");
            view.CoreWebView2.PostWebMessageAsJson("{\"control\":\"SETTINGS\",\"logo\":\"javascript:alert(1)\"}");
            await Task.Delay(200);
            await Check("logoImg.getAttribute('src') === DEFAULT_LOGO", "only image data URLs are accepted as logo");
            view.CoreWebView2.PostWebMessageAsJson("{\"control\":\"SETTINGS\",\"logo\":\"" + pixel + "\"}");
            await Task.Delay(300);
            view.CoreWebView2.PostWebMessageAsJson("{\"control\":\"SETTINGS\",\"logo\":null}");
            await Task.Delay(300);
            await Check("logoImg.getAttribute('src') === DEFAULT_LOGO && logoLoaded", "reset restores the brand logo");
            // Multi-monitor: the host LAYOUT message keeps the cockpit on the primary monitor.
            await view.CoreWebView2.ExecuteScriptAsync("window.singleRect = JSON.stringify(document.querySelector('.dashboard').getBoundingClientRect());");
            view.CoreWebView2.PostWebMessageAsJson("{\"control\":\"LAYOUT\",\"window\":{\"w\":2560,\"h\":800},\"primary\":{\"x\":1280,\"y\":0,\"w\":1280,\"h\":800}}");
            await Task.Delay(300);
            await Check("(() => { const d = document.querySelector('.dashboard').getBoundingClientRect(), x = innerWidth / 2; return d.left >= x - 1 && d.right <= innerWidth + 1 && d.top >= 0 && d.bottom <= innerHeight + 1; })()", "dashboard stays inside the primary monitor rectangle");
            await Check("(() => { const b = document.querySelector('.cosmos-bg').getBoundingClientRect(); return b.left === 0 && b.top === 0 && b.width === innerWidth && b.height === innerHeight; })()", "background still covers every monitor");
            await Check("getComputedStyle(document.querySelector('.workspace')).gridTemplateColumns.split(' ').length === 2", "a narrow primary monitor gets the portrait layout");
            await Check("(() => { const p = document.querySelector('.remote-sub-panel').getBoundingClientRect(); return lastRemoteBoundsMsg === 'BOUNDS:' + Math.round(p.left) + ',' + Math.round(p.top) + ',' + Math.round(p.right) + ',' + Math.round(p.bottom) + ',' + (devicePixelRatio || 1).toFixed(4); })()", "power panel bounds follow the moved cockpit");
            view.CoreWebView2.PostWebMessageAsJson("{\"control\":\"LAYOUT\",\"window\":{\"w\":2560,\"h\":1600},\"primary\":{\"x\":0,\"y\":0,\"w\":2560,\"h\":1600}}");
            await Task.Delay(300);
            await Check("JSON.stringify(document.querySelector('.dashboard').getBoundingClientRect()) === singleRect && document.querySelector('.layout-frame').style.width === ''", "single monitor layout is the unchanged full-window layout");
            // 60 s history behind each card: drawn under the content, gaps for missing readings, clamped values.
            await Check("document.querySelectorAll('.gauge-card > svg.history-line').length === 7 && [...document.querySelectorAll('.history-line')].every(s => getComputedStyle(s).zIndex === '-1' && getComputedStyle(s).pointerEvents === 'none')", "every card has a history line behind its content");
            await Check("cardHistories.every(h => h.values.length > 0 && h.values.length <= HISTORY_LENGTH + 2)", "history keeps 60 samples shown plus the two sliding out");
            await Check("historyPaths([10, null, 20, 30]).line.split('M').length - 1 === 2 && historyPaths([null, null]).line === ''", "missing readings break the line instead of drawing zero");
            await Check("historyPaths([150]).line === 'M59 8.0' && historyPaths([-5]).line === 'M59 100.0'", "history values are clamped to the card");
            await Check("historyPaths(Array(HISTORY_LENGTH + 2).fill(50)).line.split('M').length - 1 === 1 && historyPaths(Array(HISTORY_LENGTH + 2).fill(50)).line.startsWith('M-2 54.0L-1 54.0L0 ')", "the oldest samples, left of the card, stay joined to the line");
            await Check("cspViolations.length === 0", "page runs under its Content-Security-Policy without blocked content");
            // Battery line and NPU client (real fields from the host).
            await Check("formatBattery({present:true,percent:73,ac:false,rateW:-12.4,minutesLeft:135}) === t('battery.status',{pct:73,source:t('battery.dc')}) + ' · ' + num(12.4,1) + ' W · ' + t('battery.left',{time:'2 H 15'})", "battery on discharge shows power and time left");
            await Check("formatBattery({present:true,percent:82,ac:true,rateW:25.3,minutesLeft:-1}) === t('battery.status',{pct:82,source:t('battery.charging')}) + ' · ' + num(25.3,1) + ' W'", "charging battery shows charging power");
            await Check("formatBattery({present:true,percent:100,ac:true,rateW:null,minutesLeft:-1}) === t('battery.status',{pct:100,source:t('battery.ac')})", "full battery on mains shows no invented power");
            await Check("formatBattery({present:true,percent:50,ac:false,rateW:-8,minutesLeft:42}).endsWith(t('battery.left',{time:'42 MIN'}))", "short remaining time is in minutes");
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});");
            // Busiest process: same label, same slot (last of the 2x2 grid) and "name measure" form on every card.
            await view.CoreWebView2.ExecuteScriptAsync("window.topShown = (el, name, measure) => { const text = el.textContent, part = text.slice(0, -(measure.length + 1)).replace('…', ''); return text.endsWith(' ' + measure) && part.length >= 4 && name.startsWith(part) && el.scrollWidth <= el.parentElement.clientWidth + 1; };");
            await Check("topShown(npuTopProcSub, 'Studio Effects', '42 %')", "NPU card shows its busiest client process and its share, shortened to fit");
            await Check("topShown(igpuTopProcSub, 'WebView2', '30 %') && topShown(gpuTopProcSub, 'Cyberpunk2077', '71 %')", "iGPU and GPU cards show their busiest client process and its share");
            await Check("topShown(cpuTopProcSub, t('process.windowsApp'), '19 %') && topShown(ramTopProcSub, t('process.windowsApp'), num(12, 1) + ' ' + GB)", "CPU and RAM cards use the same name + measure form");
            await Check("[cpuTopProcSub, igpuTopProcSub, npuTopProcSub, gpuTopProcSub, ramTopProcSub].every(el => { const slot = el.parentElement, slots = [...slot.parentElement.querySelectorAll(':scope > .sub-metric')]; return slots[slots.length - 1] === slot && slot.querySelector('.lbl').dataset.i18n === 'label.topProcess'; })", "busiest process is the last reading of every card, under the same label");
            await Check("setAdapterTopProcess(gpuTopProcSub, {name: '', pct: 0}) === undefined && gpuTopProcSub.textContent === t('adapter.idle')", "idle adapter shows the idle word without a measure");
            await Check("specGpuName.textContent.endsWith('· 2875 MHz')", "GPU card title shows the live graphics clock");
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'stale'});");
            await Check("!specGpuName.textContent.includes('MHz')", "a stale GPU clock is not shown in the title");
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});");
            // A discrete GPU put to sleep by Windows is not a fault.
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'asleep'});");
            await Check("gpuTempSub.textContent===t('state.asleep') && gpuCoreSub.textContent===t('state.asleep') && !gpuTempSub.classList.contains('sensor-unavailable') && !gpuCard.classList.contains('sensor-stale') && gpuCard.querySelector('.critical-alert').textContent==='' && gpuVal.textContent==='0%'", "a sleeping GPU says so, without a fault badge or its old values");
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});");
            // The RAM node moves with the memory, not with its level.
            await Check("(()=>{lastMemoryUsedGb=null;return memoryActivity(20,32)===0 && memoryActivity(20,32)===0 && memoryActivity(20.1,32)===0 && Math.abs(memoryActivity(21.1,32)-62.5)<=1 && memoryActivity(15,32)===100 && memoryActivity(NaN,32)===0 && (lastMemoryUsedGb=null,memoryActivity(3.949,7.8)===0) && memoryActivity(3.951,7.8)===0;})()", "RAM activity follows the change of the memory in use");
            await Check("(()=>{const feed=used=>{const s=JSON.parse(JSON.stringify(lastTelemetry));s.ram.usedMb=used*1024;s.ram.usedGb=used;s.ram.availableGb='64';dataPackets.length=0;delete lastPacketNodeTime.ram;updateDOM(s);return dataPackets.filter(p=>p.source===telemetryNodes.ram).length;};feed('64');const still=feed('64'),angle=telemetryNodes.ram.rotAngle;setRuntimeSuspended(false);lastPhysicsTime=0;isCanvasLoopRunning=true;needsRender=true;tickPhysics(performance.now()+1000,false);const held=telemetryNodes.ram.rotAngle===angle;setRuntimeSuspended(true);return still===0 && held && feed('70')>0;})()", "at rest the RAM node sends no packet and its ticks stand still; a change wakes it");
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});");
            // Cards and map nodes say the same thing.
            await Check("telemetryNodes.ram.value === 72 && telemetryNodes.ram.desc === t('node.ramUsed')", "RAM node shows the memory in use of the RAM ring");
            await Check("ssdFreeSub.textContent === num(2.4, 1) + ' / ' + num(3.6, 1) + ' ' + TB && ssdFreeSub.parentElement.querySelector('.lbl').textContent === t('label.diskSpace')", "SSD card text shows the space used, like its ring");
            await Check("telemetryNodes.net.value === 97 && telemetryNodes.net.suffix === '%' && telemetryNodes.net.desc === t('node.linkUsage') && telemetryNodes.ram.desc === t('node.ramUsed')", "network node shows the link utilization (received + sent over the link speed reported by Windows)");
            await Check("cpuTempSub.parentElement.querySelector('.lbl').textContent === t('label.coreTypes') && cpuTempSub.textContent === '62 % / 21 %' && cpuFreqSub.parentElement.querySelector('.lbl').textContent === t('label.thermalZone') && cpuFreqSub.textContent === num(65) + ' °C' && cpuProcThreadsSub.textContent === num(5.7) + ' GHz'", "P / E core loads, the ACPI temperature beside them, the clock below");
            await Check("(() => { const s = JSON.parse(JSON.stringify(lastTelemetry)); s.cpu.pCoreUtilization = s.cpu.eCoreUtilization = -1; s.cpu.cores = 8; s.cpu.logical = 16; updateDOM(s); const ok = cpuTempSub.parentElement.querySelector('.lbl').textContent === t('label.coresThreads') && cpuTempSub.textContent === '8 / 16'; return ok; })()", "a processor without P and E cores shows cores / threads"); 
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'integrated',plans:4,dpr:1,state:'normal'});");
            await Check("cpuFreqSub.parentElement.querySelector('.lbl').textContent === t('label.clockSpeed') && cpuProcThreadsSub.parentElement.querySelector('.lbl').textContent === t('label.procThreads')", "without an ACPI zone the CPU card keeps clock and processes / threads");
            await Check("vramUsedSub.textContent===num(1.9,1)+' / 32 '+GB && igpuVideoSub.textContent==='24 %' && igpuHybridSub.textContent===t('state.on') && gpuTempSub.textContent===num(76)+' °C · 64 %'", "iGPU card says whether hybrid rendering is on; the GPU card shows its fans beside its temperature");
            await Check("[...document.querySelectorAll('.gauge-card .card-sub-metrics')].every(grid => grid.querySelectorAll(':scope > .sub-metric').length === 4)", "every card has exactly four readings");
            await Check("ramUsedSub.textContent==='92 / 128 '+GB && ramCompressedSub.textContent===num(1.5,1)+' '+GB && topShown(ramAverageSub, 'Cyberpunk2077', num(18,1)+' '+GB)", "RAM card shows memory in use / usable, the compressed memory and the busiest application over 10 minutes");
            await Check("telemetryNodes.ssd.value===58 && telemetryNodes.ssd.suffix==='%' && telemetryNodes.ssd.desc===t('node.diskActiveTime')", "SSD node shows the active time, as Task Manager");
            await Check("specCpuName.textContent==='CPU Core Ultra 9 285K' && specGpuName.textContent==='GPU RTX 5090 · 2875 MHz' && specVramName.textContent==='iGPU Intel' && specRamName.textContent==='RAM DDR5 · 6400 MT/s' && specSsdName.textContent==='SSD Samsung 990 PRO · 48 °C'", "card titles are short: kind, model, live clock or temperature");
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal',disks:3});");
            await Check("diskCardViews.length===3 && [...document.querySelectorAll('.gauge-card[id^=ssd-card]')].filter(c=>!c.classList.contains('card-hidden')).map(c=>c.querySelector('.gauge-label').textContent).join('|')==='SSD Samsung 990 PRO · 48 °C|SSD WD BLACK SN850X · 41 °C|HDD ST8000DM004-2U9188 · 36 °C' && document.getElementById('ssd-val-3').textContent==='91%'", "one card per fixed disk, the system disk first, hard disks named HDD");
            await Check("telemetryNodes.ssd2.visible !== false && telemetryNodes.ssd2.label === 'SSD D:' && telemetryNodes.ssd2.value === 12 && telemetryNodes.ssd3.label === 'HDD E:' && telemetryNodes.ssd3.value === 3", "every disk card has its node in the map, with its active time");
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});");
            await Check("document.querySelectorAll('.gauge-card[id^=ssd-card]:not(.card-hidden)').length===1 && telemetryNodes.ssd2.visible === false && telemetryNodes.ssd3.visible === false", "a disk that goes away hides its card and its node");
            // Disks that appear need a smaller diagram on a small panel: the radar kept its scale until the next resize.
            await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", "{\"width\":900,\"height\":600,\"deviceScaleFactor\":1,\"mobile\":false}");
            await Task.Delay(300);
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,disks:1});");
            await Task.Delay(300);
            await view.CoreWebView2.ExecuteScriptAsync(@"window.oneDisk=width;layoutFixture({hardware:'full',plans:4,dpr:1,disks:3});window.threeDisks=width;
                window.neededBefore=getTelemetryMinimumSize();resizeCanvas();");
            await Check("threeDisks===width && threeDisks>oneDisk && Math.min(threeDisks,height)>=neededBefore-1", "the radar is scaled for its new nodes as soon as they appear");
            await view.CoreWebView2.ExecuteScriptAsync("layoutFixture({hardware:'full',plans:4,dpr:1,disks:1});");
            await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride", "{}");
            await Task.Delay(300);
            await Check("(() => { const s = JSON.parse(JSON.stringify(lastTelemetry)); s.network.lan = 40; s.network.wifi = 21; updateDOM(s); return telemetryNodes.net.value === 1; })()", "network link utilization below 1 % reads 1 % (61 KB/s on 2.5 Gb/s)");
            await Check("new Set([...document.querySelectorAll('.gauge-card .gauge-label')].filter(e=>e.getClientRects().length).map(e=>getComputedStyle(e).fontSize)).size===1", "every card title has the same size");
            await Check("formatCacheSize('24.0 Mo') === (NexusI18n.lang === 'fr' ? '24,0 Mo' : '24.0 MB') && formatCacheSize('2.5 Mo') === (NexusI18n.lang === 'fr' ? '2,5 Mo' : '2.5 MB')",
                "CPU cache sizes follow the interface language");

            // Clicks forwarded to the real renderer, as the mouse hook posts them (Lively #3322: a forwarded press
            // left without its release, and the focus kept by Chrome_WidgetWin_1).
            await view.CoreWebView2.ExecuteScriptAsync(@"layoutFixture({hardware:'full',plans:4,dpr:1,state:'normal'});
                window.pressLog=[];window.planRequests=[];window.setPowerPlan=guid=>planRequests.push(guid);
                for(const type of ['mousedown','mouseup','click'])document.addEventListener(type,e=>{const b=e.target.closest&&e.target.closest('.remote-btn');pressLog.push(type+':'+(b?b.dataset.guid:'-'));},true);
                window.pressButton=[...powerPlansContainer.children].find(b=>!b.classList.contains('active'));");
            string spot = await view.CoreWebView2.ExecuteScriptAsync("(()=>{const r=pressButton.getBoundingClientRect(),x=r.left+r.width/2,y=r.top+r.height/2;return document.elementFromPoint(x,y).closest('.remote-btn')===pressButton?Math.round(x*devicePixelRatio)+','+Math.round(y*devicePixelRatio):'';})()");
            string[] parts = spot.Trim('"').Split(',');
            if (parts.Length != 2) throw new InvalidOperationException("no power plan button to press (" + spot + ")");
            var button = new Point(int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
            IntPtr render = RenderWindow();
            if (render == IntPtr.Zero) throw new InvalidOperationException("Chrome_RenderWidgetHostHWND not found");
            const string pressed = "pressButton.dataset.guid";
            Forward(render, button, 0x201);
            Forward(render, button, 0x202);
            await Task.Delay(300);
            await Check("pressLog.join()===['mousedown','mouseup','click'].map(t=>t+':'+" + pressed + ").join() && planRequests.join()===" + pressed, "a forwarded press and release on a power plan is one click on it");
            CheckInputStaysWithTheUser("a forwarded click leaves foreground, focus and capture where they were");

            // Another window takes the foreground while the button is down: the release comes from wherever the
            // pointer is by then, here outside the page.
            await view.CoreWebView2.ExecuteScriptAsync("pressLog.length=0;planRequests.length=0;");
            Forward(render, button, 0x201);
            await Task.Delay(150);
            await Check("pressLog.join()==='mousedown:'+" + pressed + " && pressButton.matches(':active')", "a forwarded press holds the button down");
            Forward(render, new Point(-1, -1), 0x202);
            await Task.Delay(300);
            Console.WriteLine("EVENTS " + await view.CoreWebView2.ExecuteScriptAsync("pressLog.join()"));
            await Check("pressLog.filter(e=>e.startsWith('mouseup')).length===1 && !pressLog.some(e=>e.startsWith('click:')&&e!=='click:-') && planRequests.length===0", "a release outside the page ends the press without a click on the plan");
            await Check("!document.querySelector('.remote-btn:active')", "no button stays pressed after the late release");
            CheckInputStaysWithTheUser("a press released elsewhere leaves foreground, focus and capture where they were");
            Forward(render, button, 0x201);
            Forward(render, button, 0x202);
            await Task.Delay(300);
            await Check("planRequests.join()===" + pressed, "the next click on the panel works at once");

            await Check("npuTitle('Intel(R) AI Boost')==='NPU AI Boost' && npuTitle('NPU Compute Accelerator Device')==='NPU' && npuTitle('Snapdragon(R) X Elite - X1E80100 - Qualcomm(R) Hexagon(TM) NPU')==='NPU Hexagon'", "NPU titles stay short for every maker");

            await GraphicsLoss(environment);
            exitCode = 0;
        }
        catch (Exception error) { Console.Error.WriteLine("FAIL " + error); }
        finally { Close(); }
    }
}
