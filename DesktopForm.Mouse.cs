using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace DesktopHtmlHost
{
    // Low-level mouse hook forwarding clicks inside the power-plan panel to Chromium.
    public partial class DesktopForm
    {
        private static void StartMouseHook()
        {
            if (mouseHookThread != null && mouseHookThread.IsAlive)
            {
                if (Volatile.Read(ref mouseHookStopRequested) == 0) return;
                // A stop is in flight (pause then quick resume): let that pump exit first.
                int threadId = Volatile.Read(ref mouseHookThreadId);
                if (threadId != 0) PostThreadMessage(unchecked((uint)threadId), 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
                if (!mouseHookThread.Join(1000)) return;
            }
            Volatile.Write(ref mouseHookStopRequested, 0);
            pairedRenderWindow = IntPtr.Zero;
            mouseHookThread = new Thread(RunMouseHook);
            mouseHookThread.IsBackground = true;
            mouseHookThread.Name = "NexusWpp mouse input";
            mouseHookThread.Start();
        }

        private static void RunMouseHook()
        {
            try
            {
                // Create the queue before publishing the ID, so shutdown can always
                // wake GetMessage, including a shutdown racing with startup.
                NativeMessage message;
                PeekMessage(out message, IntPtr.Zero, 0, 0, 0);
                Volatile.Write(ref mouseHookThreadId, unchecked((int)GetCurrentThreadId()));
                if (Volatile.Read(ref mouseHookStopRequested) != 0) return;

                hookId = SetWindowsHookEx(WH_MOUSE_LL, mouseProc, GetModuleHandle(null), 0);
                if (hookId == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());

                // Windows delivers WH_MOUSE_LL callbacks to the installing thread.
                // Keep this message pump separate from rendering and fullscreen scans.
                while (Volatile.Read(ref mouseHookStopRequested) == 0)
                {
                    int result = GetMessage(out message, IntPtr.Zero, 0, 0);
                    if (result == 0) break;
                    if (result < 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                }
            }
            catch (Exception ex)
            {
                Interlocked.Exchange(ref mouseHookError, ex);
            }
            finally
            {
                IntPtr installedHook = Interlocked.Exchange(ref hookId, IntPtr.Zero);
                if (installedHook != IntPtr.Zero) UnhookWindowsHookEx(installedHook);
                ReleasePairedPress();
                Volatile.Write(ref mouseHookThreadId, 0);
            }
        }

        // The hook goes away (pause, shutdown) while a forwarded press is still down: its real release
        // will not pass through here. Chromium gets it now, outside the page, so that nothing is clicked
        // and no button stays pressed.
        private static void ReleasePairedPress()
        {
            IntPtr paired = pairedRenderWindow;
            pairedRenderWindow = IntPtr.Zero;
            if (paired != IntPtr.Zero && IsWindow(paired)) PostMessage(paired, WM_LBUTTONUP, IntPtr.Zero, (IntPtr)(-1)); // client (-1, -1)
        }

        private static void StopMouseHook()
        {
            Volatile.Write(ref mouseRouting, null);
            Volatile.Write(ref mouseHookStopRequested, 1);
            int threadId = Volatile.Read(ref mouseHookThreadId);
            if (threadId != 0) PostThreadMessage(unchecked((uint)threadId), 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            // Motion, wheel and other buttons pass through without allocations or UI work.
            if (nCode < 0 || (wParam != (IntPtr)WM_LBUTTONDOWN && wParam != (IntPtr)WM_LBUTTONUP))
                return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);

            try
            {
                if (RouteLeftButton((uint)wParam.ToInt32(), lParam))
                {
                    return (IntPtr)1; // Suppress desktop selection only after successful forwarding.
                }
            }
            catch (Exception ex)
            {
                // File I/O here would stall mouse input for the whole desktop.
                Interlocked.Exchange(ref mouseHookError, ex);
            }
            return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        // Render window that received the last forwarded button-down; hook thread only.
        // The matching button-up follows the same route wherever it is released, so
        // neither Chromium nor Explorer is left in the middle of a press or a drag.
        private static IntPtr pairedRenderWindow;

        private static unsafe bool RouteLeftButton(uint message, IntPtr lParam)
        {
            if (message == WM_LBUTTONUP)
            {
                IntPtr paired = pairedRenderWindow;
                pairedRenderWindow = IntPtr.Zero;
                // Windows always passes the event; a null pointer must not be read.
                if (paired == IntPtr.Zero || lParam == IntPtr.Zero) return false;
                MSLLHOOKSTRUCT up = *(MSLLHOOKSTRUCT*)lParam;
                return IsWindow(paired) && ForwardMouseClick(paired, up.pt.x, up.pt.y, message);
            }

            pairedRenderWindow = IntPtr.Zero;
            MouseRoutingSnapshot? routing = Volatile.Read(ref mouseRouting);
            if (routing == null || lParam == IntPtr.Zero) return false;
            MSLLHOOKSTRUCT down = *(MSLLHOOKSTRUCT*)lParam;
            if (!routing.ScreenBounds.Contains(down.pt.x, down.pt.y) || !IsWindow(routing.RenderWindow)) return false;
            if (!ShouldForwardHit(WindowFromPoint(down.pt), routing.HostWindow, routing.RenderWindow, GetShellWindow())) return false;
            if (!ForwardMouseClick(routing.RenderWindow, down.pt.x, down.pt.y, message)) return false;
            pairedRenderWindow = routing.RenderWindow;
            return true;
        }

        // Only the wallpaper itself or the desktop layers above it. Any other window,
        // including our own settings window, file dialog or tray menu, keeps its click.
        private static bool ShouldForwardHit(IntPtr hit, IntPtr hostWindow, IntPtr renderWindow, IntPtr shellWindow)
        {
            if (hit == IntPtr.Zero) return false;
            if (hit == renderWindow || hit == hostWindow) return true;
            if (hostWindow != IntPtr.Zero && IsChild(hostWindow, hit)) return true;
            string cls = GetWindowClassName(hit);
            if (cls != "Progman" && cls != "WorkerW" && cls != "SHELLDLL_DefView" && cls != "SysListView32") return false;
            // Applications use these classes too (the lists of Registry Editor or 7-Zip): only the desktop's own are below its
            // root, in the process of the shell.
            IntPtr rootWindow = GetAncestor(hit, GA_ROOT);
            string root = GetWindowClassName(rootWindow);
            if (root != "Progman" && root != "WorkerW") return false;
            return GetWindowThreadProcessId(rootWindow, out uint owner) != 0 && GetWindowThreadProcessId(shellWindow, out uint shell) != 0 && owner == shell;
        }

        // Panel rectangle reported by the page, limited to the wallpaper client area.
        internal static System.Drawing.Rectangle ClipPanelBounds(System.Drawing.Rectangle panel, System.Drawing.Rectangle client)
        {
            System.Drawing.Rectangle clipped = System.Drawing.Rectangle.Intersect(panel, client);
            return clipped.Width > 0 && clipped.Height > 0 ? clipped : System.Drawing.Rectangle.Empty;
        }

        private static unsafe string GetWindowClassName(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            char* className = stackalloc char[256];
            int length = GetClassName(hwnd, className, 256);
            return length > 0 ? new string(className, 0, length) : "";
        }

        private void FindRenderWindow()
        {
            try
            {
                renderWindow = IntPtr.Zero;
                EnumChildWindows(this.Handle, FindRenderWindowCallback, IntPtr.Zero);
            }
            catch { }
            PublishMouseRouting();
        }

        private void PublishMouseRouting()
        {
            if (isClosing || !IsHandleCreated || renderWindow == IntPtr.Zero || remotePanelBounds.IsEmpty)
            {
                Volatile.Write(ref mouseRouting, null);
                return;
            }
            System.Drawing.Rectangle panel = ClipPanelBounds(remotePanelBounds, ClientRectangle);
            if (panel.IsEmpty)
            {
                Volatile.Write(ref mouseRouting, null);
                return;
            }
            // Client to screen through the real window: correct below WorkerW at any origin.
            System.Drawing.Point origin = PointToScreen(panel.Location);
            Volatile.Write(ref mouseRouting, new MouseRoutingSnapshot(
                new System.Drawing.Rectangle(origin, panel.Size), Handle, renderWindow));
        }

        private static bool FindRenderWindowCallback(IntPtr hwnd, IntPtr lParam)
        {
            if (GetWindowClassName(hwnd) == "Chrome_RenderWidgetHostHWND")
            {
                renderWindow = hwnd;
                return false;
            }
            return true;
        }

        private static bool ForwardMouseClick(IntPtr renderWin, int x, int y, uint msg)
        {
            POINT pt = new POINT { x = x, y = y };
            if (!ScreenToClient(renderWin, ref pt)) return false;
            IntPtr lParam = (IntPtr)((pt.y << 16) | (pt.x & 0xFFFF));
            IntPtr wParam = (IntPtr)(msg == WM_LBUTTONDOWN ? 1 : 0);
            return PostMessage(renderWin, msg, wParam, lParam);
        }

        [LibraryImport("user32.dll")]
        private static partial uint GetDpiForWindow(IntPtr hwnd);

        // Scale of the wallpaper window itself (per-monitor v2): the DPI Windows applies to it below
        // WorkerW, which is also the scale WebView2 rasterizes at. Used only when the page sends no ratio.
        private double GetDpiScale()
        {
            uint dpi = IsHandleCreated ? GetDpiForWindow(Handle) : 0;
            return (dpi > 0 ? dpi : DeviceDpi) / 96.0;
        }
    }
}
