using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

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

        sealed class Folder : IDisposable
        {
            internal readonly string Root = Repository.Output("tests", "installer-" + Guid.NewGuid().ToString("N"));
            internal string Setup => Root + "-setup.exe"; // the installer being run, from elsewhere

            internal Folder()
            {
                File.WriteAllText(Setup, "new setup");
                foreach (string name in Installed) File.WriteAllText(PathOf(name), "old");
            }

            internal string PathOf(string name) => Path.Combine(Root, name);
            internal string Read(string name) => File.ReadAllText(PathOf(name));
            internal void Replace(int retryMs = 0)
            {
                using var payload = Payload(("app.txt", "new"), ("nexuswpp.exe", "new"), ("zone.txt", "new"), ("folder/page.txt", "new"));
                NexusWppInstaller.Program.ReplaceFiles(payload, Root, Setup, retryMs);
            }

            internal void AssertPreviousVersion()
            {
                Assert.All(Installed, name => Assert.Equal("old", Read(name)));
                Assert.Equal(Installed.Select(PathOf).Order(StringComparer.Ordinal), Directory.GetFileSystemEntries(Root).Order(StringComparer.Ordinal));
            }

            internal void AssertNewVersion()
            {
                Assert.All(["app.txt", "nexuswpp.exe", "zone.txt", Path.Combine("folder", "page.txt")], name => Assert.Equal("new", Read(name)));
                Assert.Equal("new setup", Read("NexusWppSetup.exe"));
                Assert.False(Directory.Exists(PathOf("update")));
            }

            public void Dispose() { Directory.Delete(Root, true); File.Delete(Setup); }

            static readonly string[] Installed = ["app.txt", "nexuswpp.exe", "zone.txt", "NexusWppSetup.exe"];
        }

        // Kept open by another program, which lets others read but neither rename nor delete.
        static FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        // An update that stops halfway (disk full, damaged archive) left files of both versions, one of them cut short.
        [Fact]
        public void AnUpdateThatStopsHalfwayLeavesThePreviousVersionWhole()
        {
            using var folder = new Folder();
            Directory.CreateDirectory(folder.PathOf("update"));
            File.WriteAllText(folder.PathOf(Path.Combine("update", "app.txt")), "left by an interrupted installation");

            using (var broken = Payload(("nexuswpp.exe", "new"), ("../../outside.txt", "x")))
                Assert.Throws<InvalidOperationException>(() => NexusWppInstaller.Program.ReplaceFiles(broken, folder.Root, folder.Setup));
            folder.AssertPreviousVersion();

            // The installer itself, copied for the uninstallation, cannot be written: nothing is replaced, and the
            // Uninstall command still has its file.
            using (var complete = Payload(("nexuswpp.exe", "new")))
                Assert.Throws<FileNotFoundException>(() => NexusWppInstaller.Program.ReplaceFiles(complete, folder.Root, folder.Setup + ".missing"));
            folder.AssertPreviousVersion();

            // Each file in turn stays in use: whatever the order of the folder, at least one of them comes after another
            // that was already replaced. That one comes back; the added file and its folder go.
            foreach (string name in new[] { "app.txt", "zone.txt", "NexusWppSetup.exe", "nexuswpp.exe" })
            {
                using (Hold(folder.PathOf(name))) Assert.Throws<IOException>(() => folder.Replace());
                folder.AssertPreviousVersion();
            }

            // An antivirus still reads the installed file for a moment: the update waits instead of stopping halfway.
            var reader = Hold(folder.PathOf("app.txt"));
            using (new Timer(_ => reader.Dispose(), null, 700, Timeout.Infinite)) folder.Replace(10000);
            folder.AssertNewVersion();
        }

        static readonly string[] Moved = ["nexuswpp.exe", "app.txt"];

        // Killed between two renames, or a file that could not be put back: the only copy of the previous files is in
        // "update\\old". The next installation deleted it before anything else, and the mix could be started.
        [Fact]
        public void TheNextInstallationPutsBackWhatAnInterruptedOneLeft()
        {
            using var folder = new Folder();
            string old = Directory.CreateDirectory(folder.PathOf(Path.Combine("update", "old"))).FullName;
            foreach (string name in Moved) File.Move(folder.PathOf(name), Path.Combine(old, name));
            File.WriteAllText(folder.PathOf("app.txt"), "new");
            Directory.CreateDirectory(folder.PathOf("folder"));
            File.WriteAllText(folder.PathOf(Path.Combine("folder", "page.txt")), "new");
            File.WriteAllLines(folder.PathOf(Path.Combine("update", "added.txt")), ["folder", Path.Combine("folder", "page.txt")]);

            // The new file is in use: it cannot be put back. The copy is kept, and there is no executable to start.
            using (Hold(folder.PathOf("app.txt"))) Assert.Throws<IOException>(() => folder.Replace());
            Assert.False(File.Exists(folder.PathOf("nexuswpp.exe")));
            Assert.All(Moved, name => Assert.Equal("old", File.ReadAllText(Path.Combine(old, name))));

            // Released, but this installation fails too: the previous version is whole again.
            using (var broken = Payload(("../../outside.txt", "x")))
                Assert.Throws<InvalidOperationException>(() => NexusWppInstaller.Program.ReplaceFiles(broken, folder.Root, folder.Setup));
            folder.AssertPreviousVersion();

            // Killed once everything was in place: what is left of the older version never comes back.
            Directory.CreateDirectory(old);
            File.WriteAllText(Path.Combine(old, "app.txt"), "older");
            using (Hold(folder.PathOf("zone.txt"))) Assert.Throws<IOException>(() => folder.Replace());
            folder.AssertPreviousVersion();
            folder.Replace();
            folder.AssertNewVersion();
        }

        // During the update itself, a file already replaced is opened by another program, then another file is refused.
        [Fact]
        public void AVersionThatCannotBePutBackWholeHasNoExecutableToStart()
        {
            using var folder = new Folder();
            FileStream? opened = null;
            using (Hold(folder.PathOf("zone.txt")))
            {
                // Between the two attempts on zone.txt: app.txt comes before it in the folder (NTFS sorts names).
                using var watcher = new Timer(_ =>
                {
                    try { lock (folder) if (opened == null && folder.Read("app.txt") == "new") opened = Hold(folder.PathOf("app.txt")); }
                    catch (IOException) { }
                }, null, 0, 20);
                Assert.Throws<IOException>(() => folder.Replace(1500));
            }
            Assert.NotNull(opened);
            Assert.False(File.Exists(folder.PathOf("nexuswpp.exe")));
            opened.Dispose();
            folder.Replace();
            folder.AssertNewVersion();
        }

        // Two installations at once shared the "update" folder: the second deleted the copy the first one needed.
        [Fact]
        public void OnlyOneInstallationRunsAtATime()
        {
            string name = @"Local\NexusWppInstallerTest-" + Guid.NewGuid().ToString("N");
            static T OnAnotherThread<T>(Func<T> action)
            {
                T result = default!;
                var thread = new Thread(() => result = action());
                thread.Start();
                thread.Join();
                return result;
            }
            using (Mutex? first = NexusWppInstaller.Program.TakeInstallerLock(name))
            {
                Assert.NotNull(first);
                Assert.Null(OnAnotherThread(() => NexusWppInstaller.Program.TakeInstallerLock(name)));
                first.ReleaseMutex();
                // One that is killed while holding it does not block the next.
                using Mutex? killed = OnAnotherThread(() => NexusWppInstaller.Program.TakeInstallerLock(name));
                Assert.NotNull(killed);
                using Mutex? next = NexusWppInstaller.Program.TakeInstallerLock(name);
                Assert.NotNull(next);
                next.ReleaseMutex();
            }
        }
    }
}
