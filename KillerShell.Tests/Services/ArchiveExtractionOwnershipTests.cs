using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class ArchiveExtractionOwnershipTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ks-extract-" + Guid.NewGuid().ToString("N"));

    public ArchiveExtractionOwnershipTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void CancelingExtractionPreservesTheFolderCreatedDuringExtraction()
    {
        string archive = CreateArchive();
        string destination = Path.Combine(_root, "Reports");
        string unrelated = Path.Combine(destination, "notes.txt");
        using var cancellation = new CancellationTokenSource();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            ArchiveProvider.StageExtraction(archive, _root, "Reports", cancellation.Token, out _, target =>
            {
                Directory.CreateDirectory(destination);
                File.WriteAllText(unrelated, "Keep these notes.");
                cancellation.Cancel();
                return File.Create(target);
            }));

        Assert.Equal("Keep these notes.", File.ReadAllText(unrelated));
        Assert.Equal(unrelated, Assert.Single(Directory.GetFiles(destination)));
        Assert.Equal(destination, Assert.Single(Directory.GetDirectories(_root)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PublishingPreservesANameClaimedWhileExtractionWasStaged(bool intoOwnFolder)
    {
        string archive = CreateArchive();
        using (var pending = ArchiveProvider.StageExtraction(archive, _root, intoOwnFolder ? "Reports" : null,
                                                             CancellationToken.None, out string? error))
        {
            Assert.True(pending != null, error);
            string destination = Path.Combine(_root, "Reports");
            string competingFile = intoOwnFolder
                ? Path.Combine(Directory.CreateDirectory(destination).FullName, "report.txt")
                : Path.Combine(_root, "report.txt");
            File.WriteAllText(competingFile, "Keep this report.");

            Assert.Equal(intoOwnFolder ? "Reports (2)" : _root, pending!.Publish());

            string extracted = intoOwnFolder ? Path.Combine(_root, "Reports (2)", "report.txt")
                                             : Path.Combine(_root, "report (2).txt");
            Assert.Equal("Keep this report.", File.ReadAllText(competingFile));
            Assert.Equal("Archive contents.", File.ReadAllText(extracted));
        }
        Assert.Equal(intoOwnFolder ? 2 : 0, Directory.GetDirectories(_root).Length);
    }

    private string CreateArchive()
    {
        string archive = Path.Combine(_root, "Reports.zip");
        using var zip = ZipFile.Open(archive, ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry("report.txt").Open());
        writer.Write("Archive contents.");
        return archive;
    }
}
