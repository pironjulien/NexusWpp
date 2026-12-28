using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

[assembly: AssemblyTitle("NexusWpp Installer")]
[assembly: AssemblyProduct("NexusWpp")]
[assembly: AssemblyCompany("JULIENPIRON.FR")]
// The installer runs elevated from the download folder: native DLLs come from System32 only.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace NexusWppInstaller
{
    internal static partial class Program
    {
        private const string InstallDir = @"C:\nexuswpp";
        private const string PayloadResourceName = "NexusWpp.Payload.zip";
        private const string WebView2BootstrapperUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
        private const string WebView2ClientGuid = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
        private const string ProductName = "NexusWpp";
        internal const string ProductVersion = NexusWpp.ReleaseVersion.Value;
        private const string Publisher = "JULIENPIRON.FR";
        private const string UninstallKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\NexusWpp";
        private const string StorePackagePrefix = "julienpiron.fr.NexusWpp_";

        // Texts shown to the user: French on a French Windows, English everywhere else. The log stays in English.
        internal static string T(string english, string french)
        {
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? french : english;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            bool silent = HasArg(args, "/silent") || HasArg(args, "-silent") || HasArg(args, "/quiet") || HasArg(args, "-quiet");
            bool uninstall = HasArg(args, "/uninstall") || HasArg(args, "-uninstall");

            // Per-monitor v2 DPI awareness (NexusWppInstaller.csproj) before any window: the dialog
            // is drawn sharp at the DPI of the monitor it opens on and rescales when moved.
            ApplicationConfiguration.Initialize();

            if (!IsAdministrator())
            {
                Show(silent, T("The NexusWpp installer must be run as administrator.", "L'installateur NexusWpp doit être lancé en tant qu'administrateur."));
                return 1;
            }

            // This executable is copied into the install folder and run elevated from there later: without delete
            // sharing, no other program can rename it and put its own file in its place meanwhile.
            using FileStream self = new FileStream(SelfPath, FileMode.Open, FileAccess.Read, FileShare.Read);

            if (!silent)
            {
                return RunWithProgressWindow(uninstall);
            }

            try
            {
                if (uninstall)
                {
                    return !Uninstall(new NullProgressReporter()) || ScheduleInstallDirectoryRemoval() ? 0 : 1;
                }

                Install(new NullProgressReporter());
                return 0;
            }
            catch (Exception ex)
            {
                // /silent never blocks on a dialog: the exit code and the log report the failure.
                Log((uninstall ? "Uninstall" : "Installation") + " failed: " + ex);
                return 1;
            }
        }

        private static string CompletionMessage(bool launched)
        {
            return launched
                ? T("NexusWpp " + ProductVersion + " is installed and running.",
                    "NexusWpp " + ProductVersion + " est installé et lancé.")
                : T("NexusWpp " + ProductVersion + " is installed. It will start at the next sign-in.",
                    "NexusWpp " + ProductVersion + " est installé. Il démarrera à la prochaine ouverture de session.");
        }

        private static int RunWithProgressWindow(bool uninstall)
        {
            bool removeInstallDir = false;
            int exitCode;
            using (InstallerProgressForm form = new InstallerProgressForm(uninstall))
            {
                form.Shown += delegate
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try
                        {
                            if (uninstall)
                            {
                                removeInstallDir = Uninstall(form);
                                form.Complete(true, T("NexusWpp " + ProductVersion + " has been uninstalled.", "NexusWpp " + ProductVersion + " a été désinstallé.") + LeftoverMessage(), 0);
                            }
                            else
                            {
                                bool launched = Install(form);
                                form.Complete(true, CompletionMessage(launched) + LeftoverMessage(), 0);
                            }
                        }
                        catch (Exception ex)
                        {
                            Log((uninstall ? "Uninstall" : "Installation") + " failed: " + ex);
                            form.Complete(false, ex.Message + "\r\n\r\n" + T("Log: ", "Journal : ") + LogPath, 1);
                        }
                    });
                };

                Application.Run(form);
                exitCode = form.ExitCode;
            }
            // Only once the window is closed, however long it stayed open: the removal retries for a minute, and
            // this executable stays locked until the process exits. Still false when the uninstall failed.
            if (removeInstallDir && !ScheduleInstallDirectoryRemoval()) return 1;
            return exitCode;
        }

        private static bool Install(IProgressReporter progress)
        {
            try { return InstallFiles(progress); }
            catch
            {
                // The previous version was stopped first: when it is still whole, it comes back at once.
                if (File.Exists(Path.Combine(InstallDir, "nexuswpp.exe")) && FindUntrustedItem(InstallDir) == null) StartWallpaper();
                throw;
            }
        }

        private static bool InstallFiles(IProgressReporter progress)
        {
            Log("Starting NexusWpp " + ProductVersion + " installation.");
            progress.Report(5, T("Preparing the installation of " + ProductVersion + "...", "Préparation de l'installation " + ProductVersion + "..."));

            progress.Report(12, T("Stopping the previous version...", "Arrêt de l'ancienne version..."));
            StopRunningWallpaper(false);
            PrepareInstallDir();

            progress.Report(24, T("Checking the WebView2 runtime...", "Vérification du runtime WebView2..."));
            if (!IsWebView2RuntimeInstalled())
            {
                progress.Report(30, T("Installing the Microsoft WebView2 runtime...", "Installation du runtime WebView2 de Microsoft..."));
                InstallWebView2Runtime();
            }

            progress.Report(48, T("Copying the NexusWpp files...", "Copie des fichiers de NexusWpp..."));
            ExtractPayload();
            PersistInstallerForUninstall();
            VerifyInstallDirSecurity();

            progress.Report(64, T("Setting up Windows startup...", "Configuration du démarrage de Windows..."));
            RegisterStartup();

            progress.Report(78, T("Adding to the Start menu...", "Ajout au menu Démarrer..."));
            RegisterStartMenuShortcut();

            progress.Report(86, T("Registering the uninstaller...", "Enregistrement de la désinstallation..."));
            RegisterUninstallEntry();

            progress.Report(94, T("Starting the wallpaper...", "Lancement du fond d'écran..."));
            bool launched = StartWallpaper();

            progress.Report(100, T("Installation complete.", "Installation terminée."));
            Log("NexusWpp " + ProductVersion + " installation completed" + (launched ? "." : "; it starts at the next sign-in."));
            return launched;
        }

        // True when this executable runs from the install folder, which the caller then removes when the process ends.
        private static bool Uninstall(IProgressReporter progress)
        {
            installDirReady = FindUntrustedItem(InstallDir) == null;
            Log("Starting NexusWpp " + ProductVersion + " uninstall.");
            progress.Report(10, T("Stopping NexusWpp...", "Arrêt de NexusWpp..."));
            StopRunningWallpaper(true);
            // Explorer may keep the last frame of the wallpaper window: repaint the user's own wallpaper.
            RepaintUserWallpaper();
            progress.Report(25, T("Removing the user data...", "Suppression des données utilisateur..."));
            RemoveInteractiveUserData();
            progress.Report(35, T("Cleaning up Windows startup...", "Nettoyage du démarrage de Windows..."));
            CleanupStartupEntries();
            progress.Report(55, T("Removing the Start menu shortcut...", "Suppression du menu Démarrer..."));
            RemoveStartMenuShortcut();
            progress.Report(70, T("Removing the files...", "Suppression des fichiers..."));
            bool runsFromInstallDir = IsInside(InstallDir, SelfPath);
            bool trusted = installDirReady;
            if (Directory.Exists(InstallDir))
            {
                installDirReady = false; // the log folder is going away
                if (runsFromInstallDir)
                {
                    // Everything but this executable goes now: a file that stays fails the uninstall instead of being left
                    // behind after a success. A folder others may write to is only removed at the end, by cmd.
                    if (trusted) RemoveAllButThisExecutable();
                    else if (WaitForFilesInUse(InstallDir) is { } held)
                        throw new IOException(T(held + " is in use. Close the program that uses it, then uninstall again.", held + " est utilisé. Fermez le programme qui l'utilise, puis désinstallez à nouveau."));
                }
                else if (trusted) RemoveDirectoryTree(InstallDir);
                else SetAsideInstallDir();
            }

            // Last: when the files could not be removed, the entry is still there to try again. When the whole folder waits for
            // the end of this process, the entry goes with it (ScheduleInstallDirectoryRemoval), never before.
            progress.Report(84, T("Removing the Installed apps entry...", "Suppression de l'entrée Applications installées..."));
            entryGoesWithFolder = runsFromInstallDir && !trusted;
            if (!entryGoesWithFolder) RemoveUninstallEntry();

            progress.Report(100, T("Uninstall complete.", "Désinstallation terminée."));
            return runsFromInstallDir;
        }

        // Path of this installer (Environment.ProcessPath is null only for a process without an executable file).
        private static string SelfPath
        {
            get { return Environment.ProcessPath ?? throw new InvalidOperationException(T("The installer path is unknown.", "Le chemin de l'installateur est inconnu.")); }
        }

        private static bool HasArg(string[] args, string value)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], value, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool IsAdministrator()
        {
            WindowsIdentity identity = WindowsIdentity.GetCurrent();
            WindowsPrincipal principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }

        private const string WebView2ProcessName = "msedgewebview2";

        // Path is null when Windows refuses to give it (the process is then never taken for the installed copy).
        private readonly record struct RunningProcess(int Id, int ParentId, string Name, int SessionId, string? Path, DateTime Started);

        private static void StopRunningWallpaper(bool uninstall)
        {
            // Another user's process only gives its path, and only accepts to be stopped, with the debug privilege.
            try { Process.EnterDebugMode(); }
            catch (Exception ex) { Log("Debug privilege unavailable: " + ex.Message); }
            try
            {
                foreach (RunningProcess target in SelectProcessesToStop(SnapshotWallpaperProcesses(), GetCurrentSession(), uninstall))
                {
                    try
                    {
                        using (Process process = Process.GetProcessById(target.Id))
                        {
                            // Same start time: Windows has not given the number to another process since the snapshot.
                            if (process.StartTime != target.Started) continue;
                            process.Kill();
                            process.WaitForExit(3000);
                        }
                    }
                    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { } // already gone
                    catch (Exception ex) { Log(target.Name + " (" + target.Id.ToString(CultureInfo.InvariantCulture) + ") not stopped: " + ex.Message); }
                }
            }
            finally
            {
                try { Process.LeaveDebugMode(); } catch { }
            }
            Thread.Sleep(500);
        }

        // The Microsoft Store copy has the same executable name. Uninstalling stops only what runs from the install
        // folder. Installing also stops any copy of this session, the Store one included: the Local\NexusWppDesktopHost
        // mutex allows one wallpaper per session, so the new version would exit at once next to a running copy. Copies
        // of other sessions are left alone unless they run from the folder whose files are replaced.
        // WebView2 processes are taken only as descendants of a selected host, never by name or command line.
        private static List<RunningProcess> SelectProcessesToStop(IReadOnlyCollection<RunningProcess> processes, int session, bool uninstall)
        {
            var selected = new List<RunningProcess>();
            foreach (RunningProcess process in processes)
            {
                if (process.Name == WebView2ProcessName) continue;
                if (IsInside(InstallDir, process.Path) || (!uninstall && process.SessionId == session)) selected.Add(process);
            }
            for (int i = 0; i < selected.Count; i++)
            {
                RunningProcess parent = selected[i];
                foreach (RunningProcess process in processes)
                {
                    // A child older than its "parent" belongs to an earlier process that had the same number.
                    if (process.Name == WebView2ProcessName && process.ParentId == parent.Id && process.Started >= parent.Started &&
                        !selected.Contains(process))
                    {
                        selected.Add(process);
                    }
                }
            }
            return selected;
        }

        private static List<RunningProcess> SnapshotWallpaperProcesses()
        {
            Dictionary<int, int> webView2Parents = GetWebView2ParentIds();
            var snapshot = new List<RunningProcess>();
            foreach (string name in new[] { "nexuswpp", "DesktopHtmlHost", WebView2ProcessName })
            {
                foreach (Process process in Process.GetProcessesByName(name))
                {
                    using (process)
                    {
                        try
                        {
                            string? path = null;
                            if (name != WebView2ProcessName)
                            {
                                try { path = process.MainModule?.FileName; }
                                catch (Exception ex) { Log("Path of " + name + " unavailable: " + ex.Message); }
                            }
                            snapshot.Add(new RunningProcess(process.Id, webView2Parents.GetValueOrDefault(process.Id), name, process.SessionId, path, process.StartTime));
                        }
                        catch (Exception ex) { Log(name + " skipped: " + ex.Message); }
                    }
                }
            }
            return snapshot;
        }

        // Best effort: without this list the WebView2 processes still end by themselves after their host.
        private static Dictionary<int, int> GetWebView2ParentIds()
        {
            var parents = new Dictionary<int, int>();
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT ProcessId, ParentProcessId FROM Win32_Process WHERE Name = '" + WebView2ProcessName + ".exe'"))
                {
                    foreach (ManagementObject item in searcher.Get())
                    {
                        parents[Convert.ToInt32(item["ProcessId"], CultureInfo.InvariantCulture)] = Convert.ToInt32(item["ParentProcessId"], CultureInfo.InvariantCulture);
                    }
                }
            }
            catch (Exception ex)
            {
                Log("WebView2 process lookup failed: " + ex.Message);
            }
            return parents;
        }

        private static int GetCurrentSession()
        {
            using (Process current = Process.GetCurrentProcess()) return current.SessionId;
        }

        // The separator keeps a sibling such as C:\nexuswpp-x out of the folder.
        private static bool IsInside(string folder, string? path)
        {
            return path != null && Path.GetFullPath(path).StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private static readonly SecurityIdentifier AdministratorsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        private static readonly SecurityIdentifier SystemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);

        // C:\ grants "Modify" to Authenticated Users and children inherit it. The folder
        // holds an exe run at every logon (HKLM Run) and the elevated uninstaller, so only
        // administrators and SYSTEM may write to it, and it is owned by Administrators.
        private static FileSystemSecurity BuildSecurity(bool directory)
        {
            FileSystemSecurity security = directory ? new DirectorySecurity() : new FileSecurity();
            security.SetOwner(AdministratorsSid);
            security.SetAccessRuleProtection(true, false);
            InheritanceFlags inherit = directory ? InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit : InheritanceFlags.None;
            security.AddAccessRule(new FileSystemAccessRule(AdministratorsSid,
                FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(SystemSid,
                FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
                FileSystemRights.ReadAndExecute, inherit, PropagationFlags.None, AccessControlType.Allow));
            return security;
        }

        // Sets the owner and the ACL of one item through a handle that never follows a link. Nothing propagates to
        // the children, unlike SetAccessControl, which walks the tree by path.
        private static void SecureItem(string path, bool directory)
        {
            const uint READ_CONTROL = 0x20000, WRITE_DAC = 0x40000, WRITE_OWNER = 0x80000, FILE_READ_ATTRIBUTES = 0x80;
            const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000, FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
            const uint OWNER_SECURITY_INFORMATION = 1, DACL_SECURITY_INFORMATION = 4;
            using (SafeFileHandle handle = CreateFile(path, READ_CONTROL | WRITE_DAC | WRITE_OWNER | FILE_READ_ATTRIBUTES,
                FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero))
            {
                if (handle.IsInvalid) throw SecurityFailure(path, new Win32Exception().Message);
                FileAttributes attributes = File.GetAttributes(handle);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw SecurityFailure(path, T("it is a link", "c'est un lien"));
                if (directory != ((attributes & FileAttributes.Directory) != 0)) throw SecurityFailure(path, T("unexpected item type", "type d'élément inattendu"));
                if (!SetKernelObjectSecurity(handle, OWNER_SECURITY_INFORMATION | DACL_SECURITY_INFORMATION, BuildSecurity(directory).GetSecurityDescriptorBinaryForm()))
                {
                    throw SecurityFailure(path, new Win32Exception().Message);
                }
            }
        }

        private static InvalidOperationException SecurityFailure(string path, string reason)
        {
            return new InvalidOperationException(T("The access rights of " + path + " could not be set: ", "Impossible de définir les droits d'accès de " + path + " : ") + reason);
        }

        [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
        private static partial SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

        [LibraryImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SetKernelObjectSecurity(SafeFileHandle handle, uint information, byte[] descriptor);

        // Null when only Administrators and SYSTEM own the item and may write to it; otherwise the reason.
        // The current user is not accepted as owner: under UAC the user's unelevated programs have the same SID,
        // so any of them could have planted the item.
        private static string? DescribeUntrustedSecurity(FileSystemSecurity security)
        {
            var owner = security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            if (owner == null || !IsTrustedSid(owner)) return "is owned by " + (owner?.Value ?? "nobody");

            const FileSystemRights write = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.Delete |
                FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership |
                FileSystemRights.WriteAttributes | FileSystemRights.WriteExtendedAttributes |
                (FileSystemRights)0x50000000; // GENERIC_ALL and GENERIC_WRITE, unmapped in inheritable entries
            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                var sid = (SecurityIdentifier)rule.IdentityReference;
                if (rule.AccessControlType == AccessControlType.Allow && (rule.FileSystemRights & write) != 0 && !IsTrustedSid(sid))
                {
                    return "grants write access to " + sid.Value;
                }
            }
            return null;
        }

        private static bool IsTrustedSid(SecurityIdentifier sid)
        {
            return sid.Equals(AdministratorsSid) || sid.Equals(SystemSid);
        }

        // Null when the folder and every item under it are real files and folders that only Administrators and
        // SYSTEM own and may write to: nothing planted or redirected. Otherwise the first problem found.
        private static string? FindUntrustedItem(string root)
        {
            try
            {
                var pending = new Stack<FileSystemInfo>();
                pending.Push(new DirectoryInfo(root));
                while (pending.TryPop(out FileSystemInfo? item))
                {
                    if (!item.Exists) return item.FullName + " is missing";
                    if ((item.Attributes & FileAttributes.ReparsePoint) != 0) return item.FullName + " is a link";
                    const AccessControlSections sections = AccessControlSections.Owner | AccessControlSections.Access;
                    var directory = item as DirectoryInfo;
                    string? problem = DescribeUntrustedSecurity(directory != null
                        ? directory.GetAccessControl(sections)
                        : ((FileInfo)item).GetAccessControl(sections));
                    if (problem != null) return item.FullName + " " + problem;
                    if (directory == null) continue;
                    foreach (FileSystemInfo child in directory.EnumerateFileSystemInfos()) pending.Push(child);
                }
                return null;
            }
            catch (Exception ex)
            {
                return root + " could not be checked: " + ex.Message;
            }
        }

        // Creates C:\nexuswpp with its restricted ACL from the start. A reparse point is refused; a folder with an
        // item that someone else owns or may write to is set aside first, so no planted file survives. That includes
        // an earlier installation owned by the user (Windows policy on the default owner): it is installed again.
        private static void PrepareInstallDir()
        {
            var info = new DirectoryInfo(InstallDir);
            if (info.Exists || File.Exists(InstallDir))
            {
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new InvalidOperationException(T(InstallDir + " is a link (reparse point). Remove it, then run the installer again.",
                        InstallDir + " est un lien (point d'analyse). Supprimez-le, puis relancez l'installateur."));
                }
                if (!info.Exists)
                {
                    throw new InvalidOperationException(T(InstallDir + " is a file. Remove it, then run the installer again.",
                        InstallDir + " est un fichier. Supprimez-le, puis relancez l'installateur."));
                }
                string? problem = FindUntrustedItem(InstallDir);
                if (problem != null)
                {
                    if (IsInside(InstallDir, SelfPath))
                    {
                        throw new InvalidOperationException(T(InstallDir + " is not reserved for administrators. Run the installer from another folder.",
                            InstallDir + " n'est pas réservé aux administrateurs. Lancez l'installateur depuis un autre dossier."));
                    }
                    Log("Install directory not trusted (" + problem + "): setting it aside before installation.");
                    SetAsideInstallDir();
                }
            }

            if (!Directory.Exists(InstallDir)) ((DirectorySecurity)BuildSecurity(true)).CreateDirectory(InstallDir);
            // Someone else may have created the folder just before: checked before anything is changed, while it still
            // shows its owner. Securing it first would accept it, with the handles its owner keeps open.
            string? planted = FindUntrustedItem(InstallDir);
            if (planted != null) throw SecurityFailure(InstallDir, planted);
            SecureItem(InstallDir, true);
            VerifyInstallDirSecurity();

            installDirReady = true;
            Log("Install directory owned by Administrators, ACL restricted to administrators and SYSTEM.");
            // The log is the one file written after the final verification: it gets its owner now.
            string log = LogPath;
            if (File.Exists(log)) SecureItem(log, false);
        }

        // Subfolder of the install folder, with the same owner and ACL as the root.
        private static void CreateSecureDirectory(string path)
        {
            if (!IsInside(InstallDir, path)) return; // the root is ready
            string? parent = Path.GetDirectoryName(path);
            if (parent != null) CreateSecureDirectory(parent);
            Directory.CreateDirectory(path);
            SecureItem(path, true);
        }

        // A folder others may write to is never deleted with administrator rights: they could swap a subfolder for a link
        // during the deletion and have files elsewhere deleted. It is renamed, which leaves it whole when a program still
        // uses it, then deleted as the signed-in user, who gets no more rights than his own.
        private static void SetAsideInstallDir()
        {
            string aside = InstallDir + ".old-" + Guid.NewGuid().ToString("N");
            try { Directory.Move(InstallDir, aside); }
            catch (IOException ex)
            {
                throw new InvalidOperationException(T(InstallDir + " is in use by another program. Close it, then try again. ",
                    InstallDir + " est utilisé par un autre programme. Fermez-le, puis réessayez. ") + ex.Message, ex);
            }
            try
            {
                UnelevatedShell.Execute(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                    "/d /c rmdir /s /q \"" + aside + "\"", Environment.SystemDirectory, UnelevatedShell.SW_HIDE);
                for (int i = 0; i < 20 && Directory.Exists(aside); i++) Thread.Sleep(500);
            }
            catch (Exception ex) { Log(aside + " kept (desktop shell unavailable): " + ex.Message); }
            // Files the user owns but may not delete (an installation under a policy that changes the default owner). Their
            // rights are not changed here: a planted hard link would open a file of Windows to the user.
            if (Directory.Exists(aside))
            {
                leftoverFolder = aside;
                Log(aside + " is no longer used and can be deleted.");
            }
        }

        // Folder set aside and not deleted, named in the final message.
        private static string? leftoverFolder;

        private static string LeftoverMessage()
        {
            return leftoverFolder == null ? "" : "\r\n\r\n" + T("The old folder " + leftoverFolder + " is no longer used: you can delete it.",
                "L'ancien dossier " + leftoverFolder + " ne sert plus : vous pouvez le supprimer.");
        }

        // Deletes a folder only administrators may write to (checked by the caller); links are removed, not followed.
        private static void RemoveDirectoryTree(string root)
        {
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            {
                Directory.Delete(root, false);
                Log(root + " was a link: only the link was removed.");
                return;
            }

            Directory.Delete(root, true);
        }

        // The install folder without the running uninstaller. A file just released by the wallpaper or read by an antivirus
        // is tried again for about ten seconds; the last error then says which one is in use.
        private static void RemoveAllButThisExecutable()
        {
            Stopwatch clock = Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    foreach (string folder in Directory.GetDirectories(InstallDir)) RemoveDirectoryTree(folder);
                    foreach (string file in Directory.GetFiles(InstallDir))
                    {
                        if (!string.Equals(Path.GetFullPath(file), Path.GetFullPath(SelfPath), StringComparison.OrdinalIgnoreCase)) File.Delete(file);
                    }
                    return;
                }
                catch (Exception ex) when (clock.ElapsedMilliseconds < 10000 && ex is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(500);
                }
            }
        }

        // Runs before anything is launched from the folder: every item is checked, not only the root.
        private static void VerifyInstallDirSecurity()
        {
            string? problem = FindUntrustedItem(InstallDir);
            if (problem == null && !new DirectoryInfo(InstallDir).GetAccessControl(AccessControlSections.Access).AreAccessRulesProtected)
            {
                problem = InstallDir + " inherits access rights";
            }
            if (problem != null)
            {
                Log("Install directory check failed: " + problem);
                throw new InvalidOperationException(T("The security of " + InstallDir + " could not be verified.",
                    "La sécurité de " + InstallDir + " n'a pas pu être vérifiée."));
            }
            Log("Install directory owners and ACLs verified.");
        }

        private static bool IsWebView2RuntimeInstalled()
        {
            string[] paths = new string[]
            {
                @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\" + WebView2ClientGuid,
                @"SOFTWARE\Microsoft\EdgeUpdate\Clients\" + WebView2ClientGuid
            };

            for (int i = 0; i < paths.Length; i++)
            {
                if (HasValidRuntimeVersion(Registry.LocalMachine, paths[i])) return true;
                if (HasValidRuntimeVersion(Registry.CurrentUser, paths[i])) return true;
            }

            return false;
        }

        private static bool HasValidRuntimeVersion(RegistryKey root, string path)
        {
            try
            {
                using (RegistryKey? key = root.OpenSubKey(path, false))
                {
                    if (key == null) return false;
                    string? version = Convert.ToString(key.GetValue("pv"), CultureInfo.InvariantCulture);
                    return !string.IsNullOrWhiteSpace(version) && version != "0.0.0.0";
                }
            }
            catch
            {
                return false;
            }
        }

        private static void InstallWebView2Runtime()
        {
            Log("WebView2 Runtime missing. Downloading Evergreen Bootstrapper.");
            // Downloaded inside the administrators-only install folder (not %TEMP%), so no
            // standard user can swap the file between the signature check and its launch.
            string downloadDir = Path.Combine(InstallDir, "webview2-setup");
            if (Directory.Exists(downloadDir)) RemoveDirectoryTree(downloadDir);
            CreateSecureDirectory(downloadDir);
            string bootstrapper = Path.Combine(downloadDir, "MicrosoftEdgeWebview2Setup.exe");
            try
            {
                // The timeout covers the whole download (the bootstrapper is a few MB), not just the headers.
                using (var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(5) })
                {
                    File.WriteAllBytes(bootstrapper, client.GetByteArrayAsync(WebView2BootstrapperUrl).GetAwaiter().GetResult());
                }
                SecureItem(bootstrapper, false);
                VerifyInstallDirSecurity();

                string signer;
                if (!IsSignedByMicrosoft(bootstrapper, out signer))
                {
                    throw new InvalidOperationException(T("The downloaded WebView2 installer is not validly signed by Microsoft (" + signer + "). It was not run.",
                        "L'installateur WebView2 téléchargé n'a pas de signature Microsoft valide (" + signer + "). Il n'a pas été lancé."));
                }
                Log("WebView2 bootstrapper signature verified: " + signer);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = bootstrapper;
                psi.Arguments = "/silent /install";
                psi.UseShellExecute = false;
                using (Process process = Process.Start(psi) ?? throw new InvalidOperationException(T("The WebView2 runtime installer did not start.", "L'installateur du runtime WebView2 n'a pas démarré.")))
                {
                    process.WaitForExit();
                    if (process.ExitCode != 0 && process.ExitCode != 1638)
                    {
                        throw new InvalidOperationException(T("The WebView2 runtime installer failed with exit code " + process.ExitCode + ".",
                            "L'installateur du runtime WebView2 a échoué avec le code " + process.ExitCode + "."));
                    }
                }
            }
            finally
            {
                try { Directory.Delete(downloadDir, true); } catch (Exception ex) { Log("WebView2 download cleanup failed: " + ex.Message); }
            }

            if (!IsWebView2RuntimeInstalled())
            {
                throw new InvalidOperationException(T("The WebView2 runtime was not detected after its installation.", "Le runtime WebView2 n'a pas été détecté après son installation."));
            }
        }

        private static void ExtractPayload()
        {
            Log("Extracting payload to " + InstallDir + ".");

            Assembly assembly = Assembly.GetExecutingAssembly();
            using (Stream? payload = assembly.GetManifestResourceStream(PayloadResourceName))
            {
                if (payload == null)
                {
                    throw new InvalidOperationException(T("Embedded payload not found: ", "Contenu intégré introuvable : ") + PayloadResourceName);
                }

                using (ZipArchive archive = new ZipArchive(payload, ZipArchiveMode.Read))
                {
                    for (int i = 0; i < archive.Entries.Count; i++)
                    {
                        ZipArchiveEntry entry = archive.Entries[i];
                        string targetPath = Path.GetFullPath(Path.Combine(InstallDir, entry.FullName));
                        string? targetDir = Path.GetDirectoryName(targetPath);
                        // Same rule as IsInside, written here so that CodeQL recognizes the check of the entry's path.
                        if (!targetPath.StartsWith(Path.GetFullPath(InstallDir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || targetDir == null)
                        {
                            throw new InvalidOperationException(T("Unsafe archive entry: ", "Entrée d'archive dangereuse : ") + entry.FullName);
                        }

                        if (string.IsNullOrEmpty(entry.Name))
                        {
                            CreateSecureDirectory(targetPath);
                            continue;
                        }

                        CreateSecureDirectory(targetDir);
                        // A new file rather than the old one rewritten: an existing hard link would lead the write elsewhere.
                        File.Delete(targetPath);
                        using (Stream input = entry.Open())
                        using (FileStream output = new FileStream(targetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            input.CopyTo(output);
                        }
                        SecureItem(targetPath, false);
                    }
                }
            }
        }

        private static void RegisterStartup()
        {
            string exe = Path.Combine(InstallDir, "nexuswpp.exe");
            string command = "\"" + exe + "\"";

            CleanupStartupEntries();

            using (RegistryKey? run = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
            {
                if (run == null) throw new InvalidOperationException(T("Unable to open the HKLM Run key.", "Impossible d'ouvrir la clé HKLM Run."));
                run.SetValue("NexusWpp", command, RegistryValueKind.String);
            }

            Log("Startup registered through HKLM Run only.");
        }

        private static void CleanupStartupEntries()
        {
            try
            {
                using (RegistryKey? run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (run != null) run.DeleteValue("NexusWpp", false);
                }
            }
            catch (Exception ex)
            {
                Log("HKCU Run cleanup failed: " + ex.Message);
            }

            DeleteStartupShortcut(Environment.GetFolderPath(Environment.SpecialFolder.Startup));
            DeleteStartupShortcut(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup));

            try
            {
                using (RegistryKey? run = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (run != null) run.DeleteValue("NexusWpp", false);
                }
            }
            catch (Exception ex)
            {
                Log("HKLM Run cleanup failed: " + ex.Message);
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
                psi.Arguments = "/Delete /TN NexusWpp /F";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process? process = Process.Start(psi))
                {
                    process?.WaitForExit(10000);
                }
            }
            catch (Exception ex)
            {
                Log("Scheduled task cleanup failed: " + ex.Message);
            }
        }

        private static void DeleteStartupShortcut(string startupFolder)
        {
            try
            {
                if (string.IsNullOrEmpty(startupFolder)) return;
                string shortcut = Path.Combine(startupFolder, "NexusWpp.lnk");
                if (File.Exists(shortcut)) File.Delete(shortcut);
            }
            catch (Exception ex)
            {
                Log("Startup shortcut cleanup failed: " + ex.Message);
            }
        }

        private static void RegisterStartMenuShortcut()
        {
            string shortcutPath = GetCommonStartMenuShortcutPath();
            string? shortcutDir = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrEmpty(shortcutDir)) Directory.CreateDirectory(shortcutDir);

            CreateShellShortcut(
                shortcutPath,
                Path.Combine(InstallDir, "nexuswpp.exe"),
                InstallDir,
                Path.Combine(InstallDir, "icon.ico"),
                T("NexusWpp dynamic desktop wallpaper", "Fond d'écran dynamique NexusWpp"));

            Log("Start Menu shortcut registered: " + shortcutPath);
        }

        private static void RemoveStartMenuShortcut()
        {
            DeleteStartMenuShortcut(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms));
            DeleteStartMenuShortcut(Environment.GetFolderPath(Environment.SpecialFolder.Programs));
        }

        private static string GetCommonStartMenuShortcutPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "NexusWpp.lnk");
        }

        private static void DeleteStartMenuShortcut(string programsFolder)
        {
            try
            {
                if (string.IsNullOrEmpty(programsFolder)) return;
                string shortcut = Path.Combine(programsFolder, "NexusWpp.lnk");
                if (File.Exists(shortcut)) File.Delete(shortcut);
            }
            catch (Exception ex)
            {
                Log("Start Menu shortcut cleanup failed: " + ex.Message);
            }
        }

        private static void CreateShellShortcut(string shortcutPath, string targetPath, string workingDirectory, string iconPath, string description)
        {
            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) throw new InvalidOperationException(T("WScript.Shell is unavailable.", "WScript.Shell est indisponible."));

            object? shell = null;
            object? shortcut = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath }, CultureInfo.InvariantCulture)
                    ?? throw new InvalidOperationException(T("WScript.Shell did not create the shortcut.", "WScript.Shell n'a pas créé le raccourci."));
                Type shortcutType = shortcut.GetType();
                shortcutType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath }, CultureInfo.InvariantCulture);
                shortcutType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDirectory }, CultureInfo.InvariantCulture);
                shortcutType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { iconPath }, CultureInfo.InvariantCulture);
                shortcutType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description }, CultureInfo.InvariantCulture);
                shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null, CultureInfo.InvariantCulture);
            }
            finally
            {
                if (shortcut != null && System.Runtime.InteropServices.Marshal.IsComObject(shortcut))
                {
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(shortcut);
                }

                if (shell != null && System.Runtime.InteropServices.Marshal.IsComObject(shell))
                {
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
                }
            }
        }

        private static void RegisterUninstallEntry()
        {
            string installerPath = Path.Combine(InstallDir, "NexusWppSetup.exe");
            string uninstallString = "\"" + installerPath + "\" /uninstall";

            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(UninstallKeyPath))
            {
                key.SetValue("DisplayName", ProductName, RegistryValueKind.String);
                key.SetValue("DisplayVersion", ProductVersion, RegistryValueKind.String);
                key.SetValue("Publisher", Publisher, RegistryValueKind.String);
                key.SetValue("InstallLocation", InstallDir, RegistryValueKind.String);
                key.SetValue("DisplayIcon", Path.Combine(InstallDir, "icon.ico"), RegistryValueKind.String);
                key.SetValue("UninstallString", uninstallString, RegistryValueKind.String);
                key.SetValue("QuietUninstallString", uninstallString + " /quiet", RegistryValueKind.String);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("EstimatedSize", GetInstallSizeKb(), RegistryValueKind.DWord);
            }
        }

        private static void RemoveUninstallEntry()
        {
            try
            {
                Registry.LocalMachine.DeleteSubKeyTree(UninstallKeyPath, false);
            }
            catch (Exception ex)
            {
                Log("Uninstall registry cleanup failed: " + ex.Message);
            }
        }

        private static int GetInstallSizeKb()
        {
            try
            {
                long bytes = 0;
                if (Directory.Exists(InstallDir))
                {
                    string[] files = Directory.GetFiles(InstallDir, "*", SearchOption.AllDirectories);
                    for (int i = 0; i < files.Length; i++)
                    {
                        bytes += new FileInfo(files[i]).Length;
                    }
                }
                return (int)Math.Max(1, bytes / 1024);
            }
            catch
            {
                return 1;
            }
        }

        private static void PersistInstallerForUninstall()
        {
            string source = SelfPath;
            string destination = Path.Combine(InstallDir, "NexusWppSetup.exe");
            if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(destination);
                File.Copy(source, destination, false);
            }
            SecureItem(destination, false);
        }

        // Removes the folder, retrying for a minute, then its Installed apps entry (when given) once the folder is gone. Always the
        // folder by its own name, never what it holds by theirs: others may write to it, and put a link to another folder in its
        // place meanwhile. rmdir then removes that link alone; a deletion file by file would empty its target.
        internal static string FolderRemoval(string folder, string? entry)
        {
            string dir = "\"" + folder + "\"";
            string loop = "for /l %i in (1,1,60) do @if exist " + dir + " (rmdir /s /q " + dir + " 2>nul & if exist " + dir + " ping -n 2 127.0.0.1 >nul)";
            return entry == null ? "/d /c " + loop : "/d /c (" + loop + ") & if not exist " + dir + " reg delete \"" + entry + "\" /f >nul";
        }

        // Up to 10 seconds, as RemoveAllButThisExecutable: the wallpaper just stopped may still release its files.
        private static string? WaitForFilesInUse(string folder)
        {
            Stopwatch clock = Stopwatch.StartNew();
            string? held;
            while ((held = FindFileInUse(folder)) != null && clock.ElapsedMilliseconds < 10000) Thread.Sleep(500);
            return held;
        }

        // A file of the folder that another program holds, or null. Links are not followed; nothing is written.
        internal static string? FindFileInUse(string folder)
        {
            var pending = new Stack<DirectoryInfo>();
            pending.Push(new DirectoryInfo(folder));
            while (pending.TryPop(out DirectoryInfo? directory))
            {
                if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                foreach (FileSystemInfo item in directory.EnumerateFileSystemInfos())
                {
                    if (item is DirectoryInfo child) { pending.Push(child); continue; }
                    if ((item.Attributes & FileAttributes.ReparsePoint) != 0 || string.Equals(item.FullName, SelfPath, StringComparison.OrdinalIgnoreCase)) continue;
                    try { using (new FileStream(item.FullName, FileMode.Open, FileAccess.Read, FileShare.None)) { } }
                    catch (UnauthorizedAccessException) { }
                    catch (FileNotFoundException) { }
                    catch (IOException) { return item.FullName; }
                }
            }
            return null;
        }

        // False when the removal could not be started: the folder and this executable stay.
        private static bool ScheduleInstallDirectoryRemoval()
        {
            // The setup executable inside the folder stays locked until this process has exited, and `timeout`
            // fails at once without a console: retry the removal about once a second (ping as the delay) for
            // up to a minute, until the folder is gone.
            string cmd = FolderRemoval(InstallDir, entryGoesWithFolder ? "HKLM\\" + UninstallKeyPath : null);
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            psi.Arguments = cmd;
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            // Not the inherited current folder: cmd running inside the install folder would keep it from being removed.
            psi.WorkingDirectory = Environment.SystemDirectory;
            try
            {
                Process.Start(psi)?.Dispose();
                return true;
            }
            catch (Exception ex)
            {
                Log("Install directory removal not started: " + ex.Message);
                return false;
            }
        }

        // The installer is elevated: starting the wallpaper directly would give it (and its WebView2
        // and file dialogs) the administrator token until sign-out. Ask the desktop shell, which runs
        // as the signed-in user without elevation, to start it instead. No fallback to an elevated
        // launch: if the shell is unavailable, the HKLM Run entry starts it at the next sign-in.
        private static bool StartWallpaper()
        {
            string exe = Path.Combine(InstallDir, "nexuswpp.exe");
            try
            {
                UnelevatedShell.Execute(exe, "", InstallDir, UnelevatedShell.SW_SHOWNORMAL);
                Log("Wallpaper started through the desktop shell (not elevated).");
                return true;
            }
            catch (Exception ex)
            {
                Log("Wallpaper not started (desktop shell unavailable): " + ex.Message + ". It starts at the next sign-in.");
                return false;
            }
        }

        // After the process is stopped, Explorer may still show the wallpaper window's last frame.
        // Repaint the interactive user's own wallpaper (same path, setting not written).
        private static unsafe void RepaintUserWallpaper()
        {
            try
            {
                const int SPI_GETDESKWALLPAPER = 0x0073, SPI_SETDESKWALLPAPER = 0x0014;
                string? wallpaper = null;
                string? sid = GetInteractiveUserSid();
                if (sid != null)
                {
                    using (RegistryKey? desktop = Registry.Users.OpenSubKey(sid + @"\Control Panel\Desktop", false))
                    {
                        if (desktop != null) wallpaper = Convert.ToString(desktop.GetValue("Wallpaper"), CultureInfo.InvariantCulture);
                    }
                }
                if (wallpaper == null)
                {
                    char* current = stackalloc char[1024];
                    if (SystemParametersInfo(SPI_GETDESKWALLPAPER, 1024, current, 0)) wallpaper = new string(current);
                }
                if (wallpaper != null)
                {
                    fixed (char* path = wallpaper) SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, path, 0);
                    Log("Desktop wallpaper repainted.");
                }
            }
            catch (Exception ex)
            {
                Log("Wallpaper repaint failed: " + ex.Message);
            }
        }

        // %LOCALAPPDATA%\NexusWpp of the signed-in user (custom logo, logs, WebView2 cache). It is a
        // user-writable folder, so it is removed by the user's own unelevated shell: an elevated
        // delete there could be redirected elsewhere through links. Kept while the Microsoft Store version is
        // installed for that user: Windows lets it use the same folder.
        private static void RemoveInteractiveUserData()
        {
            try
            {
                string? sid = GetInteractiveUserSid();
                if (sid == null || IsStorePackageInstalled(sid))
                {
                    Log(sid == null ? "User data kept: no signed-in user found." : "User data kept: the Microsoft Store version is installed.");
                    return;
                }
                UnelevatedShell.Execute(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                    "/d /c rmdir /s /q \"%LOCALAPPDATA%\\NexusWpp\"", Environment.SystemDirectory, UnelevatedShell.SW_HIDE);
                Log("User data removal requested through the desktop shell.");
            }
            catch (Exception ex)
            {
                Log("User data not removed: " + ex.Message);
            }
        }

        // Packages registered for a user, read from that user's hive: the installer may run under another account.
        private static bool IsStorePackageInstalled(string userSid)
        {
            using (RegistryKey? packages = Registry.Users.OpenSubKey(
                userSid + @"_Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages", false))
            {
                return packages != null && Array.Exists(packages.GetSubKeyNames(), name => name.StartsWith(StorePackagePrefix, StringComparison.OrdinalIgnoreCase));
            }
        }

        // Owner of the Explorer shell in this session: the person signed in at this desktop.
        private static string? GetInteractiveUserSid()
        {
            try
            {
                int session = GetCurrentSession();
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Handle, SessionId FROM Win32_Process WHERE Name = 'explorer.exe' AND SessionId = " + session.ToString(CultureInfo.InvariantCulture)))
                {
                    foreach (ManagementObject item in searcher.Get())
                    {
                        ManagementBaseObject? result = item.InvokeMethod("GetOwnerSid", null, null);
                        string? sid = result != null ? Convert.ToString(result["Sid"], CultureInfo.InvariantCulture) : null;
                        if (!string.IsNullOrEmpty(sid)) return sid;
                    }
                }
            }
            catch (Exception ex)
            {
                Log("Interactive user lookup failed: " + ex.Message);
            }
            return null;
        }

        [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static unsafe partial bool SystemParametersInfo(int action, int param, char* value, int winIni);

        // Authenticode check of a downloaded file: a valid, trusted signature (WinVerifyTrust)
        // whose signer certificate belongs to Microsoft Corporation.
        internal static bool IsSignedByMicrosoft(string path, out string signer)
        {
            signer = "unsigned";
            X509Certificate2? verified;
            if (!WinTrust.Verify(path, out verified)) return false;
            try
            {
                using (var certificate = verified)
                {
                    signer = certificate.Subject;
                    string commonName = certificate.GetNameInfo(X509NameType.SimpleName, false);
                    return string.Equals(commonName, "Microsoft Corporation", StringComparison.Ordinal) &&
                        certificate.Subject.Contains("O=Microsoft Corporation", StringComparison.Ordinal);
                }
            }
            catch (Exception ex)
            {
                signer = ex.Message;
                return false;
            }
        }

        private static bool installDirReady;
        private static bool entryGoesWithFolder;

        private static string LogPath
        {
            get
            {
                return installDirReady
                    ? Path.Combine(InstallDir, "install.log")
                    : Path.Combine(Path.GetTempPath(), "NexusWppInstall.log");
            }
        }

        // Never creates C:\nexuswpp: until the folder is prepared with its secure ACL, the log goes to %TEMP%.
        private static void Log(string message)
        {
            string line = "[" + DateTime.Now.ToString("s") + "] " + message + Environment.NewLine;
            try
            {
                File.AppendAllText(LogPath, line);
            }
            catch
            {
                try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "NexusWppInstall.log"), line); }
                catch { }
            }
        }

        private static void Show(bool silent, string message)
        {
            if (!silent)
            {
                MessageBox.Show(message, T("NexusWpp Installer", "Installateur NexusWpp"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }

    // WinVerifyTrust with the generic Authenticode policy: the file carries an embedded signature
    // that is intact and chains to a trusted root.
    internal static partial class WinTrust
    {
        private static readonly Guid GenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

        // Blittable: the path is a pinned UTF-16 string for the duration of the call.
        [StructLayout(LayoutKind.Sequential)]
        private struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            public IntPtr pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public IntPtr pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
            public IntPtr pSignatureSettings;
        }

        [LibraryImport("wintrust.dll")]
        private static partial int WinVerifyTrust(IntPtr hwnd, in Guid action, ref WINTRUST_DATA data);

        [LibraryImport("wintrust.dll")]
        private static partial IntPtr WTHelperProvDataFromStateData(IntPtr stateData);

        [LibraryImport("wintrust.dll")]
        private static partial IntPtr WTHelperGetProvSignerFromChain(IntPtr provData, uint signerIndex, [MarshalAs(UnmanagedType.Bool)] bool counterSigner, uint counterSignerIndex);

        [LibraryImport("wintrust.dll")]
        private static partial IntPtr WTHelperGetProvCertFromChain(IntPtr signer, uint certIndex);

        // The signer certificate is read from the verification that just succeeded, so the name
        // checked afterwards belongs to the very signature WinVerifyTrust accepted.
        internal static unsafe bool Verify(string path, [NotNullWhen(true)] out X509Certificate2? signer)
        {
            signer = null;
            const uint WTD_UI_NONE = 2, WTD_REVOKE_NONE = 0, WTD_CHOICE_FILE = 1, WTD_STATEACTION_VERIFY = 1, WTD_STATEACTION_CLOSE = 2;
            fixed (char* filePath = path)
            {
                var file = new WINTRUST_FILE_INFO { cbStruct = (uint)sizeof(WINTRUST_FILE_INFO), pcwszFilePath = (IntPtr)filePath };
                var data = new WINTRUST_DATA
                {
                    cbStruct = (uint)sizeof(WINTRUST_DATA),
                    dwUIChoice = WTD_UI_NONE,
                    fdwRevocationChecks = WTD_REVOKE_NONE, // offline CRL servers must not block the install
                    dwUnionChoice = WTD_CHOICE_FILE,
                    pFile = (IntPtr)(&file),
                    dwStateAction = WTD_STATEACTION_VERIFY
                };
                int result = WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, ref data);
                if (result == 0)
                {
                    IntPtr provider = WTHelperProvDataFromStateData(data.hWVTStateData);
                    IntPtr signerData = provider == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvSignerFromChain(provider, 0, false, 0);
                    IntPtr leaf = signerData == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvCertFromChain(signerData, 0);
                    // CRYPT_PROVIDER_CERT: DWORD cbStruct, then the PCCERT_CONTEXT pointer.
                    IntPtr context = leaf == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(leaf, IntPtr.Size);
                    if (context != IntPtr.Zero) signer = new X509Certificate2(context);
                }
                data.dwStateAction = WTD_STATEACTION_CLOSE;
                WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, ref data);
                return result == 0 && signer != null;
            }
        }
    }

    // Runs a program through the desktop Explorer (IShellWindows -> desktop view -> Shell.Application
    // ShellExecute), so it starts as the signed-in user without the installer's administrator token.
    internal static class UnelevatedShell
    {
        internal const int SW_HIDE = 0, SW_SHOWNORMAL = 1;
        private const int SWC_DESKTOP = 8, SWFO_NEEDDISPATCH = 1, SVGIO_BACKGROUND = 0;
        private static readonly Guid SID_STopLevelBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");

        [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface IShellWindows
        {
            int Count { get; }
            [return: MarshalAs(UnmanagedType.IDispatch)] object Item([MarshalAs(UnmanagedType.Struct)] object index);
            [return: MarshalAs(UnmanagedType.IUnknown)] object _NewEnum();
            void Register();
            void RegisterPending();
            void Revoke();
            void OnNavigate();
            void OnActivated();
            [return: MarshalAs(UnmanagedType.IDispatch)]
            object? FindWindowSW([MarshalAs(UnmanagedType.Struct)] ref object pvarLoc, [MarshalAs(UnmanagedType.Struct)] ref object? pvarLocRoot,
                int swClass, out int phwnd, int swfwOptions);
        }

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IServiceProvider
        {
            [return: MarshalAs(UnmanagedType.IUnknown)]
            object QueryService([MarshalAs(UnmanagedType.LPStruct)] Guid service, [MarshalAs(UnmanagedType.LPStruct)] Guid riid);
        }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellBrowser
        {
            void GetWindow();
            void ContextSensitiveHelp();
            void InsertMenusSB();
            void SetMenuSB();
            void RemoveMenusSB();
            void SetStatusTextSB();
            void EnableModelessSB();
            void TranslateAcceleratorSB();
            void BrowseObject();
            void GetViewStateStream();
            void GetControlWindow();
            void SendControlMsg();
            IShellView QueryActiveShellView();
        }

        [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellView
        {
            void GetWindow();
            void ContextSensitiveHelp();
            void TranslateAccelerator();
            void EnableModeless();
            void UIActivate();
            void Refresh();
            void CreateViewWindow();
            void DestroyViewWindow();
            void GetCurrentInfo();
            void AddPropertySheetPages();
            void SaveViewState();
            void SelectItem();
            [return: MarshalAs(UnmanagedType.Interface)]
            object GetItemObject(uint uItem, [MarshalAs(UnmanagedType.LPStruct)] Guid riid);
        }

        internal static void Execute(string file, string arguments, string directory, int show)
        {
            Exception? failure = null;
            // Shell COM objects expect a single-threaded apartment; bound the wait if Explorer hangs.
            var thread = new Thread(() =>
            {
                try { ExecuteOnSta(file, arguments, directory, show); }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            if (!thread.Join(15000)) throw new TimeoutException("The desktop shell did not respond.");
            if (failure != null) throw failure;
        }

        private static void ExecuteOnSta(string file, string arguments, string directory, int show)
        {
            Type shellWindowsType = Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"), true) ?? throw new InvalidOperationException("ShellWindows is not registered.");
            var shellWindows = (IShellWindows)(Activator.CreateInstance(shellWindowsType) ?? throw new InvalidOperationException("ShellWindows could not be created."));
            object location = 0; // CSIDL_DESKTOP
            object? root = null;
            object? desktop = shellWindows.FindWindowSW(ref location, ref root, SWC_DESKTOP, out _, SWFO_NEEDDISPATCH);
            if (desktop == null) throw new InvalidOperationException("No desktop shell window.");
            var browser = (IShellBrowser)((IServiceProvider)desktop).QueryService(SID_STopLevelBrowser, typeof(IShellBrowser).GUID);
            IShellView view = browser.QueryActiveShellView();
            object folderView = view.GetItemObject(SVGIO_BACKGROUND, new Guid("00020400-0000-0000-C000-000000000046")); // IDispatch
            object application = folderView.GetType().InvokeMember("Application", BindingFlags.GetProperty, null, folderView, null, CultureInfo.InvariantCulture)
                ?? throw new InvalidOperationException("The desktop folder view has no Shell application.");
            application.GetType().InvokeMember("ShellExecute", BindingFlags.InvokeMethod, null, application,
                new object[] { file, arguments, directory, "open", show }, CultureInfo.InvariantCulture);
        }
    }

    internal interface IProgressReporter
    {
        void Report(int percent, string message);
    }

    internal sealed class NullProgressReporter : IProgressReporter
    {
        public void Report(int percent, string message)
        {
        }
    }

    internal sealed class InstallerProgressForm : Form, IProgressReporter
    {
        private readonly Label titleLabel;
        private readonly Label statusLabel;
        private readonly Label percentLabel;
        private readonly Panel progressTrack;
        private readonly Panel progressFill;
        private readonly Button closeButton;
        private readonly bool uninstall;
        private bool completed;

        public int ExitCode { get; private set; }

        public InstallerProgressForm(bool uninstall)
        {
            ExitCode = 1;
            this.uninstall = uninstall;
            // Layout written at 96 DPI, scaled to the monitor DPI (and again when the dialog changes monitor).
            // Auto-scaling only happens inside a SuspendLayout/ResumeLayout pair.
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = uninstall
                ? Program.T("NexusWpp " + Program.ProductVersion + " uninstall", "Désinstallation NexusWpp " + Program.ProductVersion)
                : Program.T("NexusWpp " + Program.ProductVersion + " setup", "Installation NexusWpp " + Program.ProductVersion);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ControlBox = false;
            ClientSize = new Size(520, 230);
            BackColor = Color.FromArgb(22, 26, 31);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10F, FontStyle.Regular, GraphicsUnit.Point);

            titleLabel = new Label();
            titleLabel.AutoSize = false;
            titleLabel.Left = 28;
            titleLabel.Top = 24;
            titleLabel.Width = 464;
            titleLabel.Height = 34;
            titleLabel.Text = uninstall
                ? Program.T("Uninstalling NexusWpp " + Program.ProductVersion, "Désinstallation de NexusWpp " + Program.ProductVersion)
                : Program.T("Installing NexusWpp " + Program.ProductVersion, "Installation de NexusWpp " + Program.ProductVersion);
            titleLabel.Font = new Font("Segoe UI Semibold", 16F, FontStyle.Bold, GraphicsUnit.Point);
            titleLabel.ForeColor = Color.White;

            statusLabel = new Label();
            statusLabel.AutoSize = false;
            statusLabel.Left = 30;
            statusLabel.Top = 72;
            statusLabel.Width = 460;
            statusLabel.Height = 44;
            statusLabel.Text = Program.T("Preparing...", "Préparation...");
            statusLabel.ForeColor = Color.FromArgb(210, 220, 230);

            progressTrack = new Panel();
            progressTrack.Left = 30;
            progressTrack.Top = 130;
            progressTrack.Width = 460;
            progressTrack.Height = 12;
            progressTrack.BackColor = Color.FromArgb(48, 55, 64);

            progressFill = new Panel();
            progressFill.Left = 0;
            progressFill.Top = 0;
            progressFill.Width = 0;
            progressFill.Height = progressTrack.Height;
            progressFill.BackColor = Color.FromArgb(0, 199, 190);
            progressTrack.Controls.Add(progressFill);

            percentLabel = new Label();
            percentLabel.AutoSize = false;
            percentLabel.Left = 30;
            percentLabel.Top = 150;
            percentLabel.Width = 460;
            percentLabel.Height = 28;
            percentLabel.Text = Program.T("0%", "0 %");
            percentLabel.TextAlign = ContentAlignment.MiddleRight;
            percentLabel.ForeColor = Color.FromArgb(150, 166, 178);

            closeButton = new Button();
            closeButton.Left = 370;
            closeButton.Top = 178;
            closeButton.Width = 120;
            closeButton.Height = 34;
            closeButton.Text = Program.T("Close", "Fermer");
            closeButton.Enabled = false;
            closeButton.FlatStyle = FlatStyle.Flat;
            closeButton.FlatAppearance.BorderColor = Color.FromArgb(80, 94, 108);
            closeButton.BackColor = Color.FromArgb(36, 43, 51);
            closeButton.ForeColor = Color.White;
            closeButton.Click += delegate { Close(); };

            Controls.Add(titleLabel);
            Controls.Add(statusLabel);
            Controls.Add(progressTrack);
            Controls.Add(percentLabel);
            Controls.Add(closeButton);
            ResumeLayout(false);
        }

        public void Report(int percent, string message)
        {
            if (IsDisposed) return;

            if (InvokeRequired)
            {
                BeginInvoke(new Action<int, string>(Report), percent, message);
                return;
            }

            int safePercent = Math.Max(0, Math.Min(100, percent));
            statusLabel.Text = message;
            percentLabel.Text = safePercent.ToString(CultureInfo.InvariantCulture) + Program.T("%", " %");
            progressFill.Width = (int)Math.Round(progressTrack.Width * (safePercent / 100.0));
            progressFill.Refresh();
        }

        public void Complete(bool success, string message, int exitCode)
        {
            if (IsDisposed) return;

            if (InvokeRequired)
            {
                BeginInvoke(new Action<bool, string, int>(Complete), success, message, exitCode);
                return;
            }

            completed = true;
            ExitCode = exitCode;
            Report(100, message);
            progressFill.BackColor = success ? Color.FromArgb(48, 209, 88) : Color.FromArgb(255, 69, 58);
            titleLabel.Text = success ? Program.T("Done", "Terminé")
                : uninstall ? Program.T("Uninstall failed", "Erreur de désinstallation")
                : Program.T("Installation failed", "Erreur d'installation");
            MakeRoomForMessage(hideProgress: !success);
            closeButton.Enabled = true;
            closeButton.Focus();
            ControlBox = true;
        }

        // An error message, or any text too long for its two lines, takes the place of the progress bar, and the window grows until its last line, the path of the
        // log, is readable.
        private void MakeRoomForMessage(bool hideProgress)
        {
            int gap = closeButton.Height / 2;
            int needed = statusLabel.GetPreferredSize(new Size(statusLabel.Width, 0)).Height;
            if (!hideProgress && needed <= statusLabel.Height) return;
            progressTrack.Visible = percentLabel.Visible = false;
            int missing = needed - (closeButton.Top - gap - statusLabel.Top);
            if (missing > 0)
            {
                closeButton.Top += missing;
                ClientSize = new Size(ClientSize.Width, ClientSize.Height + missing);
            }
            statusLabel.Height = Math.Max(needed, closeButton.Top - gap - statusLabel.Top);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!completed)
            {
                e.Cancel = true;
                return;
            }

            base.OnFormClosing(e);
        }
    }
}
