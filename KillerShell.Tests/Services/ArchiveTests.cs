using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    public sealed class ArchiveTests
    {
        [Theory]
        [InlineData("add")]
        [InlineData("rename")]
        [InlineData("delete")]
        [InlineData("folder")]
        public void EditingPreservesUnrelatedLegacyProbeFile(string operation)
        {
            string path = CreateCaseArchive(".zip", "original.txt");
            string root = Path.GetDirectoryName(path)!;
            string sibling = path + ".kswrite-probe.tmp";
            byte[] original = Encoding.UTF8.GetBytes("Unrelated document. Preserve these exact bytes.");
            try
            {
                File.WriteAllBytes(sibling, original);
                string incoming = Path.Combine(root, "incoming.txt");
                File.WriteAllText(incoming, "new content");
                var result = operation switch
                {
                    "add" => ArchiveWriter.Add(path, "", new[] { incoming }, ArchiveCollision.Report, null, CancellationToken.None),
                    "rename" => ArchiveWriter.Rename(path, "original.txt", "renamed.txt", null, CancellationToken.None),
                    "delete" => ArchiveWriter.Delete(path, new[] { "original.txt" }, null, CancellationToken.None),
                    _ => ArchiveWriter.CreateFolder(path, "", "folder", null, CancellationToken.None)
                };
                Assert.True(result.Ok, result.ErrorDetail);
                Assert.True(File.Exists(sibling), "Archive precheck deleted an unrelated sibling.");
                Assert.Equal(original, File.ReadAllBytes(sibling));
            }
            finally { Directory.Delete(root, true); }
        }

        [Theory]
        [InlineData(".zip")]
        [InlineData(".tar")]
        [InlineData(".tar.gz")]
        [InlineData(".gz")]
        public void CancellationDuringFinalOutputWriteIsNotSuccess(string extension)
        {
            string path = CreateCaseArchive(extension == ".zip" ? ".zip" : ".tar", "final.txt");
            string root = Path.GetDirectoryName(path)!;
            using var cancel = new CancellationTokenSource();
            try
            {
                if (extension.EndsWith("gz", StringComparison.Ordinal))
                {
                    byte[] bytes = extension == ".gz" ? Encoding.UTF8.GetBytes("final content") : File.ReadAllBytes(path);
                    path = Path.Combine(root, "fixture" + extension);
                    using var file = File.Create(path);
                    using var compressed = new GZipStream(file, CompressionMode.Compress);
                    compressed.Write(bytes, 0, bytes.Length);
                }
                string output = Path.Combine(root, "out");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Assert.ThrowsAny<OperationCanceledException>(() =>
                    ArchiveProvider.ExtractAll(path, output, cancel.Token, out _,
                        target => new CancelingOutput(target, cancel)));
                Assert.True(cancel.IsCancellationRequested);
                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), "Controlled cancellation exceeded one second.");
                Assert.Empty(Directory.GetFiles(output, "*", SearchOption.AllDirectories));
            }
            finally { Directory.Delete(root, true); }
        }

        private sealed class CancelingOutput : FileStream
        {
            private readonly CancellationTokenSource _cancel;
            internal CancelingOutput(string path, CancellationTokenSource cancel)
                : base(path, FileMode.Create, FileAccess.Write) { _cancel = cancel; }
            public override void Write(byte[] buffer, int offset, int count)
            {
                base.Write(buffer, offset, count);
                _cancel.Cancel();
            }
        }
        [Theory]
        [InlineData(false, "", 0)]
        [InlineData(false, "", 1)]
        [InlineData(false, "", 2)]
        [InlineData(true, "", 0)]
        [InlineData(true, "", 1)]
        [InlineData(true, "", 2)]
        [InlineData(true, "nested", 1)]
        public void IncomingDuplicateNamesResolveBeforeWriting(bool exists, string folder, int policy)
        {
            string path = CreateCaseArchive(".zip", exists ? "same.txt" : "unrelated.txt");
            string root = Path.GetDirectoryName(path)!;
            try
            {
                var sources = new[] { "left", "middle", "right" }.Select(name =>
                {
                    string file = Path.Combine(Directory.CreateDirectory(Path.Combine(root, name)).FullName, "same.txt");
                    File.WriteAllText(file, name);
                    return file;
                }).ToArray();
                byte[] original = File.ReadAllBytes(path);
                var result = ArchiveWriter.Add(path, folder, sources, (ArchiveCollision)policy, null, CancellationToken.None);
                if ((ArchiveCollision)policy == ArchiveCollision.Report)
                {
                    Assert.False(result.Ok);
                    Assert.NotEmpty(result.Collisions);
                    Assert.Equal(original, File.ReadAllBytes(path));
                    return;
                }
                Assert.True(result.Ok, result.ErrorDetail);
                using (var zip = ZipFile.OpenRead(path))
                {
                    Assert.Equal(zip.Entries.Count, zip.Entries.Select(e => e.FullName).Distinct().Count());
                    string prefix = folder.Length == 0 ? "" : folder + "/";
                    if ((ArchiveCollision)policy == ArchiveCollision.Replace)
                    {
                        Assert.Equal(1, result.Changed);
                        using var reader = new StreamReader(zip.GetEntry(prefix + "same.txt")!.Open());
                        Assert.Equal("right", reader.ReadToEnd());
                    }
                    else Assert.Equal(3, result.Changed);
                }
                string output = Path.Combine(root, "out");
                Assert.True(ArchiveProvider.ExtractAll(path, output, CancellationToken.None, out string? error), error);
            }
            finally { Directory.Delete(root, true); }
        }
        [Theory]
        [InlineData(".zip", false)]
        [InlineData(".zip", true)]
        [InlineData(".tar", false)]
        [InlineData(".tar", true)]
        public void ExtractAll_KeepsUnsafeNamesInsideTheDestination(string extension, bool rooted)
        {
            string name = "outside-" + Guid.NewGuid().ToString("N") + ".txt";
            string outside = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", name);
            string entryName = rooted ? outside.Replace('\\', '/') : "../" + name;
            string path = CreateCaseArchive(extension, entryName);
            if (!rooted) outside = Path.Combine(Path.GetDirectoryName(path)!, name);
            string destination = Path.Combine(Path.GetDirectoryName(path)!, "out");
            File.WriteAllText(outside, "untouched");
            try
            {
                bool extracted = ArchiveProvider.ExtractAll(path, destination, CancellationToken.None, out string? error);

                Assert.Equal(!rooted, extracted);
                Assert.Equal("untouched", File.ReadAllText(outside));
                if (rooted)
                {
                    Assert.NotNull(error);
                    Assert.Empty(Directory.GetFileSystemEntries(destination));
                }
                else
                {
                    Assert.Null(error);
                    Assert.Equal(entryName, File.ReadAllText(Path.Combine(destination, name)));
                }
            }
            finally
            {
                File.Delete(outside);
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        [Theory]
        [InlineData(".zip", false)]
        [InlineData(".zip", true)]
        [InlineData(".tar", false)]
        [InlineData(".tar", true)]
        public void ExtractAll_RejectsCaseCollisionsBeforeWritingSiblings(string extension, bool folder)
        {
            string path = folder
                ? CreateCaseArchive(extension, "Docs/upper.txt", "docs/lower.txt")
                : CreateCaseArchive(extension, "A.txt", "a.txt");
            string destination = Path.Combine(Path.GetDirectoryName(path)!, "out");
            try
            {
                bool extracted = ArchiveProvider.ExtractAll(path, destination, CancellationToken.None, out string? error);

                Assert.False(extracted);
                Assert.Contains("same output path", error);
                Assert.Empty(Directory.GetFileSystemEntries(destination));
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        [Theory]
        [InlineData("docs")]
        [InlineData("Docs")]
        public void ZipCreateFolder_RejectsCaseAliasesOfExistingDirectories(string name)
        {
            string path = CreateCaseArchive(".zip", "Docs/existing.txt");
            try
            {
                byte[] original = File.ReadAllBytes(path);

                var result = ArchiveWriter.CreateFolder(path, "", name, null, CancellationToken.None);

                Assert.False(result.Ok);
                Assert.Equal("Str_Status_ArchiveNameTaken", result.ErrorKey);
                Assert.Equal(original, File.ReadAllBytes(path));
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void ZipRename_CaseOnlyRenameProtectsExistingSibling(bool folder, bool targetExists)
        {
            string[] names = folder
                ? (targetExists ? new[] { "Docs/upper.txt", "docs/lower.txt" } : new[] { "docs/lower.txt" })
                : (targetExists ? new[] { "A.txt", "a.txt" } : new[] { "a.txt" });
            string path = CreateCaseArchive(".zip", names);
            try
            {
                byte[] original = File.ReadAllBytes(path);

                var result = ArchiveWriter.Rename(path, folder ? "docs" : "a.txt", folder ? "Docs" : "A.txt", null, CancellationToken.None);

                if (targetExists)
                {
                    Assert.False(result.Ok);
                    Assert.Equal("Str_Status_ArchiveNameTaken", result.ErrorKey);
                    Assert.Equal(original, File.ReadAllBytes(path));
                }
                else
                {
                    Assert.True(result.Ok, result.ErrorDetail ?? result.ErrorKey);
                    Assert.Equal(1, result.Changed);
                    using var archive = ZipFile.OpenRead(path);
                    Assert.Equal(folder ? "Docs/lower.txt" : "A.txt", Assert.Single(archive.Entries).FullName);
                }
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        [Theory]
        [InlineData("b.txt", "A.txt", "a.txt", "b.txt")]
        [InlineData("sub/b.txt", "A.TXT", "sub/a.txt", "sub/b.txt")]
        [InlineData("a.txt", "DIR", "a.txt", "dir/x.txt")]
        [InlineData("other", "dir", "Dir/x.txt", "other/y.txt")]
        public void ZipRename_RejectsNamesThatWouldCollideOnWindowsExtraction(string entry, string newName, params string[] names)
        {
            string path = CreateCaseArchive(".zip", names);
            try
            {
                byte[] original = File.ReadAllBytes(path);

                var result = ArchiveWriter.Rename(path, entry, newName, null, CancellationToken.None);

                Assert.False(result.Ok);
                Assert.Equal("Str_Status_ArchiveNameTaken", result.ErrorKey);
                Assert.Equal(original, File.ReadAllBytes(path));
                string output = Path.Combine(Path.GetDirectoryName(path)!, "out");
                Assert.True(ArchiveProvider.ExtractAll(path, output, CancellationToken.None, out string? error), error);
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        [Fact]
        public void ZipRename_SeveralAtOnceCanTradeNames()
        {
            string path = CreateCaseArchive(".zip", "Trip (1).jpg", "Trip (2).jpg", "album/a.jpg", "other.txt");
            try
            {
                var result = ArchiveWriter.Rename(path, [("Trip (2).jpg", "Trip (1).jpg"), ("Trip (1).jpg", "Trip (2).jpg"), ("album", "Trip (3)")], null, CancellationToken.None);

                Assert.True(result.Ok, result.ErrorDetail ?? result.ErrorKey);
                using (var zip = ZipFile.OpenRead(path))
                    Assert.Equal(["Trip (2).jpg", "Trip (1).jpg", "Trip (3)/a.jpg", "other.txt"], zip.Entries.Select(entry => entry.FullName));

                var taken = ArchiveWriter.Rename(path, [("Trip (1).jpg", "x.jpg"), ("Trip (2).jpg", "other.txt")], null, CancellationToken.None);
                Assert.Equal("Str_Status_ArchiveNameTaken", taken.ErrorKey);
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        [Fact]
        public void ZipRename_LoneCaseOnlyRenameStaysExtractable()
        {
            string path = CreateCaseArchive(".zip", "b.txt", "c.txt");
            try
            {
                var result = ArchiveWriter.Rename(path, "b.txt", "B.txt", null, CancellationToken.None);

                Assert.True(result.Ok, result.ErrorDetail ?? result.ErrorKey);
                string output = Path.Combine(Path.GetDirectoryName(path)!, "out");
                Assert.True(ArchiveProvider.ExtractAll(path, output, CancellationToken.None, out string? error), error);
                Assert.Equal("B.txt", Path.GetFileName(Assert.Single(Directory.GetFiles(output, "b.txt"))));
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(1, false)]
        [InlineData(2, false)]
        [InlineData(0, true)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        public void ZipAdd_PreservesCaseDistinctEntriesAndPreventsWindowsOutputCollisions(int policy, bool exactNameExists)
        {
            string path = exactNameExists
                ? CreateCaseArchive(".zip", "A.txt", "a.txt")
                : CreateCaseArchive(".zip", "A.txt");
            try
            {
                byte[] original = File.ReadAllBytes(path);
                string source = Path.Combine(Path.GetDirectoryName(path)!, "a.txt");
                File.WriteAllText(source, "new content");

                var result = ArchiveWriter.Add(path, "", new[] { source }, (ArchiveCollision)policy, null, CancellationToken.None);

                if (exactNameExists || policy != (int)ArchiveCollision.KeepBoth)
                {
                    Assert.False(result.Ok);
                    Assert.NotEmpty(result.Collisions);
                    Assert.Equal(exactNameExists, result.ExistingCollisions);
                    Assert.Equal(original, File.ReadAllBytes(path));
                    return;
                }
                Assert.True(result.Ok, result.ErrorDetail ?? result.ErrorKey);
                Assert.Equal(1, result.Changed);
                using (var archive = ZipFile.OpenRead(path))
                {
                    Assert.Equal(new[] { "A.txt", "a (2).txt" }, archive.Entries.Select(entry => entry.FullName));
                    using (var reader = new StreamReader(archive.GetEntry("A.txt")!.Open())) Assert.Equal("A.txt", reader.ReadToEnd());
                    using (var reader = new StreamReader(archive.GetEntry("a (2).txt")!.Open())) Assert.Equal("new content", reader.ReadToEnd());
                }
                string output = Path.Combine(Path.GetDirectoryName(path)!, "out");
                Assert.True(ArchiveProvider.ExtractAll(path, output, CancellationToken.None, out string? error), error);
                Assert.Equal("A.txt", File.ReadAllText(Path.Combine(output, "A.txt")));
                Assert.Equal("new content", File.ReadAllText(Path.Combine(output, "a (2).txt")));
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void ZipEdits_ChangeOnlyTheExactCaseSelection(bool folder, bool rename)
        {
            string path = folder
                ? CreateCaseArchive(".zip", "Docs/", "Docs/A.txt", "docs/", "docs/a.txt")
                : CreateCaseArchive(".zip", "A.txt", "a.txt");
            try
            {
                string selected = folder ? "docs" : "a.txt";
                var result = rename
                    ? ArchiveWriter.Rename(path, selected, "saved", null, CancellationToken.None)
                    : ArchiveWriter.Delete(path, new[] { selected }, null, CancellationToken.None);

                Assert.True(result.Ok, result.ErrorDetail ?? result.ErrorKey);
                Assert.Equal(folder ? 2 : 1, result.Changed);
                using var archive = ZipFile.OpenRead(path);
                string[] expected = folder
                    ? (rename ? new[] { "Docs/", "Docs/A.txt", "saved/", "saved/a.txt" } : new[] { "Docs/", "Docs/A.txt" })
                    : (rename ? new[] { "A.txt", "saved" } : new[] { "A.txt" });
                Assert.Equal(expected, archive.Entries.Select(entry => entry.FullName));
                string untouched = folder ? "Docs/A.txt" : "A.txt";
                using var reader = new StreamReader(archive.GetEntry(untouched)!.Open());
                Assert.Equal(untouched, reader.ReadToEnd());
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        [Theory]
        [InlineData(".zip")]
        [InlineData(".tar")]
        public void List_KeepsCaseDistinctDirectoriesSeparate(string extension)
        {
            string path = CreateCaseArchive(extension, "Docs/upper.txt", "docs/lower.txt");
            string? extracted = null;
            try
            {
                var roots = ArchiveProvider.List(path, "", out string? error);
                Assert.Null(error);
                Assert.Equal(new[] { "Docs", "docs" }, roots.Select(entry => entry.Name).OrderBy(name => name, StringComparer.Ordinal));

                var children = ArchiveProvider.List(path, "docs", out error);
                Assert.Null(error);
                Assert.Equal("docs/lower.txt", Assert.Single(children).EntryPath);
                extracted = ArchiveProvider.ExtractFolderToTemp(path, "docs", out error);
                Assert.Null(error);
                Assert.Equal("docs/lower.txt", File.ReadAllText(Path.Combine(extracted!, "lower.txt")));
                Assert.False(File.Exists(Path.Combine(extracted!, "upper.txt")));
            }
            finally
            {
                if (extracted != null) Directory.Delete(Path.GetDirectoryName(extracted)!, true);
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        [Theory]
        [InlineData(".zip")]
        [InlineData(".tar")]
        public void ExtractToTemp_SelectsTheExactCaseEntry(string extension)
        {
            string path = CreateCaseArchive(extension, "A.txt", "a.txt");
            string? extracted = null;
            try
            {
                extracted = ArchiveProvider.ExtractToTemp(path, "a.txt", out string? error);

                Assert.Null(error);
                Assert.Equal("a.txt", File.ReadAllText(extracted!));
            }
            finally
            {
                if (extracted != null) Directory.Delete(Path.GetDirectoryName(extracted)!, true);
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        [Theory]
        [InlineData("add")]
        [InlineData("delete")]
        [InlineData("rename")]
        [InlineData("createFolder")]
        public void ZipRewrites_PreserveRetainedEntryAttributes(string operation)
        {
            string work = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            string path = Path.Combine(work, "metadata.zip");
            const int fileAttributes = unchecked((int)0x81ed0000);
            const int directoryAttributes = 0x41ed0010;
            var modified = new DateTimeOffset(2024, 5, 6, 7, 8, 10, TimeSpan.Zero);
            Directory.CreateDirectory(work);
            try
            {
                using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
                {
                    var directory = archive.CreateEntry("tools/");
                    directory.ExternalAttributes = directoryAttributes;
                    directory.LastWriteTime = modified;
                    var entry = archive.CreateEntry("tools/run.sh");
                    entry.ExternalAttributes = fileAttributes;
                    entry.LastWriteTime = modified;
                    using (var writer = new StreamWriter(entry.Open())) writer.Write("echo example");
                    archive.CreateEntry("remove.txt");
                }
                string added = Path.Combine(work, "added.txt");
                File.WriteAllText(added, "added");

                ArchiveWriteResult result = operation switch
                {
                    "add" => ArchiveWriter.Add(path, "", new[] { added }, ArchiveCollision.Report, null, CancellationToken.None),
                    "delete" => ArchiveWriter.Delete(path, new[] { "remove.txt" }, null, CancellationToken.None),
                    "rename" => ArchiveWriter.Rename(path, "tools", "scripts", null, CancellationToken.None),
                    _ => ArchiveWriter.CreateFolder(path, "", "new", null, CancellationToken.None),
                };

                Assert.True(result.Ok, result.ErrorDetail ?? result.ErrorKey);
                using var rewritten = ZipFile.OpenRead(path);
                string folder = operation == "rename" ? "scripts/" : "tools/";
                var retainedFile = rewritten.GetEntry(folder + "run.sh")!;
                Assert.Equal(fileAttributes, retainedFile.ExternalAttributes);
                Assert.Equal(modified.DateTime, retainedFile.LastWriteTime.DateTime);
                using (var reader = new StreamReader(retainedFile.Open())) Assert.Equal("echo example", reader.ReadToEnd());
                var retainedDirectory = rewritten.GetEntry(folder)!;
                Assert.Equal(directoryAttributes, retainedDirectory.ExternalAttributes);
                Assert.Equal(modified.DateTime, retainedDirectory.LastWriteTime.DateTime);
            }
            finally
            {
                Directory.Delete(work, true);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OversizedTarMetadata_IsRejected(bool extract)
        {
            string path = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N") + ".tar");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try
            {
                var header = new byte[512];
                header[156] = (byte)'x';
                byte[] size = Encoding.ASCII.GetBytes(Convert.ToString(8 * 1024 * 1024 + 1, 8).PadLeft(11, '0') + "\0");
                Array.Copy(size, 0, header, 124, size.Length);
                File.WriteAllBytes(path, header);

                string? error;
                if (extract) Assert.Null(ArchiveProvider.ExtractToTemp(path, "entry.txt", out error));
                else ArchiveProvider.List(path, "", out error);
                Assert.Contains("metadata", error, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void TarMetadataAtLimit_CanBeListedAndExtracted()
        {
            string path = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N") + ".tar");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string? extracted = null;
            try
            {
                using (var archive = File.Create(path))
                {
                    WriteTarHeader(archive, "././@LongLink", 8 * 1024 * 1024, 'L');
                    var metadata = new byte[8 * 1024 * 1024];
                    Encoding.UTF8.GetBytes("entry.txt\0").CopyTo(metadata, 0);
                    archive.Write(metadata, 0, metadata.Length);
                    WriteTarHeader(archive, "short.txt", 5, '0');
                    archive.Write(Encoding.UTF8.GetBytes("hello"), 0, 5);
                    archive.Write(new byte[507], 0, 507);
                }

                var entries = ArchiveProvider.List(path, "", out string? listError);
                Assert.Null(listError);
                Assert.Equal("entry.txt", Assert.Single(entries).Name);
                extracted = ArchiveProvider.ExtractToTemp(path, "entry.txt", out string? extractError);
                Assert.Null(extractError);
                Assert.Equal("hello", File.ReadAllText(extracted!));
            }
            finally
            {
                if (extracted != null) Directory.Delete(Path.GetDirectoryName(extracted)!, true);
                File.Delete(path);
            }
        }

        [Theory]
        [InlineData("paper.zip", 1)]
        [InlineData("backup.tar.gz", 1)]
        [InlineData("backup.7z", 2)]
        [InlineData("notes.txt", 0)]
        public void Classify_RecognizesSupportedFormats(string path, int expected)
            => Assert.Equal(expected, (int)ArchiveProvider.Classify(path));

        [Fact]
        public void VirtualPaths_RoundTripAndFindParent()
        {
            string path = ArchiveProvider.Combine(@"C:\work\paper.zip", "docs/forms/page.txt");

            Assert.True(ArchiveProvider.TrySplit(path, out string archive, out string entry));
            Assert.Equal(@"C:\work\paper.zip", archive);
            Assert.Equal("docs/forms/page.txt", entry);
            Assert.Equal(@"C:\work\paper.zip?docs/forms", ArchiveProvider.Parent(path));
        }

        [Theory]
        [InlineData("docs\\forms\\page.txt", "docs/forms/page.txt")]
        [InlineData("../../safe.txt", "safe.txt")]
        [InlineData("C:/temp/report.txt", "temp/report.txt")]
        public void SafeEntryName_NormalizesSafeRelativeNames(string input, string expected)
            => Assert.Equal(expected, ArchiveWriter.SafeEntryName(input));

        [Theory]
        [InlineData("")]
        [InlineData("..")]
        [InlineData("bad?.txt")]
        public void SafeEntryName_RejectsEmptyOrInvalidNames(string input)
            => Assert.Null(ArchiveWriter.SafeEntryName(input));

        [Fact]
        public void ExtractAll_LeavesNoStagingFoldersInTemp()
        {
            string work = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            string path = Path.Combine(work, "sample.tar");
            string dest = Path.Combine(work, "out");
            string staging = Path.Combine(Path.GetTempPath(), "KillerShell", "archive");
            Directory.CreateDirectory(work);
            try
            {
                using (var archive = File.Create(path))
                {
                    WriteTarFile(archive, "one.txt", "first");
                    WriteTarFile(archive, "two.txt", "second");
                }
                int before = Directory.Exists(staging) ? Directory.GetDirectories(staging).Length : 0;

                Assert.True(ArchiveProvider.ExtractAll(path, dest, System.Threading.CancellationToken.None, out string? error), error);

                Assert.Equal("first", File.ReadAllText(Path.Combine(dest, "one.txt")));
                Assert.Equal("second", File.ReadAllText(Path.Combine(dest, "two.txt")));
                int after = Directory.Exists(staging) ? Directory.GetDirectories(staging).Length : 0;
                Assert.Equal(before, after);
            }
            finally
            {
                Directory.Delete(work, true);
            }
        }

        [Fact]
        public void ExtractedEntries_KeepTheArchivesDownloadMark()
        {
            string work = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            string path = Path.Combine(work, "download.tar");
            string dest = Path.Combine(work, "out");
            Directory.CreateDirectory(work);
            string? temp = null;
            try
            {
                using (var archive = File.Create(path))
                    WriteTarFile(archive, "run.txt", "payload");
                Cmd("echo [ZoneTransfer]>\"" + path + ":Zone.Identifier\" & echo ZoneId=3 >>\"" + path + ":Zone.Identifier\"");
                Assert.Contains("ZoneId=3", ReadZone(path));

                temp = ArchiveProvider.ExtractToTemp(path, "run.txt", out string? error);
                Assert.Null(error);
                Assert.Contains("ZoneId=3", ReadZone(temp!));

                Assert.True(ArchiveProvider.ExtractAll(path, dest, System.Threading.CancellationToken.None, out error), error);
                Assert.Contains("ZoneId=3", ReadZone(Path.Combine(dest, "run.txt")));
            }
            finally
            {
                if (temp != null) Directory.Delete(Path.GetDirectoryName(temp)!, true);
                Directory.Delete(work, true);
            }
        }

        [Fact]
        public void ExtractedEntries_FromAnUnmarkedArchive_StayUnmarked()
        {
            string work = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            string path = Path.Combine(work, "local.tar");
            Directory.CreateDirectory(work);
            string? temp = null;
            try
            {
                using (var archive = File.Create(path))
                    WriteTarFile(archive, "run.txt", "payload");

                temp = ArchiveProvider.ExtractToTemp(path, "run.txt", out string? error);
                Assert.Null(error);
                Assert.Equal("", ReadZone(temp!));
            }
            finally
            {
                if (temp != null) Directory.Delete(Path.GetDirectoryName(temp)!, true);
                Directory.Delete(work, true);
            }
        }

        [Fact]
        public void NewFolderCannotBlockLaterExtractionAndAdditionWithACaseAlias()
        {
            string path = CreateCaseArchive(".zip", "Docs/existing.txt");
            try
            {
                byte[] original = File.ReadAllBytes(path);
                var created = ArchiveWriter.CreateFolder(path, "", "docs", null, CancellationToken.None);
                Assert.False(created.Ok);
                Assert.Equal("Str_Status_ArchiveNameTaken", created.ErrorKey);
                Assert.Equal(original, File.ReadAllBytes(path));
                string output = Path.Combine(Path.GetDirectoryName(path)!, "out");
                Assert.True(ArchiveProvider.ExtractAll(path, output, CancellationToken.None, out string? error), error);
                Assert.Equal("Docs/existing.txt", File.ReadAllText(Path.Combine(output, "Docs", "existing.txt")));
                string addition = Path.Combine(Path.GetDirectoryName(path)!, "unrelated.txt");
                File.WriteAllText(addition, "new");
                var added = ArchiveWriter.Add(path, "", new[] { addition }, ArchiveCollision.Report, null, CancellationToken.None);
                Assert.True(added.Ok, added.ErrorDetail);
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        // Extract All reads the archive a fixed number of times however many entries it holds.
        // Reopening it per entry made the cost grow with the square of the count, so a big tgz
        // (which has to be decompressed from the start every time) looked hung.
        [Theory]
        [InlineData(".zip")]
        [InlineData(".tgz")]
        public void ExtractAll_ReadsTheArchiveAFixedNumberOfTimes(string extension)
        {
            var names = Enumerable.Range(0, 200).Select(i => "dir" + (i % 7) + "/sub" + (i % 3) + "/file" + i + ".txt").ToArray();
            string work = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            string path = Path.Combine(work, "many" + extension);
            try
            {
                if (extension == ".zip")
                {
                    using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
                    foreach (string name in names)
                        using (var writer = new StreamWriter(archive.CreateEntry(name).Open())) writer.Write(name);
                }
                else
                {
                    using var file = File.Create(path);
                    using var gz = new GZipStream(file, CompressionMode.Compress);
                    foreach (string name in names) WriteTarFile(gz, name, name);
                    gz.Write(new byte[1024], 0, 1024);
                }

                string output = Path.Combine(work, "out");
                int before = ArchiveProvider.ArchiveOpensOnThisThread;
                Assert.True(ArchiveProvider.ExtractAll(path, output, CancellationToken.None, out string? error), error);
                int opens = ArchiveProvider.ArchiveOpensOnThisThread - before;

                Assert.InRange(opens, 1, 3);
                foreach (string name in names)
                    Assert.Equal(name, File.ReadAllText(Path.Combine(output, name.Replace('/', '\\'))));
            }
            finally { Directory.Delete(work, true); }
        }

        // Some writers store a doubled slash ("a//b.txt"). It names the same file as "a/b.txt"
        // and must not refuse the whole extraction.
        [Theory]
        [InlineData(".zip")]
        [InlineData(".tar")]
        public void ExtractAll_ReadsANameWithAnEmptySegment(string extension)
        {
            string path = CreateCaseArchive(extension, "a/x.txt", "a//b.txt");
            string destination = Path.Combine(Path.GetDirectoryName(path)!, "out");
            try
            {
                Assert.True(ArchiveProvider.ExtractAll(path, destination, CancellationToken.None, out string? error), error);
                Assert.Equal("a//b.txt", File.ReadAllText(Path.Combine(destination, "a", "b.txt")));
                Assert.Equal("a/x.txt", File.ReadAllText(Path.Combine(destination, "a", "x.txt")));
            }
            finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
        }

        private static string CreateCaseArchive(string extension, params string[] names)
        {
            string work = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            string path = Path.Combine(work, "cases" + extension);
            if (extension == ".zip")
            {
                using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
                foreach (string name in names)
                {
                    var entry = archive.CreateEntry(name);
                    if (!name.EndsWith("/", StringComparison.Ordinal))
                    {
                        using var writer = new StreamWriter(entry.Open());
                        writer.Write(name);
                    }
                }
            }
            else
            {
                using var archive = File.Create(path);
                foreach (string name in names) WriteTarFile(archive, name, name);
            }
            return path;
        }

        private static string Cmd(string command)
        {
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c " + command)
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = System.Diagnostics.Process.Start(psi)!;
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            return output;
        }

        private static string ReadZone(string file) => Cmd("more < \"" + file + ":Zone.Identifier\"").Trim();

        private static void WriteTarFile(Stream archive, string name, string content)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(content);
            WriteTarHeader(archive, name, bytes.Length, '0');
            archive.Write(bytes, 0, bytes.Length);
            archive.Write(new byte[512 - bytes.Length % 512], 0, 512 - bytes.Length % 512);
        }

        private static void WriteTarHeader(Stream archive, string name, long size, char type)
        {
            var header = new byte[512];
            byte[] nameBytes = Encoding.ASCII.GetBytes(name);
            Array.Copy(nameBytes, header, nameBytes.Length);
            byte[] sizeBytes = Encoding.ASCII.GetBytes(Convert.ToString(size, 8).PadLeft(11, '0') + "\0");
            Array.Copy(sizeBytes, 0, header, 124, sizeBytes.Length);
            header[156] = (byte)type;
            archive.Write(header, 0, header.Length);
        }
    }
}
