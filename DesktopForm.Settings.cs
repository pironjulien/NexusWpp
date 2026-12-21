using System;
using System.Windows.Forms;
using System.IO;
using System.Globalization;
using System.Threading;

namespace DesktopHtmlHost
{
    // Tray icon, settings window and the request channel used when NexusWpp is launched again.
    public partial class DesktopForm
    {
        // One settings window for the process: it outlives the wallpaper form when Explorer restarts, so its actions go
        // to the form of the moment (activeInstance), never to the one that opened it.
        private static SettingsForm? settingsForm;

        private void CreateTrayIcon()
        {
            bool french = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";
            var menu = new ContextMenuStrip();
            menu.Items.Add(french ? "Réglages…" : "Settings…", null, delegate { ShowSettings(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(french ? "Quitter NexusWpp" : "Quit NexusWpp", null, delegate { QuitFromUser(); });
            trayIcon = new NotifyIcon
            {
                Text = "NexusWpp",
                ContextMenuStrip = menu,
                Visible = true
            };
            trayIcon.Icon = Program.LoadAppIcon(SystemInformation.SmallIconSize);
            trayIcon.MouseClick += (sender, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };
        }

        private void ListenForSettingsRequests()
        {
            try
            {
                showSettingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowSettingsEventName);
                showSettingsWait = ThreadPool.RegisterWaitForSingleObject(showSettingsEvent, (state, timedOut) =>
                {
                    TryBeginInvoke((MethodInvoker)ShowSettings);
                }, null, Timeout.Infinite, false);
            }
            catch (Exception ex)
            {
                Program.LogDebug("Settings request listener failed: " + ex.Message);
            }
        }

        // First launch: once the wallpaper is in place, open the settings with a short explanation.
        private void ShowWelcome()
        {
            Program.MarkWelcomeShown();
            Program.LogDebug("First launch: showing the welcome message.");
            TryBeginInvoke((MethodInvoker)delegate { ShowSettings(true); });
        }

        private void ShowSettings()
        {
            ShowSettings(false);
        }

        private void ShowSettings(bool welcome)
        {
            if (isClosing) return;
            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                if (settingsForm.WindowState == FormWindowState.Minimized) settingsForm.WindowState = FormWindowState.Normal;
                settingsForm.Activate();
                return;
            }
            string? directory = Path.GetDirectoryName(htmlPath);
            if (string.IsNullOrEmpty(directory)) directory = AppDomain.CurrentDomain.BaseDirectory;
            settingsForm = new SettingsForm(Path.Combine(directory, "julienpiron.png"),
                () => activeInstance?.PostSettings(), () => activeInstance?.QuitFromUser(), welcome);
            settingsForm.FormClosed += delegate { settingsForm = null; };
            settingsForm.Show();
            settingsForm.Activate();
        }

        private void PostSettings()
        {
            if (isClosing) return;
            PostWebMessageAsJsonSafe(UserSettings.BuildSettingsMessage(), "Settings post");
        }

        private void QuitFromUser()
        {
            Program.QuitRequestedByUser = true;
            Program.LogDebug("Quit requested by the user.");
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.Close();
            Close();
        }
    }
}
