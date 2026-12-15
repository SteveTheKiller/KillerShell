using System;
using System.IO;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class FileUndoSafetyRegressionTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ks-undo-safety-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void UndoDoesNotDeleteAReplacementForACreatedFolder()
    {
        string path = Directory.CreateDirectory(Path.Combine(_root, "created")).FullName;
        var step = new UndoStep(UndoKind.NewFolder, [FileChange.Made("", path)]);
        Directory.Move(path, Path.Combine(_root, "original"));
        Directory.CreateDirectory(path);

        var undone = Run(step);

        Assert.True(Directory.Exists(path));
        Assert.Equal(path, Assert.Single(undone.Failed).Path);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UndoLeavesAReplacementAtTheMovedPath(bool folder)
    {
        string original = Path.Combine(_root, "item");
        string output = Directory.CreateDirectory(Path.Combine(_root, "output")).FullName;
        string moved = Path.Combine(output, "item");
        string replacement = Path.Combine(_root, "replacement");
        string saved = Path.Combine(_root, "saved");

        if (folder)
        {
            Directory.CreateDirectory(original);
            Directory.CreateDirectory(replacement);
            File.WriteAllText(Path.Combine(replacement, "marker"), "replacement");
        }
        else
        {
            File.WriteAllText(original, "first");
            File.WriteAllText(replacement, "other");
        }

        var move = FileOps.CopyOrMove([original], output, true, _ => ConflictChoice.Cancel, _ => { }, CancellationToken.None);
        Assert.Empty(move.Failed);
        if (folder)
        {
            Directory.Move(moved, saved);
            Directory.SetLastWriteTimeUtc(replacement, Directory.GetLastWriteTimeUtc(saved));
            Directory.Move(replacement, moved);
        }
        else
        {
            File.Move(moved, saved);
            File.SetLastWriteTimeUtc(replacement, File.GetLastWriteTimeUtc(saved));
            File.Move(replacement, moved);
        }

        var undone = Run(new UndoStep(UndoKind.Move, move.Changes));

        Assert.Equal(moved, Assert.Single(undone.Failed).Path);
        Assert.False(File.Exists(original) || Directory.Exists(original));
        Assert.Equal(folder ? "replacement" : "other", File.ReadAllText(folder ? Path.Combine(moved, "marker") : moved));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APartlyBlockedMoveCanBeRetried(bool redo)
    {
        string output = Directory.CreateDirectory(Path.Combine(_root, "output")).FullName;
        string a = Path.Combine(_root, "a");
        string b = Path.Combine(_root, "b");
        File.WriteAllText(a, "first");
        File.WriteAllText(b, "second");
        var move = FileOps.CopyOrMove([a, b], output, true, _ => ConflictChoice.Cancel, _ => { }, CancellationToken.None);
        Assert.Empty(move.Failed);
        var stack = new UndoStack();
        stack.Push(UndoKind.Move, move.Changes);
        if (redo)
        {
            var undo = Assert.IsType<UndoStep>(stack.Take());
            var undone = Run(undo);
            Assert.Empty(undone.Failed);
            stack.Settle(undo, undone, redo: false);
        }

        string blocked = redo ? Path.Combine(output, "b") : b;
        string clear = redo ? Path.Combine(output, "a") : a;
        File.WriteAllText(blocked, "in the way");
        var step = Assert.IsType<UndoStep>(stack.Take(redo));
        var attempted = Run(step);
        stack.Settle(step, attempted, redo);

        Assert.Single(attempted.Failed);
        Assert.Equal(1, attempted.Succeeded);
        Assert.Equal("first", File.ReadAllText(clear));
        Assert.Equal("in the way", File.ReadAllText(blocked));
        Assert.Equal(UndoKind.Move, redo ? stack.Next : stack.NextRedo);
        File.Delete(blocked);

        var retry = Assert.IsType<UndoStep>(stack.Take(redo));
        var completed = Run(retry);
        stack.Settle(retry, completed, redo);

        Assert.Empty(completed.Failed);
        Assert.Equal(1, completed.Succeeded);
        Assert.Equal("second", File.ReadAllText(blocked));
        Assert.Null(redo ? stack.NextRedo : stack.Next);
    }

    private static FileOpResult Run(UndoStep step) =>
        FileUndo.Run(step, null!, _ => throw new InvalidOperationException("A move undo should not recycle."), _ => { }, CancellationToken.None);
}
