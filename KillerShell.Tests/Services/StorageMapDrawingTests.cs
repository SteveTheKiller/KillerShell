using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    /// <summary>Where the storage map puts its rectangles, for the tab and the exported page alike.</summary>
    public sealed class StorageMapDrawingTests
    {
        private sealed class Node
        {
            internal string Name = "";
            internal long Size;
            internal List<Node>? Children;
        }

        private static Node File(string name, long size) => new() { Name = name, Size = size };
        private static Node Folder(string name, params Node[] children) => new()
        {
            Name = name, Children = children.OrderByDescending(c => c.Size).ToList(), Size = children.Sum(c => c.Size),
        };

        private sealed class Recorder : StorageMapDrawing<Node>
        {
            internal readonly Dictionary<string, Rect> Placed = [];
            internal readonly List<string> Headings = [], Labels = [], Summaries = [];
            internal readonly List<string> Rests = [];
            internal readonly List<(Rect Rect, int Level)> Surfaces = [];
            internal int Blocks;

            protected override string NameOf(Node node) => node.Name;
            protected override long SizeOf(Node node) => node.Size;
            protected override bool IsFolder(Node node) => node.Children != null;
            protected override IReadOnlyList<Node>? ChildrenOf(Node folder) => folder.Children;
            protected override void Place(Node node, Rect rect) => Placed[node.Name] = rect;
            protected override void DrawSurface(Rect rect, int level) => Surfaces.Add((rect, level));
            protected override void DrawLines(Rect row) { }
            protected override void DrawBlock(Node node, Rect rect, int branch, bool summary) { Blocks++; if (summary) Summaries.Add(node.Name); }
            protected override void DrawRest(Node largest, Rect rect, int branch) => Rests.Add(largest.Name);
            protected override void DrawShade(Rect rect) { }
            protected override void DrawHeading(Node folder, string name, Rect strip, int level) => Headings.Add(name);
            protected override void DrawLabel(Node node, string name, Rect rect, int branch, bool summary, double light) => Labels.Add(name);
        }

        private static readonly Rect Screen = new(0, 0, 1000, 600);
        private static double Area(Rect r) => r.Width * r.Height;

        [Fact]
        public void FilesOfOneFolder_AreAsLargeAsTheirShare()
        {
            var map = new Recorder();
            map.Draw(Folder("root", Folder("music", File("a", 50), File("b", 30), File("c", 20)), File("other", 40)), Screen);

            double unit = Area(map.Placed["c"]) / 20;
            Assert.Equal(50, Area(map.Placed["a"]) / unit, 6);
            Assert.Equal(30, Area(map.Placed["b"]) / unit, 6);
        }

        [Fact]
        public void EverythingLiesInsideItsFolder_AndFoldersKeepApart()
        {
            var map = new Recorder();
            map.Draw(Folder("root", Folder("music", File("a", 50), File("b", 30)), Folder("video", File("c", 60), File("d", 10))), Screen);

            Assert.True(map.Placed["music"].Contains(map.Placed["a"]) && map.Placed["music"].Contains(map.Placed["b"]));
            var apart = Rect.Inflate(map.Placed["music"], 7.9, 7.9);
            Assert.False(apart.Contains(map.Placed["video"].TopLeft) || apart.IntersectsWith(map.Placed["video"]));
            Assert.Equal(new[] { "music", "video" }, map.Headings.OrderBy(h => h));
        }

        [Fact]
        public void FoldersWithNothingButTheNext_ShareOneHeadingAndOneRectangle()
        {
            var map = new Recorder();
            map.Draw(Folder("root", Folder("Users", Folder("Demo", Folder("Videos", File("a", 60)), Folder("Music", File("b", 40)))), File("c", 50)), Screen);

            Assert.Contains("Users \\ Demo", map.Headings);
            Assert.Equal(map.Placed["Users"], map.Placed["Demo"]);
        }

        [Fact]
        public void AChain_StopsAtTheDepthLimit()
        {
            var map = new Recorder { DepthLimit = 2 };
            map.Draw(Folder("root", Folder("Users", Folder("Demo", Folder("Videos", File("a", 60)))), File("c", 50)), Screen);

            Assert.Equal(new[] { "Demo" }, map.Summaries);
            Assert.Contains("Users \\ Demo", map.Labels);
            Assert.False(map.Placed.ContainsKey("Videos"));
        }

        [Fact]
        public void ATinyFolder_StillGetsABlock()
        {
            var map = new Recorder();
            map.Draw(Folder("root", File("large", 998), Folder("tiny", File("a", 2))), Screen);   // two pixels wide

            Assert.True(map.Placed["tiny"].Width > 0 && map.Placed["tiny"].Height > 0);
            Assert.Equal(2, map.Blocks);
        }

        [Fact]
        public void WhatIsHiddenBySize_KeepsItsRoom()
        {
            var map = new Recorder { MinSize = 10 };
            map.Draw(Folder("root", Folder("music", File("a", 75), File("b", 9), File("c", 8), File("d", 8))), Screen);

            Assert.False(map.Placed.ContainsKey("b"));
            Assert.Empty(map.Rests);   // no block in a file's color
            var room = map.Surfaces.Last();
            Assert.Equal(3, room.Level);
            Assert.Equal(3, Area(map.Placed["a"]) / Area(room.Rect), 6);
        }

        [Fact]
        public void FilesTooSmallToSee_BecomeOneBlock()
        {
            var many = Enumerable.Range(0, 200_000).Select(i => File("small " + i, 1)).Append(File("large", 200_000)).ToArray();
            var map = new Recorder();
            map.Draw(Folder("root", Folder("cache", many)), new Rect(0, 0, 400, 300));

            Assert.InRange(map.Blocks, 1, 10);
            Assert.StartsWith("small", Assert.Single(map.Rests));
        }

        [Fact]
        public void EveryLetterOnAFile_Has45To1()
        {
            var fills = Enumerable.Range(1, StorageAnalysisLogic.Kinds - 1).Select(k => StorageAnalysisLogic.KindColor((StorageKind)k))
                .Concat(Enumerable.Range(0, 40).Select(StorageMapColors.Branch)).Append(StorageMapColors.Summary);
            foreach (var fill in fills)
                for (double light = 0; light <= 1; light += 0.05)
                {
                    double white = 0.10 * (1 - light), black = 0.30 * light;
                    byte Lit(byte v) => (byte)(v * (1 - white - black) + 255 * white);
                    var lit = Color.FromRgb(Lit(fill.R), Lit(fill.G), Lit(fill.B));
                    Assert.True(ColorContrast.Contrast(StorageMapColors.Ink(fill, light), lit) >= 4.5, $"{fill} at {light:0.00}");
                }
        }

        [Fact]
        public void EachLevel_IsAnotherSurface()
        {
            foreach (var ground in new[] { Colors.Black, Color.FromRgb(0x1C, 0x1C, 0x1C), Color.FromRgb(0xCC, 0xCC, 0xCC), Color.FromRgb(0xC0, 0xC0, 0xC0), Colors.White })
                for (int level = 1; level < StorageMapColors.Levels - 1; level++)
                    Assert.NotEqual(StorageMapColors.Surface(ground, level - 1), StorageMapColors.Surface(ground, level));
        }
    }
}
