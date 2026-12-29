using System;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace NexusWppInstaller
{
    // The rest of the installer needs administrator rights and the real install folder: plain folders stand in for it here.
    internal static partial class Program
    {
        static string T(string english, string french) => english + " / " + french;
        static void Log(string message) => Console.WriteLine(message);
        static void CreateSecureDirectory(string path) => Directory.CreateDirectory(path);
        static void SecureItem(string path, bool directory) => Assert.True(directory ? Directory.Exists(path) : File.Exists(path));
        static void RemoveDirectoryTree(string root) => Directory.Delete(root, true);
    }
}

namespace NexusWpp.Tests
{
    public sealed class InstallerFilesTests
    {
        static ZipArchive Payload(params (string Name, string Text)[] files)
        {
            var stream = new MemoryStream();
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
                foreach (var (name, text) in files)
                {
                    using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                    writer.Write(text);
                }
            return new ZipArchive(stream, ZipArchiveMode.Read);
        }

        // An update that stops halfway (disk full, damaged archive) left files of both versions, one of them cut short.
        [Fact]
        public void AnUpdateThatStopsHalfwayLeavesThePreviousVersionWhole()
        {
            string root = Repository.Output("tests", "installer-" + Guid.NewGuid().ToString("N"));
            string setup = root + "-setup.exe"; // the installer being run, from elsewhere
            try
            {
                File.WriteAllText(setup, "new setup");
                File.WriteAllText(Path.Combine(root, "NexusWppSetup.exe"), "old setup");
                File.WriteAllText(Path.Combine(root, "app.txt"), "old");
                Directory.CreateDirectory(Path.Combine(root, "update"));
                File.WriteAllText(Path.Combine(root, "update", "app.txt"), "left by an interrupted installation");

                using (var broken = Payload(("app.txt", "new"), ("../../outside.txt", "x")))
                    Assert.Throws<InvalidOperationException>(() => NexusWppInstaller.Program.ReplaceFiles(broken, root, setup));
                AssertPreviousVersion(root);

                // The installer itself, copied for the uninstallation, cannot be written: nothing is replaced, and the
                // Uninstall command still has its file.
                using (var complete = Payload(("app.txt", "new")))
                    Assert.Throws<FileNotFoundException>(() => NexusWppInstaller.Program.ReplaceFiles(complete, root, setup + ".missing"));
                AssertPreviousVersion(root);

                // The second file stays in use: the first one, already replaced, comes back, and the added one goes.
                using (new FileStream(Path.Combine(root, "NexusWppSetup.exe"), FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var complete = Payload(("app.txt", "new"), ("added.txt", "new")))
                    Assert.Throws<IOException>(() => NexusWppInstaller.Program.ReplaceFiles(complete, root, setup, retryMs: 0));
                AssertPreviousVersion(root);

                // An antivirus still reads the installed file for a moment: the update waits instead of stopping halfway.
                var reader = new FileStream(Path.Combine(root, "app.txt"), FileMode.Open, FileAccess.Read, FileShare.Read);
                using (new System.Threading.Timer(_ => reader.Dispose(), null, 700, System.Threading.Timeout.Infinite))
                using (var complete = Payload(("app.txt", "new"), ("folder/page.txt", "page")))
                    NexusWppInstaller.Program.ReplaceFiles(complete, root, setup);
                Assert.Equal("new", File.ReadAllText(Path.Combine(root, "app.txt")));
                Assert.Equal("page", File.ReadAllText(Path.Combine(root, "folder", "page.txt")));
                Assert.Equal("new setup", File.ReadAllText(Path.Combine(root, "NexusWppSetup.exe")));
                Assert.False(Directory.Exists(Path.Combine(root, "update")));
            }
            finally { Directory.Delete(root, true); File.Delete(setup); }
        }

        static void AssertPreviousVersion(string root)
        {
            Assert.Equal("old", File.ReadAllText(Path.Combine(root, "app.txt")));
            Assert.Equal("old setup", File.ReadAllText(Path.Combine(root, "NexusWppSetup.exe")));
            Assert.Equal([Path.Combine(root, "NexusWppSetup.exe"), Path.Combine(root, "app.txt")], Directory.GetFileSystemEntries(root).Order(StringComparer.Ordinal));
        }
    }
}
