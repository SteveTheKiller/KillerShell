using System;
using System.IO;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    public sealed class FileOpsUndoPublicationTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void InterruptedCrossVolumeUndoReportsPublishedCopyWithoutRecordingAnUndoStep(bool cancel)
        {
            string root = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string moved = Path.Combine(root, "moved.txt");
            string original = Path.Combine(root, "original.txt");
            File.WriteAllText(moved, "moved file");
            var progress = new FileOpProgress();
            var result = new FileOpResult();
            using var cancellation = new CancellationTokenSource();

            try
            {
                using var sourceLock = cancel ? null : new FileStream(moved, FileMode.Open, FileAccess.Read, FileShare.Read);
                Exception? error = Record.Exception(() => FileOps.MoveBack(moved, original, folder: false, ref progress,
                    _ => { }, cancellation.Token, result, (incoming, destination, _) =>
                    {
                        if (incoming == moved) throw FileMoveVolumeTests.CrossDevice();
                        File.Move(incoming, destination);
                        if (cancel) cancellation.Cancel();
                    }));

                if (cancel) Assert.IsAssignableFrom<OperationCanceledException>(error);
                else Assert.Contains("could not remove source", Assert.IsAssignableFrom<IOException>(error).Message);
                Assert.Equal("moved file", File.ReadAllText(moved));
                Assert.Equal("moved file", File.ReadAllText(original));
                var partial = Assert.Single(result.PartialMoves);
                Assert.Equal((moved, original, null), (partial.Source, partial.Destination, partial.Backup));
                Assert.Empty(result.Changes);
                Assert.Empty(result.Reverse);
            }
            finally { Directory.Delete(root, recursive: true); }
        }
    }
}
