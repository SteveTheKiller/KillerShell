using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    /// <summary>Undo against real files in a temp folder. What gets recycled goes to a folder beside them, never to the real bin.</summary>
    public sealed class FileUndoTests : IDisposable
    {
        private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ks-undo-" + Guid.NewGuid().ToString("N"))).FullName;
        private readonly string _from, _to;
        private readonly PretendBin _bin;

        public FileUndoTests()
        {
            _from = Folder("from");
            _to = Folder("to");
            _bin = new PretendBin(Folder("bin"));
        }

        public void Dispose() => Directory.Delete(_root, true);

        [Fact]
        public void ACopyGoesToTheBinAndTheOriginalsStay()
        {
            string file = Write(_from, "a.txt", "a"), folder = Folder(@"from\album");
            Write(folder, "b.txt", "b");
            Write(Folder(@"from\album\deep"), "c.txt", "c");

            var undone = Undo(UndoKind.Copy, Copy(file, folder));

            Assert.Equal(3, undone.Succeeded);
            Assert.Empty(undone.Failed);
            Assert.Empty(Directory.GetFileSystemEntries(_to));
            Assert.Equal(["a", "b", "c"], AllText(_from));
            // The copied folder went in one piece, as a person would have deleted it.
            Assert.Equal([Path.Combine(_to, "a.txt"), Path.Combine(_to, "album")], _bin.Recycled.OrderBy(path => path));
        }

        [Fact]
        public void WhatChangedSinceTheCopyIsLeftAlone()
        {
            string folder = Folder(@"from\album");
            Write(folder, "kept.txt", "k");
            Write(folder, "edited.txt", "e");
            var copy = Copy(folder);
            string album = Path.Combine(_to, "album");
            Write(album, "edited.txt", "edited since");
            Write(album, "mine.txt", "made since");

            var undone = Undo(UndoKind.Copy, copy);

            Assert.Equal(1, undone.Succeeded);
            Assert.Equal(Path.Combine(album, "edited.txt"), Assert.Single(undone.Failed).Path);
            Assert.Equal(["edited since", "made since"], AllText(album));
        }

        [Fact]
        public void ACopyThatReplacedAFileCannotBeUndone()
        {
            string file = Write(_from, "a.txt", "new");
            Write(_to, "a.txt", "old");
            var copy = FileOps.CopyOrMove([file], _to, false, _ => ConflictChoice.Replace, _ => { }, CancellationToken.None);
            var stack = new UndoStack();

            stack.Push(UndoKind.Copy, copy.Changes);

            Assert.Null(stack.Next);
            Assert.Equal("new", File.ReadAllText(Path.Combine(_to, "a.txt")));
        }

        [Fact]
        public void AMoveGoesBackWhereItWas()
        {
            string file = Write(_from, "a.txt", "a"), folder = Folder(@"from\album");
            Write(folder, "b.txt", "b");
            Write(_to, "a.txt", "already here");
            var move = FileOps.CopyOrMove([file], _to, true, _ => ConflictChoice.KeepBoth, _ => { }, CancellationToken.None);
            var second = Move(folder);

            Undo(UndoKind.Move, second);
            var undone = Undo(UndoKind.Move, move);

            Assert.Equal(1, undone.Succeeded);
            Assert.Equal([file], undone.SucceededTargets);
            Assert.Equal(["a", "b"], AllText(_from));
            Assert.Equal(["already here"], AllText(_to));
            Assert.Empty(_bin.Recycled);
        }

        [Fact]
        public void AMoveToAnotherDriveBringsItsEmptyFoldersBackToo()
        {
            string folder = Folder(@"from\album");
            Write(folder, "b.txt", "b");
            Folder(@"from\album\empty");
            var move = FileOps.CopyOrMove([folder], _to, true, _ => ConflictChoice.Cancel, _ => { }, CancellationToken.None, File.Replace,
                (_, _) => throw new IOException("another drive", unchecked((int)0x80070011)));
            Assert.False(Directory.Exists(folder));

            var undone = Undo(UndoKind.Move, move);

            Assert.Empty(undone.Failed);
            Assert.True(Directory.Exists(Path.Combine(folder, "empty")));
            Assert.Equal("b", File.ReadAllText(Path.Combine(folder, "b.txt")));
            Assert.Empty(Directory.GetFileSystemEntries(_to));
        }

        [Fact]
        public void AMoveMergedIntoAFolderTakesBackOnlyItsOwn()
        {
            string folder = Folder(@"from\album");
            Write(folder, "b.txt", "b");
            Write(Folder(@"to\album"), "theirs.txt", "theirs");
            var move = FileOps.CopyOrMove([folder], _to, true, _ => ConflictChoice.Replace, _ => { }, CancellationToken.None);

            Undo(UndoKind.Move, move);

            Assert.Equal(["b"], AllText(_from));
            Assert.Equal(["theirs"], AllText(_to));
        }

        [Fact]
        public void NothingIsMovedBackOverAFileMadeSince()
        {
            string file = Write(_from, "a.txt", "a");
            var move = Move(file);
            Write(_from, "a.txt", "made since");

            var undone = Undo(UndoKind.Move, move);

            Assert.Equal(0, undone.Succeeded);
            Assert.Equal(Path.Combine(_to, "a.txt"), Assert.Single(undone.Failed).Path);
            Assert.Equal("made since", File.ReadAllText(file));
            Assert.Equal("a", File.ReadAllText(Path.Combine(_to, "a.txt")));
        }

        [Theory]
        [InlineData("second.txt")]
        [InlineData("FIRST.txt")]
        public void ARenameGetsItsOldNameBack(string renamed)
        {
            string old = Write(_from, "first.txt", "a"), now = Path.Combine(_from, renamed);
            Assert.Null(FileOps.Rename(old, renamed));

            var undone = Undo(UndoKind.Rename, [FileChange.Moved(old, now, folder: false)]);

            Assert.Equal(1, undone.Succeeded);
            Assert.Equal("first.txt", Path.GetFileName(Assert.Single(Directory.GetFiles(_from))));
        }

        [Fact]
        public void AFolderCanChangeOnlyItsCapitalsAndChangeBack()
        {
            string old = Folder(@"from\photos");
            Write(old, "a.txt", "a");

            Assert.Null(FileOps.Rename(old, "Photos"));
            Assert.Equal("Photos", Path.GetFileName(Assert.Single(Directory.GetDirectories(_from))));
            Undo(UndoKind.Rename, [FileChange.Moved(old, Path.Combine(_from, "Photos"), folder: true)]);

            Assert.Equal("photos", Path.GetFileName(Assert.Single(Directory.GetDirectories(_from))));
            Assert.Equal(["a"], AllText(_from));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ANewFolderGoesOnlyWhileItIsEmpty(bool used)
        {
            string made = Folder(@"from\New folder");
            if (used) Write(made, "a.txt", "a");

            var undone = Undo(UndoKind.NewFolder, [FileChange.Made("", made)]);

            Assert.Equal(used, Directory.Exists(made));
            Assert.Equal(used ? 0 : 1, undone.Succeeded);
            Assert.Equal(used ? 1 : 0, undone.Failed.Count);
        }

        [Fact]
        public void ADeleteComesBackFromTheBin()
        {
            string file = Write(_from, "a.txt", "a"), emptied = Write(_from, "b.txt", "b");
            var since = DateTime.UtcNow;
            _bin.Recycle([file, emptied]);
            _bin.Items.RemoveAll(item => item.Name == "b.txt");   // gone from the bin since
            _bin.Items.Add(new BinItem("older", "b.txt", _from, since.AddDays(-2), 1, false));

            var undone = Undo(UndoKind.Delete, [FileChange.Recycled(file, since), FileChange.Recycled(emptied, since)]);

            Assert.Equal(1, undone.Succeeded);
            Assert.Equal("a", File.ReadAllText(file));
            Assert.Equal(emptied, Assert.Single(undone.Failed).Path);
        }

        private RenameOver.Outcome Rename(string path, string name, bool agree = true, bool forGood = false, Action<string, string>? move = null)
            => RenameOver.Give(path, name, (file, gone) => { _asked.Add((Path.GetFileName(file), gone)); return agree; }, _bin, _bin.Recycle, _ => forGood, move);

        private readonly List<(string Name, bool ForGood)> _asked = [];

        [Fact]
        public void ARenameCanReplaceTheFileThatHasTheNameAndOneUndoBringsBothBack()
        {
            string newer = Write(_from, "KillerShot (2).exe", "new"), older = Write(_from, "KillerShot.exe", "old");

            var done = Rename(newer, "KillerShot.exe");

            Assert.Equal((older, null), (done.Renamed, done.Reason));
            Assert.Equal([("KillerShot.exe", false)], _asked);
            Assert.Equal(["new"], AllText(_from));
            Assert.Equal([older], _bin.Recycled);

            var stack = new UndoStack();
            stack.Push(UndoKind.Rename, done.Changes);
            var step = stack.Take()!;
            var undone = Undo(step.Kind, step.Changes);
            Assert.Empty(undone.Failed);
            Assert.Equal(("new", "old"), (File.ReadAllText(newer), File.ReadAllText(older)));
            Assert.Null(stack.Next);

            Assert.Empty(Undo(UndoKind.Rename, undone.Reverse).Failed);   // and again
            Assert.Equal(["new"], AllText(_from));
        }

        [Fact]
        public void CancelLeavesBothFilesAlone()
        {
            string newer = Write(_from, "b.txt", "new"), older = Write(_from, "a.txt", "old");
            var done = Rename(newer, "a.txt", agree: false);
            Assert.Null(done.Renamed);
            Assert.Null(done.Reason);
            Assert.Empty(done.Changes);
            Assert.Equal(("new", "old"), (File.ReadAllText(newer), File.ReadAllText(older)));
        }

        [Fact]
        public void WithoutARecycleBinTheQuestionSaysSoAndThereIsNothingToUndo()
        {
            string newer = Write(_from, "b.txt", "new"), older = Write(_from, "a.txt", "old");
            File.SetAttributes(older, FileAttributes.ReadOnly);
            var done = Rename(newer, "a.txt", forGood: true);
            Assert.Equal([("a.txt", true)], _asked);
            Assert.Equal(older, done.Renamed);
            Assert.Equal(["new"], AllText(_from));
            Assert.Empty(_bin.Recycled);
            var stack = new UndoStack();
            stack.Push(UndoKind.Rename, done.Changes);
            Assert.Null(stack.Next);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheOldFileComesBackWhenTheRenameFails(bool forGood)
        {
            string newer = Write(_from, "b.txt", "new"), older = Write(_from, "a.txt", "old");
            var done = Rename(newer, "a.txt", forGood: forGood, move: (_, _) => throw new IOException("in use"));
            Assert.Equal((null, "in use"), (done.Renamed, done.Reason));
            Assert.Empty(done.Changes);
            Assert.Equal(("new", "old"), (File.ReadAllText(newer), File.ReadAllText(older)));
            Assert.Equal(2, Directory.GetFileSystemEntries(_from).Length);
        }

        /// <summary>A bin that has no room for the old file deletes it for good, so by then the rename has to be sure to work.</summary>
        [Fact]
        public void AFileInUseNeverCostsTheOneThatHasTheName()
        {
            string newer = Write(_from, "b.txt", "new"), older = Write(_from, "a.txt", "old");
            using (File.Open(newer, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var done = Rename(newer, "a.txt");
                Assert.Null(done.Renamed);
                Assert.False(string.IsNullOrEmpty(done.Reason));
                Assert.Empty(done.Changes);
            }
            Assert.Empty(_bin.Recycled);
            Assert.Equal(("new", "old"), (File.ReadAllText(newer), File.ReadAllText(older)));

            // One that lets others rename it is no reason to refuse.
            using (File.Open(newer, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                Assert.Equal(older, Rename(newer, "a.txt").Renamed);
        }

        [Fact]
        public void OnlyAnotherFileIsEverReplaced()
        {
            string file = Write(_from, "a.txt", "a"), folder = Folder(@"from\album"), other = Folder(@"from\songs");
            Write(_from, "b.txt", "b");
            Assert.Equal("already exists", Rename(file, "album").Reason);
            Assert.Equal("already exists", Rename(folder, "songs").Reason);
            Assert.Equal("already exists", Rename(folder, "b.txt").Reason);
            Assert.Equal("already exists", Rename(file, "a.txt.").Reason);   // Windows drops the dot, so that is the file itself
            Assert.Empty(_asked);
            Assert.Equal("a", File.ReadAllText(file));

            var free = Rename(file, "c.txt");
            Assert.Equal(Path.Combine(_from, "c.txt"), free.Renamed);
            Assert.Equal(ChangeKind.Moved, Assert.Single(free.Changes).Kind);
            Assert.Empty(Rename(other, "songs").Changes);   // nothing changed
            Assert.Empty(_asked);
        }

        [Fact]
        public void StoppingHalfwayKeepsTheRestForLater()
        {
            var move = Move(Write(_from, "a.txt", "a"), Write(_from, "b.txt", "b"));
            using var stop = new CancellationTokenSource();
            var step = new UndoStep(UndoKind.Move, move);

            var first = FileUndo.Run(step, _bin, _bin.Recycle, progress => { if (progress.ItemsDone == 1) stop.Cancel(); }, stop.Token);

            Assert.True(first.Canceled);
            Assert.Equal(1, first.Succeeded);
            Undo(UndoKind.Move, first.Changes);
            Assert.Equal(["a", "b"], AllText(_from));
        }

        [Fact]
        public void TheLastThingDoneIsTheFirstUndone()
        {
            var stack = new UndoStack();
            Assert.Null(stack.Next);
            for (int i = 0; i < UndoStack.Most + 5; i++) stack.Push(UndoKind.NewFolder, [FileChange.Made("", "folder " + i)]);
            stack.Push(UndoKind.Copy, []);   // canceled before anything happened

            Assert.Equal(UndoKind.NewFolder, stack.Next);
            Assert.Equal("folder " + (UndoStack.Most + 4), stack.Take()!.Changes[0].To);
            int left = 0;
            while (stack.Take() != null) left++;
            Assert.Equal(UndoStack.Most - 1, left);
        }

        [Theory]
        [InlineData(nameof(UndoKind.Copy))]
        [InlineData(nameof(UndoKind.Move))]
        [InlineData(nameof(UndoKind.Rename))]
        [InlineData(nameof(UndoKind.NewFolder))]
        [InlineData(nameof(UndoKind.NewFile))]
        [InlineData(nameof(UndoKind.Delete))]
        public void RedoPutsBackWhatUndoTookBackAsOftenAsYouLike(string done)
        {
            var kind = (UndoKind)Enum.Parse(typeof(UndoKind), done);
            string file = Write(_from, "a.txt", "a"), album = Folder(@"from\album");
            Write(album, "b.txt", "b");
            Folder(@"from\album\empty");
            Write(Folder(@"to\album"), "already.txt", "here first");   // so the folder merges instead of going in one piece
            string[] before = Tree();
            DateTime since = DateTime.UtcNow;
            string made = Path.Combine(_to, "made"), renamed = Path.Combine(_from, "renamed.txt");
            IReadOnlyList<FileChange> changes;
            switch (kind)
            {
                case UndoKind.Copy: changes = Copy(file, album); break;
                case UndoKind.Move: changes = Move(file, album); break;
                case UndoKind.Rename: File.Move(file, renamed); changes = [FileChange.Moved(file, renamed, false)]; break;
                case UndoKind.NewFolder: Directory.CreateDirectory(made); changes = [FileChange.Made("", made)]; break;
                case UndoKind.NewFile: Write(_to, "made", ""); changes = [FileChange.Copied("", made, false)]; break;
                default: _bin.Recycle([file, album]); changes = [FileChange.Recycled(file, since), FileChange.Recycled(album, since)]; break;
            }
            string[] after = Tree();
            Assert.NotEqual(before, after);

            for (int round = 0; round < 2; round++)
            {
                var undone = Undo(kind, changes);
                Assert.Empty(undone.Failed);
                Assert.Equal(before, Tree());

                var redone = Undo(kind, undone.Reverse);
                Assert.Empty(redone.Failed);
                Assert.True(redone.Succeeded > 0);
                Assert.Equal(after, Tree());
                changes = redone.Reverse;
            }
        }

        [Fact]
        public void RedoLeavesWhatChangedSinceTheUndoAlone()
        {
            string edited = Write(_from, "edited.txt", "e"), taken = Write(_from, "taken.txt", "t");
            DateTime since = DateTime.UtcNow;
            _bin.Recycle([edited]);
            var deleted = Undo(UndoKind.Delete, [FileChange.Recycled(edited, since)]);
            Write(_from, "edited.txt", "edited since");
            var moved = Undo(UndoKind.Move, Move(taken));
            Write(_to, "taken.txt", "in the way");

            Assert.Equal(edited, Assert.Single(Undo(UndoKind.Delete, deleted.Reverse).Failed).Path);
            Assert.Equal(taken, Assert.Single(Undo(UndoKind.Move, moved.Reverse).Failed).Path);
            Assert.Equal(["edited since", "t"], AllText(_from));
            Assert.Equal(["in the way"], AllText(_to));
        }

        [Fact]
        public void AnythingNewEndsWhatCouldBeRedone()
        {
            var stack = new UndoStack();
            IReadOnlyList<FileChange> folder = [FileChange.Made("", "folder")];
            stack.Push(UndoKind.NewFolder, folder);
            Assert.Null(stack.NextRedo);

            Undone();
            Assert.Null(stack.Next);
            Assert.Equal(UndoKind.NewFolder, stack.NextRedo);

            var back = stack.Take(redo: true)!;
            stack.Settle(back, Result(folder, []), redo: true);
            Assert.Equal(UndoKind.NewFolder, stack.Next);
            Assert.Null(stack.NextRedo);

            Undone();
            stack.Push(UndoKind.Copy, []);   // canceled before anything happened, so nothing is new
            Assert.Equal(UndoKind.NewFolder, stack.NextRedo);
            stack.Push(UndoKind.NewFolder, folder);
            Assert.Null(stack.NextRedo);

            void Undone() => stack.Settle(stack.Take()!, Result(folder, []), redo: false);
        }

        [Fact]
        public void AnUndoStoppedHalfwayCanGoEitherWay()
        {
            var stack = new UndoStack();
            stack.Push(UndoKind.Move, [FileChange.Moved("a", "b", false), FileChange.Moved("c", "d", false)]);

            stack.Settle(stack.Take()!, Result([FileChange.Moved("d", "c", false)], [FileChange.Moved("a", "b", false)]), redo: false);

            Assert.Equal("b", Assert.Single(stack.Take()!.Changes).To);
            Assert.Equal("c", Assert.Single(stack.Take(redo: true)!.Changes).To);
        }

        private static FileOpResult Result(IReadOnlyList<FileChange> reverse, IReadOnlyList<FileChange> left)
        {
            var result = new FileOpResult { Canceled = left.Count > 0 };
            result.Reverse.AddRange(reverse);
            result.Changes.AddRange(left);
            return result;
        }

        /// <summary>Every folder and file on both sides, with what is in the files.</summary>
        private string[] Tree()
            => [.. new[] { _from, _to }.SelectMany(side => Directory.GetFileSystemEntries(side, "*", SearchOption.AllDirectories))
                .Select(path => path.Substring(_root.Length) + (File.Exists(path) ? "=" + File.ReadAllText(path) : "\\")).OrderBy(line => line, StringComparer.Ordinal)];

        private FileOpResult Undo(UndoKind kind, IReadOnlyList<FileChange> changes)
            => FileUndo.Run(new UndoStep(kind, changes), _bin, _bin.Recycle, _ => { }, CancellationToken.None);

        private IReadOnlyList<FileChange> Undoable(bool move, string[] sources)
        {
            var result = FileOps.CopyOrMove(sources, _to, move, _ => ConflictChoice.Cancel, _ => { }, CancellationToken.None);
            Assert.Empty(result.Failed);
            return result.Changes;
        }

        private FileOpResult Undo(UndoKind kind, FileOpResult done) => Undo(kind, done.Changes);
        private IReadOnlyList<FileChange> Copy(params string[] sources) => Undoable(false, sources);
        private IReadOnlyList<FileChange> Move(params string[] sources) => Undoable(true, sources);
        private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

        private static string Write(string folder, string name, string text)
        {
            string path = Path.Combine(folder, name);
            File.WriteAllText(path, text);
            return path;
        }

        private static string[] AllText(string folder)
            => [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(File.ReadAllText).OrderBy(text => text, StringComparer.Ordinal)];

        private sealed class PretendBin(string place) : IRecycleBin
        {
            internal readonly List<BinItem> Items = [];
            internal readonly List<string> Recycled = [];

            internal FileOpResult Recycle(IReadOnlyList<string> paths)
            {
                foreach (string path in paths)
                {
                    string id = Path.Combine(place, Guid.NewGuid().ToString("N"));
                    bool folder = Directory.Exists(path);
                    if (folder) Directory.Move(path, id); else File.Move(path, id);
                    Recycled.Add(path);
                    Items.Add(new BinItem(id, Path.GetFileName(path), Path.GetDirectoryName(path)!, DateTime.UtcNow, 0, folder));
                }
                return new FileOpResult { Succeeded = paths.Count };
            }

            public IReadOnlyList<BinItem> List() => Items;

            public FileOpResult Restore(IReadOnlyList<BinItem> items)
            {
                var result = new FileOpResult();
                foreach (var item in items.ToList())
                {
                    if (item.IsDirectory) Directory.Move(item.Id, item.OriginalPath); else File.Move(item.Id, item.OriginalPath);
                    Items.Remove(item);
                    result.Succeeded++;
                    result.SucceededTargets.Add(item.OriginalPath);
                }
                return result;
            }

            public FileOpResult Delete(IReadOnlyList<BinItem> items) => throw new InvalidOperationException("undo never deletes from the bin");
            public bool Empty() => throw new InvalidOperationException("undo never empties the bin");
        }
    }
}
