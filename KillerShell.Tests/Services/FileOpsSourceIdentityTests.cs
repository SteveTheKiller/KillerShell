using System;
using System.IO;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    public sealed class FileOpsSourceIdentityTests
    {
        [Fact]
        public void CrossVolumeMoveLeavesTheReplacementSourceAloneAfterPublication()
        {
            string root = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            string target = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
            string source = Path.Combine(root, "file.txt");
            string movedAside = Path.Combine(root, "moved-aside.txt");
            string destination = Path.Combine(target, "file.txt");
            File.WriteAllText(source, "original source");

            try
            {
                var result = FileOps.CopyOrMove([source], target, move: true, _ => ConflictChoice.Replace,
                    _ => { }, CancellationToken.None, File.Replace, renameFile: (incoming, path, _) =>
                    {
                        if (incoming == source) throw FileMoveVolumeTests.CrossDevice();
                        File.Move(incoming, path);
                        File.Move(source, movedAside);
                        File.WriteAllText(source, "replacement source");
                    });

                Assert.True(File.Exists(source));
                Assert.Equal("replacement source", File.ReadAllText(source));
                Assert.Equal("original source", File.ReadAllText(movedAside));
                Assert.Equal("original source", File.ReadAllText(destination));
                Assert.Equal(0, result.Succeeded);
                Assert.Contains("source", Assert.Single(result.Failed).Error);
                var partial = Assert.Single(result.PartialMoves);
                Assert.Equal(source, partial.Source);
                Assert.Equal(destination, partial.Destination);
                Assert.Equal(ChangeKind.Copied, Assert.Single(result.Changes).Kind);
            }
            finally { Directory.Delete(root, recursive: true); }
        }

        [Fact]
        public void CrossVolumeMoveDeniesAnInPlaceWriteUntilSourceDeletion()
        {
            string root = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            string target = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
            string source = Path.Combine(root, "file.txt");
            string destination = Path.Combine(target, "file.txt");
            File.WriteAllText(source, "original source");
            Exception? writeError = null;

            try
            {
                var result = FileOps.CopyOrMove([source], target, move: true, _ => ConflictChoice.Replace,
                    _ => { }, CancellationToken.None, File.Replace, renameFile: (incoming, path, _) =>
                    {
                        if (incoming == source) throw FileMoveVolumeTests.CrossDevice();
                        File.Move(incoming, path);
                        writeError = Record.Exception(() => File.WriteAllText(source, "in-place update"));
                    });

                Assert.Empty(result.Failed);
                Assert.IsAssignableFrom<IOException>(writeError);
                Assert.Equal(1, result.Succeeded);
                Assert.False(File.Exists(source));
                Assert.Equal("original source", File.ReadAllText(destination));
            }
            finally { Directory.Delete(root, recursive: true); }
        }

        [Fact]
        public void CrossVolumeMovePublishesAndRemovesAnEmptySource()
        {
            string root = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            string target = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
            string source = Path.Combine(root, "file.txt");
            string destination = Path.Combine(target, "file.txt");
            File.WriteAllBytes(source, Array.Empty<byte>());

            try
            {
                var result = FileOps.CopyOrMove([source], target, move: true, _ => ConflictChoice.Replace,
                    _ => { }, CancellationToken.None, File.Replace, renameFile: (incoming, path, _) =>
                    {
                        if (incoming == source) throw FileMoveVolumeTests.CrossDevice();
                        File.Move(incoming, path);
                    });

                Assert.Empty(result.Failed);
                Assert.Equal(1, result.Succeeded);
                Assert.False(File.Exists(source));
                Assert.Empty(File.ReadAllBytes(destination));
            }
            finally { Directory.Delete(root, recursive: true); }
        }
    }
}
