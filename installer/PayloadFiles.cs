using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Threading;

namespace NexusWppInstaller
{
    // Files of the application, from the embedded archive to the install folder. Also compiled into the tests.
    internal static partial class Program
    {
        // Everything is written next to the installed files first, this installer included (it uninstalls the application
        // later): a full disk or a damaged archive leaves the previous version whole. The files then take their place by
        // renames, which need no room; when one is refused, those already done are undone.
        internal static void ReplaceFiles(ZipArchive archive, string root, string installer, int retryMs = 10000)
        {
            string update = Path.Combine(root, "update");
            string staging = Path.GetFullPath(Path.Combine(update, "new")), previous = Path.Combine(update, "old");
            if (Directory.Exists(update)) RemoveDirectoryTree(update); // left by an interrupted installation
            var replaced = new Stack<(string Target, string? Previous)>();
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

                foreach (string folder in Directory.GetDirectories(staging, "*", SearchOption.AllDirectories))
                {
                    CreateSecureDirectory(Path.Combine(root, Path.GetRelativePath(staging, folder)));
                }
                foreach (string file in Directory.GetFiles(staging, "*", SearchOption.AllDirectories))
                {
                    // Only names change: an existing hard link never leads the write elsewhere.
                    string relative = Path.GetRelativePath(staging, file), target = Path.Combine(root, relative);
                    string? aside = File.Exists(target) ? Path.Combine(previous, relative) : null;
                    if (aside != null)
                    {
                        CreateSecureDirectory(Path.GetDirectoryName(aside)!);
                        MoveFile(target, aside, retryMs);
                    }
                    replaced.Push((target, aside));
                    MoveFile(file, target, retryMs);
                }
                replaced.Clear();
            }
            finally
            {
                // Empty after a success. A file that cannot be put back stays in the "old" folder, which is then kept.
                bool restored = true;
                while (replaced.TryPop(out var file))
                {
                    try
                    {
                        if (file.Previous == null) File.Delete(file.Target);
                        else MoveFile(file.Previous, file.Target, retryMs);
                    }
                    catch (Exception ex) { restored = false; Log("Previous file not restored: " + file.Target + ": " + ex.Message); }
                }
                try { if (restored && Directory.Exists(update)) RemoveDirectoryTree(update); }
                catch (Exception ex) { Log("Update folder cleanup failed: " + ex.Message); }
            }
        }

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
