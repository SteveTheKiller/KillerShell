using System;
using System.IO;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    public sealed class FileOpsMoveRecoveryTests
    {
        [Fact]
        public void MoveMergeKeepsEmptySourceTreeWhenDestinationIsBlocked()
        {
            string root = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            string source = Path.Combine(root, "source", "folder");
            string blocked = Path.Combine(source, "blocked");
            string target = Path.Combine(root, "target");
            string destination = Path.Combine(target, "folder");
            Directory.CreateDirectory(Path.Combine(blocked, "empty"));
            Directory.CreateDirectory(Path.Combine(source, "available"));
            Directory.CreateDirectory(destination);
            string obstruction = Path.Combine(destination, "blocked");
            File.WriteAllText(obstruction, "keep this file");

            try
            {
                var result = FileOps.CopyOrMove([source], target, move: true, _ => ConflictChoice.Replace,
                    _ => { }, CancellationToken.None);

                Assert.Contains(result.Failed, failure => failure.Path == obstruction);
                Assert.True(Directory.Exists(Path.Combine(blocked, "empty")));
                Assert.Equal("keep this file", File.ReadAllText(obstruction));
                Assert.False(Directory.Exists(Path.Combine(source, "available")));
                Assert.True(Directory.Exists(Path.Combine(destination, "available")));
            }
            finally { Directory.Delete(root, recursive: true); }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CancellationAfterCrossVolumePublicationKeepsRecoveryHistory(bool replace)
        {
            string root = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            string source = Path.Combine(root, "file.txt");
            string target = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
            string destination = Path.Combine(target, "file.txt");
            File.WriteAllText(source, "incoming");
            if (replace) File.WriteAllText(destination, "previous destination");
            using var canceled = new CancellationTokenSource();

            try
            {
                var result = FileOps.CopyOrMove([source], target, move: true, _ => ConflictChoice.Replace,
                    _ => { }, canceled.Token, (incoming, path, backup) =>
                    {
                        if (incoming == source) throw CrossDevice();
                        File.Replace(incoming, path, backup);
                        canceled.Cancel();
                    }, renameFile: (incoming, path, _) =>
                    {
                        if (incoming == source) throw CrossDevice();
                        File.Move(incoming, path);
                        canceled.Cancel();
                    });

                Assert.True(result.Canceled);
                Assert.Equal(0, result.Succeeded);
                Assert.Equal("incoming", File.ReadAllText(source));
                Assert.Equal("incoming", File.ReadAllText(destination));
                var partial = Assert.Single(result.PartialMoves);
                Assert.Equal(source, partial.Source);
                Assert.Equal(destination, partial.Destination);
                if (replace)
                    Assert.Equal("previous destination", File.ReadAllText(Assert.IsType<string>(partial.Backup)));
                else Assert.Null(partial.Backup);
                var change = Assert.Single(result.Changes);
                Assert.Equal(ChangeKind.Copied, change.Kind);
                Assert.Equal(source, change.From);
                Assert.Equal(destination, change.To);
                Assert.Equal(replace, change.Replaced);
                Assert.True(change.IsUntouched());
            }
            finally { Directory.Delete(root, recursive: true); }
        }

        [Fact]
        public void CrossVolumeSourceDeletionFailureReportsHowToRecoverReplacedDestination()
        {
            string root = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            string source = Path.Combine(root, "file.txt");
            string target = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
            string destination = Path.Combine(target, "file.txt");
            File.WriteAllText(source, "incoming");
            File.WriteAllText(destination, "previous destination");

            try
            {
                using var sourceLock = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
                var result = FileOps.CopyOrMove([source], target, move: true, _ => ConflictChoice.Replace,
                    _ => { }, CancellationToken.None, (incoming, path, backup) =>
                    {
                        if (incoming == source) throw CrossDevice();
                        File.Replace(incoming, path, backup);
                    });

                Assert.False(result.Canceled);
                Assert.Equal(0, result.Succeeded);
                Assert.Equal("incoming", File.ReadAllText(source));
                Assert.Equal("incoming", File.ReadAllText(destination));
                var partial = Assert.Single(result.PartialMoves);
                Assert.Equal(source, partial.Source);
                Assert.Equal(destination, partial.Destination);
                string backupPath = Assert.IsType<string>(partial.Backup);
                Assert.Equal("previous destination", File.ReadAllText(backupPath));
                Assert.Contains(backupPath, Assert.Single(result.Failed).Error);
                var change = Assert.Single(result.Changes);
                Assert.Equal(ChangeKind.Copied, change.Kind);
                Assert.True(change.Replaced);
            }
            finally { Directory.Delete(root, recursive: true); }
        }

        [Fact]
        public void UndoMoveCannotOverwriteAnOccupiedOriginalPath()
        {
            string root = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string moved = Path.Combine(root, "moved.txt");
            string original = Path.Combine(root, "original.txt");
            File.WriteAllText(moved, "moved file");
            File.WriteAllText(original, "new occupant");
            var progress = new FileOpProgress();

            try
            {
                Assert.ThrowsAny<IOException>(() => FileOps.MoveBack(moved, original, folder: false, ref progress,
                    _ => { }, CancellationToken.None));
                Assert.Equal("moved file", File.ReadAllText(moved));
                Assert.Equal("new occupant", File.ReadAllText(original));
            }
            finally { Directory.Delete(root, recursive: true); }
        }

        private static IOException CrossDevice() => new("Controlled cross-device rename", unchecked((int)0x80070011));
    }
}
