using System;
using System.IO;
using System.IO.Compression;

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
            try
            {
                File.WriteAllText(Path.Combine(root, "app.txt"), "old");
                Directory.CreateDirectory(Path.Combine(root, "update"));
                File.WriteAllText(Path.Combine(root, "update", "app.txt"), "left by an interrupted installation");

                using (var broken = Payload(("app.txt", "new"), ("../../outside.txt", "x")))
                    Assert.Throws<InvalidOperationException>(() => NexusWppInstaller.Program.ReplaceFiles(broken, root));
                Assert.Equal("old", File.ReadAllText(Path.Combine(root, "app.txt")));
                Assert.Equal([Path.Combine(root, "app.txt")], Directory.GetFileSystemEntries(root));

                // An antivirus still reads the installed file for a moment: the update waits instead of stopping halfway.
                var reader = new FileStream(Path.Combine(root, "app.txt"), FileMode.Open, FileAccess.Read, FileShare.Read);
                using (new System.Threading.Timer(_ => reader.Dispose(), null, 700, System.Threading.Timeout.Infinite))
                using (var complete = Payload(("app.txt", "new"), ("folder/page.txt", "page")))
                    NexusWppInstaller.Program.ReplaceFiles(complete, root);
                Assert.Equal("new", File.ReadAllText(Path.Combine(root, "app.txt")));
                Assert.Equal("page", File.ReadAllText(Path.Combine(root, "folder", "page.txt")));
                Assert.False(Directory.Exists(Path.Combine(root, "update")));
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
