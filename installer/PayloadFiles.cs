using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace NexusWppInstaller
{
    // Files of the application, from the embedded archive to the install folder. Also compiled into the tests.
    internal static partial class Program
    {
        // One installation or uninstallation at a time on the PC, whoever started it. Null when another one runs. Held by the
        // calling thread; Windows frees it when the process ends, even killed.
        internal static Mutex? TakeInstallerLock(string name)
        {
            Mutex? mutex = null;
            try
            {
                mutex = new Mutex(false, name);
                if (mutex.WaitOne(0)) return mutex;
            }
            catch (AbandonedMutexException) { return mutex; } // the previous one was killed: it is ours
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException) { Log("Installer lock unavailable: " + ex.Message); }
            mutex?.Dispose();
            return null;
        }

        // Everything is written next to the installed files first, this installer included (it uninstalls the application
        // later): a full disk or a damaged archive leaves the previous version whole. The files then take their place by
        // renames, which need no room. The application's executable leaves first and comes last, in both directions: while
        // the files of two versions are mixed there is none, so nothing (this installer, Windows at sign-in) can start them,
        // and its absence tells the next installation to put the previous files back first.
        internal static void ReplaceFiles(ZipArchive archive, string root, string installer, int retryMs = 10000)
        {
            string update = Path.Combine(root, "update");
            string staging = Path.GetFullPath(Path.Combine(update, "new")), previous = Path.Combine(update, "old");
            if (Directory.Exists(update)) // left by an interrupted installation
            {
                if (!PutPreviousFilesBack(root, retryMs)) throw NotPutBack(null);
                RemoveDirectoryTree(update);
            }
            try
            {
                CreateSecureDirectory(update);
                CreateSecureDirectory(staging);
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string stagedPath = Path.GetFullPath(Path.Combine(staging, entry.FullName));
                    string? stagedDir = Path.GetDirectoryName(stagedPath);
                    // Same rule as IsInside, written here so that CodeQL recognizes the check of the entry's path.
                    if (!stagedPath.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || stagedDir == null)
                    {
                        throw new InvalidOperationException(T("Unsafe archive entry: ", "Entrée d'archive dangereuse : ") + entry.FullName);
                    }

                    if (string.IsNullOrEmpty(entry.Name))
                    {
                        CreateSecureDirectory(stagedPath);
                        continue;
                    }

                    CreateSecureDirectory(stagedDir);
                    using (Stream input = entry.Open()) WriteStaged(input, stagedPath);
                }
                // Not when the installed copy itself is running.
                if (!string.Equals(Path.GetFullPath(installer), Path.GetFullPath(Path.Combine(root, InstallerName)), StringComparison.OrdinalIgnoreCase))
                {
                    using (Stream input = File.OpenRead(installer)) WriteStaged(input, Path.Combine(staging, InstallerName));
                }

                string[] folders = Directory.GetDirectories(staging, "*", SearchOption.AllDirectories); // parents first
                string[] files = Directory.GetFiles(staging, "*", SearchOption.AllDirectories);
                // What this version adds, to be removed if it is undone: written whole before the "old" folder exists.
                IEnumerable<string> added = folders.Concat(files).Select(item => Path.GetRelativePath(staging, item)).Where(item => !Path.Exists(Path.Combine(root, item)));
                using (var list = new MemoryStream(Encoding.UTF8.GetBytes(string.Join('\n', added)))) WriteStaged(list, Path.Combine(update, AddedList));
                CreateSecureDirectory(previous);

                string host = Path.Combine(root, HostName);
                if (File.Exists(host)) MoveFile(host, Path.Combine(previous, HostName), retryMs);
                foreach (string folder in folders) CreateSecureDirectory(Path.Combine(root, Path.GetRelativePath(staging, folder)));
                foreach (string file in files)
                {
                    // Only names change: an existing hard link never leads the write elsewhere.
                    string relative = Path.GetRelativePath(staging, file), target = Path.Combine(root, relative);
                    if (IsHost(relative)) continue;
                    if (File.Exists(target))
                    {
                        string aside = Path.Combine(previous, relative);
                        CreateSecureDirectory(Path.GetDirectoryName(aside)!);
                        MoveFile(target, aside, retryMs);
                    }
                    MoveFile(file, target, retryMs);
                }
                MoveFile(Path.Combine(staging, HostName), host, retryMs);
            }
            catch (Exception ex)
            {
                if (!PutPreviousFilesBack(root, retryMs)) throw NotPutBack(ex); // the "update" folder is kept for the next attempt
                RemoveUpdateFolder(update);
                throw;
            }
            RemoveUpdateFolder(update);
        }

        // Undoes a replacement that did not reach its end, by this process or an earlier one. False when a file could not be
        // put back: the executable then stays in the "old" folder with it.
        private static bool PutPreviousFilesBack(string root, int retryMs)
        {
            string update = Path.Combine(root, "update"), previous = Path.Combine(update, "old");
            if (File.Exists(Path.Combine(root, HostName)) || !Directory.Exists(previous)) return true; // nothing replaced, or everything
            bool complete = true;
            void Try(string item, Action action)
            {
                try { action(); }
                catch (Exception ex) { complete = false; Log("Previous version not restored: " + item + ": " + ex.Message); }
            }

            string list = Path.Combine(update, AddedList);
            foreach (string added in File.Exists(list) ? File.ReadAllLines(list).Reverse() : [])
            {
                string item = Path.Combine(root, added);
                Try(item, () => { if (File.Exists(item)) File.Delete(item); else if (Directory.Exists(item)) Directory.Delete(item); });
            }
            foreach (string file in Directory.GetFiles(previous, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(previous, file);
                if (!IsHost(relative)) Try(relative, () => MoveFile(file, Path.Combine(root, relative), retryMs));
            }
            string host = Path.Combine(previous, HostName);
            if (complete && File.Exists(host)) Try(HostName, () => MoveFile(host, Path.Combine(root, HostName), retryMs));
            return complete;
        }

        private static IOException NotPutBack(Exception? cause)
        {
            return new IOException(T("The previous version could not be put back whole: a file is in use. NexusWpp will not start until the installer is run again. ",
                "L'ancienne version n'a pas pu être entièrement remise en place : un fichier est utilisé. NexusWpp ne démarrera pas tant que l'installateur n'aura pas été relancé. ") + cause?.Message, cause);
        }

        // Of no use any more: what stays goes at the next installation.
        private static void RemoveUpdateFolder(string update)
        {
            try { if (Directory.Exists(update)) RemoveDirectoryTree(update); }
            catch (Exception ex) { Log("Update folder cleanup failed: " + ex.Message); }
        }

        private static bool IsHost(string relative) => string.Equals(relative, HostName, StringComparison.OrdinalIgnoreCase);

        private const string HostName = "nexuswpp.exe", AddedList = "added.txt";
        private const string InstallerName = "NexusWppSetup.exe";

        private static void WriteStaged(Stream input, string path)
        {
            using (FileStream output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                input.CopyTo(output);
            }
            SecureItem(path, false);
        }

        // A file just released by the wallpaper or read by an antivirus is tried again for about ten seconds.
        private static void MoveFile(string source, string target, int retryMs)
        {
            Stopwatch clock = Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    File.Move(source, target, true);
                    return;
                }
                catch (Exception ex) when (clock.ElapsedMilliseconds < retryMs && ex is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(500);
                }
            }
        }
    }
}
