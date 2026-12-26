// Win32 calls of compare_wallpapers.ps1 (loaded with Add-Type). Nothing here simulates keyboard or mouse input.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace WallpaperBench
{
    public sealed class ProcessSample
    {
        public int Pid, ParentPid, SessionId;
        public string Name = "";
        public long CreateTime, CpuTime, PrivateWorkingSet, PrivateCommit;
        public ulong Cycles;
        public string Key { get { return Pid + ":" + CreateTime; } }
    }

    public sealed class WindowInfo
    {
        public long Handle;
        public int Pid, ExStyle, Left, Top, Width, Height, PixelsOnScreen;
        public string Class = "", Title = "", Placement = "";
        public bool Minimized, Maximized, Cloaked, SeeThrough;
    }

    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint Size, Time; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        delegate bool EnumProc(IntPtr window, IntPtr data);

        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int kind, IntPtr buffer, int size, out int needed);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint state);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string windowClass, string title);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out RECT rect);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder text, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int InternalGetWindowText(IntPtr window, StringBuilder text, int size);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr window, out uint color, out byte alpha, out uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr window, byte[] placement);
        [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr window, byte[] placement);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(int action, int param, StringBuilder value, int update);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(int action, int param, string value, int update);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr OpenInputDesktop(int flags, bool inherit, int access);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr obj, int index, StringBuilder value, int size, out int needed);

        static void PhysicalPixels() { SetThreadDpiAwarenessContext(new IntPtr(-4)); }

        // ---- User presence -------------------------------------------------------------------------------------
        public static uint LastInput()
        {
            var info = new LASTINPUTINFO { Size = 8 };
            if (!GetLastInputInfo(ref info)) throw new InvalidOperationException("GetLastInputInfo failed.");
            return info.Time;
        }
        public static double IdleSeconds() { return unchecked((uint)Environment.TickCount - LastInput()) / 1000.0; }

        // The lock screen, UAC and the screen saver live on another desktop than "Default".
        public static bool OnUserDesktop()
        {
            IntPtr desktop = OpenInputDesktop(0, false, 1);
            if (desktop == IntPtr.Zero) return false;
            try
            {
                int needed;
                var name = new StringBuilder(256);
                return GetUserObjectInformation(desktop, 2, name, 512, out needed) && name.ToString() == "Default";
            }
            finally { CloseDesktop(desktop); }
        }

        static volatile bool inputSeen;
        static Thread watcher;
        static volatile bool watching;
        // Polls every 50 ms and removes the cover at once: the script itself may be busy in a slow counter query.
        public static void StartWatch()
        {
            StopWatch();
            uint reference = LastInput();
            inputSeen = false; watching = true;
            watcher = new Thread(delegate ()
            {
                while (watching)
                {
                    if (LastInput() != reference) { inputSeen = true; HideCover(); return; }
                    Thread.Sleep(50);
                }
            }) { IsBackground = true };
            watcher.Start();
        }
        public static bool InputSeen { get { return inputSeen; } }
        public static void StopWatch() { watching = false; if (watcher != null) watcher.Join(1000); watcher = null; }

        // ---- Display -------------------------------------------------------------------------------------------
        delegate int PowerCallback(IntPtr context, int type, IntPtr setting);
        [StructLayout(LayoutKind.Sequential)] struct PowerSubscription { public PowerCallback Callback; public IntPtr Context; }
        [DllImport("powrprof.dll")] static extern int PowerSettingRegisterNotification(ref Guid setting, int flags, ref PowerSubscription recipient, out IntPtr registration);
        static readonly Guid ConsoleDisplayState = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
        static readonly ManualResetEvent displayKnown = new ManualResetEvent(false);
        static PowerSubscription displaySubscription; // Kept: Windows calls it for the whole life of the process.
        static IntPtr displayRegistration;
        static volatile int displayState = -1;
        static int OnPowerSetting(IntPtr context, int type, IntPtr setting)
        {
            // POWERBROADCAST_SETTING: GUID, data length, data.
            if (type == 0x8013 && setting != IntPtr.Zero && Marshal.ReadInt32(setting, 16) >= 4) { displayState = Marshal.ReadInt32(setting, 20); displayKnown.Set(); }
            return 0;
        }
        // 0 off, 1 on, 2 dimmed. Only listens: nothing here lights the screen. Windows sends the current state at registration.
        public static int DisplayState()
        {
            if (displayRegistration == IntPtr.Zero)
            {
                displaySubscription = new PowerSubscription { Callback = OnPowerSetting };
                var setting = ConsoleDisplayState;
                int error = PowerSettingRegisterNotification(ref setting, 2, ref displaySubscription, out displayRegistration); // DEVICE_NOTIFY_CALLBACK
                if (error != 0) throw new InvalidOperationException("The display state cannot be read: error " + error + ".");
            }
            if (!displayKnown.WaitOne(5000)) throw new InvalidOperationException("Windows did not give the display state.");
            return displayState;
        }

        // ES_CONTINUOUS | ES_SYSTEM_REQUIRED, and ES_DISPLAY_REQUIRED when asked; no power setting changes.
        // The request lasts as long as the thread that made it, hence a thread of its own.
        public static void KeepAwake(bool on, bool display)
        {
            if (awake != null) { awake.Set(); awake = null; }
            if (!on) return;
            var release = awake = new ManualResetEvent(false);
            new Thread(delegate () { SetThreadExecutionState(display ? 0x80000003 : 0x80000001); release.WaitOne(); SetThreadExecutionState(0x80000000); }) { IsBackground = true }.Start();
        }
        static ManualResetEvent awake;

        // ---- Counters ------------------------------------------------------------------------------------------
        // One system call gives every process, protected ones included, without administrator rights.
        public static ProcessSample[] Processes()
        {
            int size = 1 << 20;
            while (true)
            {
                IntPtr buffer = Marshal.AllocHGlobal(size);
                try
                {
                    int needed;
                    int status = NtQuerySystemInformation(5, buffer, size, out needed);
                    if (status == unchecked((int)0xC0000004)) { size = Math.Max(size * 2, needed + 65536); continue; }
                    if (status != 0) throw new InvalidOperationException("NtQuerySystemInformation: 0x" + status.ToString("X8"));
                    var list = new List<ProcessSample>();
                    IntPtr p = buffer;
                    while (true)
                    {
                        int length = Marshal.ReadInt16(p, 56);
                        IntPtr name = Marshal.ReadIntPtr(p, 64);
                        list.Add(new ProcessSample
                        {
                            PrivateWorkingSet = Marshal.ReadInt64(p, 8),
                            Cycles = unchecked((ulong)Marshal.ReadInt64(p, 24)),
                            CreateTime = Marshal.ReadInt64(p, 32),
                            CpuTime = Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48),
                            Name = name == IntPtr.Zero ? "Idle" : Marshal.PtrToStringUni(name, length / 2),
                            Pid = (int)Marshal.ReadInt64(p, 80),
                            ParentPid = (int)Marshal.ReadInt64(p, 88),
                            SessionId = Marshal.ReadInt32(p, 100),
                            PrivateCommit = Marshal.ReadInt64(p, 200)
                        });
                        int next = Marshal.ReadInt32(p, 0);
                        if (next == 0) return list.ToArray();
                        p = IntPtr.Add(p, next);
                    }
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
        }

        // Busy time of all processors together, in 100 ns units.
        public static long BusyTime()
        {
            long idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) throw new InvalidOperationException("GetSystemTimes failed.");
            return kernel + user - idle;
        }

        [DllImport("nvml.dll")] static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetCount_v2(out uint count);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport("nvml.dll", CharSet = CharSet.Ansi)] static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint size);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);
        static IntPtr card;
        // NVIDIA driver library, in process: no nvidia-smi started during a measurement. False on another brand.
        public static bool OpenCard(string adapterName)
        {
            try
            {
                uint count;
                if (nvmlInit_v2() != 0 || nvmlDeviceGetCount_v2(out count) != 0) return false;
                for (uint i = 0; i < count; i++)
                {
                    IntPtr device;
                    var name = new StringBuilder(96);
                    if (nvmlDeviceGetHandleByIndex_v2(i, out device) == 0 && nvmlDeviceGetName(device, name, 96) == 0 &&
                        name.ToString() == adapterName) { card = device; return true; }
                }
            }
            catch (DllNotFoundException) { }
            return false;
        }
        public static double Watts()
        {
            uint milliwatts;
            return card != IntPtr.Zero && nvmlDeviceGetPowerUsage(card, out milliwatts) == 0 ? milliwatts / 1000.0 : double.NaN;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int state, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid id, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        }
        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float peak); }
        // Loudness of the default output right now: a film watched without touching anything is not an absence.
        public static float SoundLevel()
        {
            IMMDevice device;
            if (((IMMDeviceEnumerator)new DeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out device) != 0) return 0;
            var id = typeof(IAudioMeterInformation).GUID;
            object meter; float peak;
            return device.Activate(ref id, 23, IntPtr.Zero, out meter) == 0 &&
                ((IAudioMeterInformation)meter).GetPeakValue(out peak) == 0 ? peak : 0;
        }

        // ---- Windows -------------------------------------------------------------------------------------------
        static WindowInfo Describe(IntPtr window)
        {
            var info = new WindowInfo { Handle = window.ToInt64() };
            RECT rect; int cloaked;
            GetWindowThreadProcessId(window, out info.Pid);
            GetWindowRect(window, out rect);
            info.Left = rect.Left; info.Top = rect.Top; info.Width = rect.Right - rect.Left; info.Height = rect.Bottom - rect.Top;
            Rectangle shown = Rectangle.Intersect(SystemInformation.VirtualScreen, Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom));
            info.PixelsOnScreen = shown.Width * shown.Height;
            info.ExStyle = GetWindowLong(window, -20);
            info.Minimized = IsIconic(window); info.Maximized = IsZoomed(window);
            info.Cloaked = DwmGetWindowAttribute(window, 14, out cloaked, 4) == 0 && cloaked != 0;
            // Click-through and per-pixel transparent overlays do not hide the desktop (same rule as NexusWpp).
            uint color, flags; byte alpha;
            info.SeeThrough = (info.ExStyle & 0x20) != 0 || ((info.ExStyle & 0x80000) != 0 &&
                (!GetLayeredWindowAttributes(window, out color, out alpha, out flags) || (flags & 1) != 0 || (flags & 2) == 0 || alpha != 255));
            var text = new StringBuilder(256);
            GetClassName(window, text, 256); info.Class = text.ToString();
            text.Clear(); InternalGetWindowText(window, text, 256); info.Title = text.ToString();
            var placement = new byte[44]; placement[0] = 44;
            if (GetWindowPlacement(window, placement)) info.Placement = Convert.ToBase64String(placement);
            return info;
        }

        // Visible top-level windows, front to back.
        public static WindowInfo[] Windows()
        {
            PhysicalPixels();
            var list = new List<WindowInfo>();
            EnumWindows(delegate (IntPtr window, IntPtr data) { if (IsWindowVisible(window)) list.Add(Describe(window)); return true; }, IntPtr.Zero);
            return list.ToArray();
        }

        // Notification pop-ups on screen. EnumWindows leaves out the windows Windows draws above all others: only a search
        // by class finds them. The title is translated, so the owner process identifies them.
        public static WindowInfo[] Toasts(string processName)
        {
            PhysicalPixels();
            for (int attempt = 0; ; attempt++)
            {
                var list = new List<WindowInfo>();
                IntPtr window = IntPtr.Zero;
                while ((window = FindWindowEx(IntPtr.Zero, window, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero)
                {
                    if (!IsWindowVisible(window)) continue;
                    var info = Describe(window);
                    if (info.Cloaked || info.PixelsOnScreen < 2500) continue;
                    try { using (var owner = System.Diagnostics.Process.GetProcessById(info.Pid)) if (owner.ProcessName == processName) list.Add(info); }
                    catch (ArgumentException) { } catch (InvalidOperationException) { } // Closed meanwhile.
                }
                // A window destroyed during the search ends it early (ERROR_INVALID_WINDOW_HANDLE): search again.
                if (Marshal.GetLastWin32Error() != 1400 || attempt == 3) return list.ToArray();
            }
        }

        // Visible windows placed inside the desktop layers: where a live wallpaper draws.
        public static WindowInfo[] DesktopChildren()
        {
            PhysicalPixels();
            var list = new List<WindowInfo>();
            EnumWindows(delegate (IntPtr window, IntPtr data)
            {
                var name = new StringBuilder(64);
                GetClassName(window, name, 64);
                if (name.ToString() == "Progman" || name.ToString() == "WorkerW")
                    EnumChildWindows(window, delegate (IntPtr child, IntPtr unused) { if (IsWindowVisible(child)) list.Add(Describe(child)); return true; }, IntPtr.Zero);
                return true;
            }, IntPtr.Zero);
            return list.ToArray();
        }

        static bool Same(long handle, int pid, string windowClass)
        {
            var window = new IntPtr(handle);
            if (!IsWindow(window)) return false;
            int owner; var name = new StringBuilder(256);
            GetWindowThreadProcessId(window, out owner); GetClassName(window, name, 256);
            return owner == pid && name.ToString() == windowClass;
        }
        public static void Minimize(long handle) { ShowWindowAsync(new IntPtr(handle), 7); } // SW_SHOWMINNOACTIVE
        // A handle reused by another window since is left alone. True when there was something to restore.
        public static bool Restore(long handle, int pid, string windowClass, string placement)
        {
            PhysicalPixels(); // The positions were saved in physical pixels, maybe by another process.
            var window = new IntPtr(handle);
            if (!Same(handle, pid, windowClass) || !IsIconic(window)) return false;
            var bytes = Convert.FromBase64String(placement);
            if (bytes.Length != 44) return ShowWindowAsync(window, 4); // No position could be saved: Windows knows the last one.
            bytes[4] |= 4; // WPF_ASYNCWINDOWPLACEMENT: a hung application cannot block the script.
            if (bytes[8] != 3) bytes[8] = 4; // SW_SHOWNOACTIVATE unless it was maximized.
            return SetWindowPlacement(window, bytes);
        }
        public static long Foreground() { return GetForegroundWindow().ToInt64(); }
        public static void Focus(long handle) { if (IsWindow(new IntPtr(handle))) SetForegroundWindow(new IntPtr(handle)); }

        // ---- Desktop -------------------------------------------------------------------------------------------
        public static string Wallpaper()
        {
            var path = new StringBuilder(1024);
            SystemParametersInfo(0x73, 1024, path, 0);
            return path.ToString();
        }
        // Repaints the desktop with this path; saved in the user's settings only when asked.
        public static void PaintWallpaper(string path, bool save) { SystemParametersInfo(0x14, 0, path, save ? 3 : 0); }

        static Form cover;
        static readonly object coverLock = new object();
        public const string CoverTitle = "Wallpaper comparison in progress";
        // Opaque, topmost, over the whole screen, never activated. It has a title and no tool style so that every
        // application compared here counts it as an ordinary window covering the desktop.
        sealed class CoverForm : Form
        {
            public bool Front; protected override bool ShowWithoutActivation { get { return !Front; } }
            protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x8 | 0x40000; return p; } }
        }
        // True when Windows sees the cover as the window in use, like a game just started.
        public static bool CoverInFront { get { return coverHandle != IntPtr.Zero && GetForegroundWindow() == coverHandle; } }
        static IntPtr coverHandle;
        public static void ShowCover(bool front)
        {
            HideCover();
            var ready = new ManualResetEvent(false);
            var thread = new Thread(delegate ()
            {
                PhysicalPixels();
                var form = new CoverForm
                {
                    Front = front, Text = CoverTitle, FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
                    AutoScaleMode = AutoScaleMode.None, BackColor = Color.FromArgb(28, 30, 35), Bounds = SystemInformation.VirtualScreen
                };
                form.Shown += delegate { coverHandle = form.Handle; if (front) { SetForegroundWindow(form.Handle); form.Activate(); } ready.Set(); };
                lock (coverLock) cover = form;
                Application.Run(form);
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!ready.WaitOne(5000)) throw new InvalidOperationException("The cover window did not open.");
        }
        public static void HideCover()
        {
            Form form;
            lock (coverLock) { form = cover; cover = null; coverHandle = IntPtr.Zero; }
            if (form == null) return;
            try { form.BeginInvoke((MethodInvoker)form.Close); } catch (InvalidOperationException) { }
        }

        public static string CaptureArea() { PhysicalPixels(); return Screen.PrimaryScreen.WorkingArea + " of " + SystemInformation.VirtualScreen; }
        // Primary monitor without the taskbar, whose clock changes by itself. Returns 32-bit pixels.
        public static int[] Capture(string path)
        {
            PhysicalPixels();
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            using (var bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb))
            {
                using (var graphics = Graphics.FromImage(bitmap)) graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
                if (!string.IsNullOrEmpty(path)) bitmap.Save(path, ImageFormat.Png);
                var data = bitmap.LockBits(new Rectangle(Point.Empty, area.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                try
                {
                    var pixels = new int[area.Width * area.Height];
                    Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                    return pixels;
                }
                finally { bitmap.UnlockBits(data); }
            }
        }
        // Share of pixels that differ, in percent.
        public static double Difference(int[] a, int[] b)
        {
            if (a.Length != b.Length) return 100;
            int count = 0;
            for (int i = 0; i < a.Length; i++) if (((a[i] ^ b[i]) & 0xFFFFFF) != 0) count++;
            return 100.0 * count / a.Length;
        }
        // Share of pixels in the color of the cover, in percent.
        public static double CoverShare(int[] pixels)
        {
            int count = 0;
            foreach (int pixel in pixels) if ((pixel & 0xFFFFFF) == 0x1C1E23) count++;
            return 100.0 * count / pixels.Length;
        }
        public static string ScreenMode()
        {
            PhysicalPixels();
            var all = new List<string>();
            foreach (Screen screen in Screen.AllScreens)
            {
                var mode = new DEVMODE { Size = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                EnumDisplaySettings(screen.DeviceName, -1, ref mode);
                all.Add(mode.Width + "x" + mode.Height + "@" + mode.Frequency);
            }
            return string.Join(" + ", all);
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
            public short SpecVersion, DriverVersion, Size, DriverExtra; public int Fields, X, Y, Orientation, FixedOutput;
            public short Color, Duplex, YResolution, TTOption, Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
            public short LogPixels; public int BitsPerPel, Width, Height, Flags, Frequency, a, b, c, d, e, f, g, h;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE result);

        // ---- Store applications --------------------------------------------------------------------------------
        [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] class ActivationManager { }
        [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IApplicationActivationManager
        {
            [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string arguments, int options, out int pid);
        }
        public static int StartStoreApp(string id, string arguments)
        {
            int pid;
            int result = ((IApplicationActivationManager)new ActivationManager()).ActivateApplication(id, arguments, 2, out pid); // AO_NOERRORUI
            Marshal.ThrowExceptionForHR(result);
            return pid;
        }
    }
}
