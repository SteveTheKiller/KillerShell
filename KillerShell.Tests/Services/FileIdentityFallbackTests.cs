using System;
using System.IO;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>Drives without FILE_ID_INFO, such as FAT32, and the undo bookkeeping around them.</summary>
public sealed class FileIdentityFallbackTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ks-fat-" + Guid.NewGuid().ToString("N"))).FullName;

    public FileIdentityFallbackTests() => FileIdentity.WithoutFileIdInfo = true;

    public void Dispose()
    {
        FileIdentity.WithoutFileIdInfo = false;
        Directory.Delete(_root, true);
    }

    [Fact]
    public void AMoveToAnotherDriveStillWorks()
    {
        string source = Path.Combine(_root, "file.txt");
        string target = Directory.CreateDirectory(Path.Combine(_root, "target")).FullName;
        File.WriteAllText(source, "kept");

        var result = FileOps.CopyOrMove([source], target, move: true, _ => ConflictChoice.Replace,
            _ => { }, CancellationToken.None, File.Replace, renameFile: (incoming, path, _) =>
            {
                if (incoming == source) throw FileMoveVolumeTests.CrossDevice();
                File.Move(incoming, path);
            });

        Assert.Empty(result.Failed);
        Assert.False(File.Exists(source));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(target, "file.txt")));
    }

    [Fact]
    public void AMovedFileIsStillKnownAndItsReplacementIsNot()
    {
        string from = Path.Combine(_root, "from.txt"), to = Path.Combine(_root, "to.txt");
        File.WriteAllText(to, "first");
        var change = FileChange.Moved(from, to, folder: false);

        Assert.True(change.HasSameDestinationIdentity());

        File.Move(to, from);
        File.WriteAllText(to, "someone else's");
        Assert.False(change.HasSameDestinationIdentity());
    }

    [Fact]
    public void UndoingAStepThatReplacedAFileDoesNotReportThatFileAsFailed()
    {
        FileIdentity.WithoutFileIdInfo = false;
        string replaced = Path.Combine(_root, "replaced.txt"), plain = Path.Combine(_root, "plain.txt");
        File.WriteAllText(replaced, "new");
        File.WriteAllText(plain, "new");
        var step = new UndoStep(UndoKind.Copy,
            [FileChange.Copied("a", replaced, replaced: true), FileChange.Copied("b", plain, replaced: false)]);

        var undone = FileUndo.Run(step, null!, paths =>
            {
                foreach (string path in paths) File.Delete(path);
                return new FileOpResult();
            }, _ => { }, CancellationToken.None);

        Assert.Empty(undone.Failed);
        Assert.True(File.Exists(replaced));
        Assert.False(File.Exists(plain));
    }
}
