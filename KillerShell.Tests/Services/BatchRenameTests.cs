using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    /// <summary>Renaming several files at once, against real files in a temp folder.</summary>
    public sealed class BatchRenameTests : IDisposable
    {
        private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ks-batch-" + Guid.NewGuid().ToString("N"))).FullName;

        public void Dispose() => Directory.Delete(_root, true);

        [Fact]
        public void EveryItemIsNumberedInOrderAndKeepsItsOwnExtension()
        {
            var result = Rename("Trip", File_("IMG_0412.jpg"), File_("notes.final.txt"), Folder("scans.old"));

            Assert.Equal(3, result.Succeeded);
            Assert.Equal(["Trip (1).jpg", "Trip (2).txt", "Trip (3)"], Names());
            Assert.Equal("IMG_0412.jpg", Content("Trip (1).jpg"));
        }

        [Fact]
        public void ANumberSomethingElseHoldsIsSkipped()
        {
            File_("trip (2).JPG");

            Rename("Trip", File_("a.jpg"), File_("b.jpg"), File_("c.jpg"));

            Assert.Equal(["Trip (1).jpg", "trip (2).JPG", "Trip (3).jpg", "Trip (4).jpg"], Names());
            Assert.Equal("trip (2).JPG", Content("trip (2).JPG"));
        }

        [Fact]
        public void NamesTheItemsAlreadyHoldAreSharedOutAgain()
        {
            // Newest first, so the numbers have to change places.
            var result = Rename("Trip", File_("Trip (2).jpg"), File_("Trip (1).jpg"), File_("Trip (4).jpg"));

            Assert.Equal(3, result.Succeeded);
            Assert.Empty(result.Failed);
            Assert.Equal(["Trip (1).jpg", "Trip (2).jpg", "Trip (3).jpg"], Names());
            Assert.Equal("Trip (2).jpg", Content("Trip (1).jpg"));
            Assert.Equal("Trip (1).jpg", Content("Trip (2).jpg"));
            Assert.Equal("Trip (4).jpg", Content("Trip (3).jpg"));
        }

        [Fact]
        public void ItAllGoesBackInOneUndo()
        {
            var result = Rename("Trip", File_("Trip (2).jpg"), File_("Trip (1).jpg"), File_("beach.jpg"));

            var undone = FileUndo.Run(new UndoStep(UndoKind.Rename, result.Changes), null!, null!, _ => { }, CancellationToken.None);

            Assert.Empty(undone.Failed);
            Assert.Equal(["beach.jpg", "Trip (1).jpg", "Trip (2).jpg"], Names());
            Assert.All(Names(), name => Assert.Equal(name, Content(name)));
        }

        [Fact]
        public void AFolderAndAFileInsideItAreBothRenamed()
        {
            // Search results can hold both.
            string folder = Folder("album"), inside = File_(@"album\a.jpg");

            var result = Rename("Trip", folder, inside);

            Assert.Equal(2, result.Succeeded);
            Assert.True(File.Exists(Path.Combine(_root, @"Trip (1)\Trip (2).jpg")));
        }

        [Fact]
        public void OneThatCannotBeRenamedLeavesTheRestAlone()
        {
            string locked = File_("b.jpg"), first = File_("a.jpg"), last = File_("c.jpg");
            FileOpResult result;
            using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read)) result = Rename("Trip", first, locked, last);

            Assert.Equal(2, result.Succeeded);
            Assert.Equal(locked, Assert.Single(result.Failed).Path);
            Assert.Equal(["b.jpg", "Trip (1).jpg", "Trip (3).jpg"], Names());
        }

        [Fact]
        public void OneThatHadToStepAsideAndWasRefusedKeepsANameYouCanRecognize()
        {
            // The two swap, so one steps aside first. Its new name is refused and its old one is taken by then.
            string two = File_("Trip (2).jpg"), one = File_("Trip (1).jpg");

            var result = BatchRename.Run(Items(two, one), [.. BatchRename.Names(Items(two, one), "Trip", _ => false)],
                (path, name) => name == "Trip (1).jpg" ? "refused" : FileOps.Rename(path, name));

            Assert.Equal(two, Assert.Single(result.Failed).Path);
            Assert.Equal("Trip (1).jpg", Content("Trip (2).jpg"));
            string left = Assert.Single(Names(), name => name != "Trip (2).jpg");
            Assert.Matches(@"^Trip \(2\) [0-9a-f]{8}\.jpg$", left);
            Assert.Equal("Trip (2).jpg", Content(left));
        }

        [Theory]
        [InlineData(@"old\new")]
        [InlineData("what?")]
        public void ANameWindowsCannotHoldChangesNothing(string stem)
        {
            var result = Rename(stem, File_("a.jpg"), File_("b.jpg"));

            Assert.Equal(0, result.Succeeded);
            Assert.All(result.Failed, failure => Assert.Equal("invalid characters", failure.Error));
            Assert.Equal(["a.jpg", "b.jpg"], Names());
        }

        [Fact]
        public void NicknamesGoBackOnlyWithWhatWentBackAndInTheOppositeOrder()
        {
            var result = Rename("Trip", File_("Trip (2).jpg"), File_("Trip (1).jpg"), File_("beach.jpg"));
            File.Delete(Path.Combine(_root, "Trip (3).jpg"));
            var step = new UndoStep(UndoKind.Rename, result.Changes);

            var undone = FileUndo.Run(step, null!, null!, _ => { }, CancellationToken.None);

            var names = new Dictionary<string, string> { ["Trip (1).jpg"] = "two", ["Trip (2).jpg"] = "one", ["Trip (3).jpg"] = "beach" };
            foreach (var change in FileUndo.WentBack(step, undone))
            {
                names[Path.GetFileName(change.From)] = names[Path.GetFileName(change.To)];
                names.Remove(Path.GetFileName(change.To));
            }
            Assert.Equal(["Trip (1).jpg=one", "Trip (2).jpg=two", "Trip (3).jpg=beach"], names.OrderBy(pair => pair.Key).Select(pair => pair.Key + "=" + pair.Value));
        }

        [Theory]
        [InlineData(@"C:\Photos\IMG_0412.jpg", false, "IMG_0412")]
        [InlineData(@"C:\Photos\scans.old", true, "scans.old")]
        [InlineData(@"C:\Photos\.gitignore", false, ".gitignore")]
        [InlineData("docs/readme.md", false, "readme")]
        public void TheBoxStartsWithTheNameAndNotTheExtension(string path, bool folder, string stem)
            => Assert.Equal(stem, BatchRename.StemOf(new BatchItem(path, folder)));

        private FileOpResult Rename(string stem, params string[] paths)
        {
            var items = Items(paths);
            return BatchRename.Run(items, [.. BatchRename.Names(items, stem, path => File.Exists(path) || Directory.Exists(path))], FileOps.Rename);
        }

        private static List<BatchItem> Items(params string[] paths) => [.. paths.Select(path => new BatchItem(path, Directory.Exists(path)))];

        private string File_(string name)
        {
            string path = Path.Combine(_root, name);
            File.WriteAllText(path, name);
            return path;
        }

        private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

        private string Content(string name) => File.ReadAllText(Path.Combine(_root, name));

        private List<string> Names() => [.. Directory.GetFileSystemEntries(_root).Select(Path.GetFileName).OrderBy(name => name, StringComparer.OrdinalIgnoreCase)!];
    }
}
