using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Threading;

namespace NexusWppInstaller
{
    // Files of the application, from the embedded archive to the install folder. Also compiled into the tests.
    internal static partial class Program
    {
        // Everything is extracted next to the installed files first: a full disk or a damaged archive leaves the previous
        // version whole. The files then take their place by a rename, which needs no room.
        internal static void ReplaceFiles(ZipArchive archive, string root)
        {
            string staging = Path.GetFullPath(Path.Combine(root, "update"));
            if (Directory.Exists(staging)) RemoveDirectoryTree(staging); // left by an interrupted installation
            try
            {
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
                    using (Stream input = entry.Open())
                    using (FileStream output = new FileStream(stagedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        input.CopyTo(output);
                    }
                    SecureItem(stagedPath, false);
                }

                foreach (string folder in Directory.GetDirectories(staging, "*", SearchOption.AllDirectories))
                {
                    CreateSecureDirectory(Path.Combine(root, Path.GetRelativePath(staging, folder)));
                }
                foreach (string file in Directory.GetFiles(staging, "*", SearchOption.AllDirectories))
                {
                    // The rename replaces the old file itself: an existing hard link never leads the write elsewhere.
                    MoveIntoPlace(file, Path.Combine(root, Path.GetRelativePath(staging, file)));
                }
            }
            finally
            {
                try { if (Directory.Exists(staging)) RemoveDirectoryTree(staging); }
                catch (Exception ex) { Log("Extraction folder cleanup failed: " + ex.Message); }
            }
        }

        // A file just released by the wallpaper or read by an antivirus is tried again for about ten seconds: giving up
        // here would leave files of both versions.
        private static void MoveIntoPlace(string source, string target)
        {
            Stopwatch clock = Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    File.Move(source, target, true);
                    return;
                }
                catch (Exception ex) when (clock.ElapsedMilliseconds < 10000 && ex is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(500);
                }
            }
        }
    }
}
