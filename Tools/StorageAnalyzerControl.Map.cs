using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Services;

namespace KillerShell.Tools
{
    // How the storage map is painted, and the legend under it. Where each rectangle goes is Services/StorageMapDrawing.cs,
    // which the exported page shares.
    internal sealed partial class StorageAnalyzerControl
    {
        private MapDrawing? _drawing;
        // Where the headings of the last drawing are: a click on one zooms in.
        private readonly Dictionary<FsNode, Rect> _headings = [];

        private void RenderMap(DrawingContext dc, Size size)
        {
            // Never walk the tree while workers are still adding to it: the child lists are only locked on the WRITE
            // side, so a mid-scan enumeration here would race them. _scanning flips on the UI thread only, after
            // aggregation is fully done.
            if (_scanning) return;
            if (_zoomRoot == null || _zoomRoot.Size <= 0 || size.Width < 4 || size.Height < 4) return;

            _gen++;
            _headings.Clear();
            _drawing ??= new MapDrawing(this);
            _drawing.DepthLimit = _depthLimit;
            _drawing.MinSize = _minSize;
            _drawing.Paint(dc, _zoomRoot, new Rect(size));
        }

        /// <summary>The folder whose heading is at this point, or null.</summary>
        private FsNode? HeadingAt(FsNode? node, Point p) =>
            node != null && _headings.TryGetValue(node, out var strip) && strip.Contains(p) ? node : null;

        /// <summary>A folder's top folder as its place under the scan root, which its color goes by. It stays the same while zooming.</summary>
        private int TopBranchIndex(FsNode n)
        {
            if (ReferenceEquals(n, _root)) return -1;   // each of its children is one
            var cur = n;
            while (cur.Parent != null && !ReferenceEquals(cur.Parent, _root)) cur = cur.Parent;
            return Math.Max(0, _root?.Children?.IndexOf(cur) ?? 0);
        }

        /// <summary>The kind of the largest file inside, for a folder too small to show what it holds.</summary>
        private static StorageKind LeadKind(FsNode n)
        {
            while (n.IsDir && n.Children is { Count: > 0 } inside) n = inside[0];
            return n.IsDir ? StorageKind.Other : n.Kind;
        }

        private sealed class MapDrawing(StorageAnalyzerControl owner) : StorageMapDrawing<FsNode>
        {
            private readonly StorageAnalyzerControl _o = owner;
            private DrawingContext _dc = null!;
            private double _scale = 1;

            // Frozen, and made anew when the theme changes.
            private readonly SolidColorBrush[] _surfaces = new SolidColorBrush[StorageMapColors.Levels], _headingInk = new SolidColorBrush[StorageMapColors.Levels],
                _sizeInk = new SolidColorBrush[StorageMapColors.Levels];
            private readonly SolidColorBrush[] _kinds = new SolidColorBrush[StorageAnalysisLogic.Kinds];
            private readonly Dictionary<int, SolidColorBrush> _branches = [];
            private static readonly SolidColorBrush Lines = Frozen(StorageMapColors.Lines), Summary = Frozen(StorageMapColors.Summary);
            private static readonly LinearGradientBrush Shade = MakeShade();
            private Typeface _face = null!;

            private static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

            private static LinearGradientBrush MakeShade()
            {
                var b = new LinearGradientBrush(Color.FromArgb((byte)(255 * StorageMapColors.LightAtStart), 255, 255, 255),
                    Color.FromArgb((byte)(255 * StorageMapColors.DarkAtEnd), 0, 0, 0), new Point(0, 0), new Point(1, 1));
                b.Freeze();
                return b;
            }

            internal void Paint(DrawingContext dc, FsNode root, Rect area)
            {
                _dc = dc;
                _scale = VisualTreeHelper.GetDpi(_o._map).DpiScaleX;
                if (_face == null) ReadTheme();
                dc.DrawRectangle(_surfaces[0], null, area);
                Draw(root, area, _o.TopBranchIndex(root));
                _dc = null!;
            }

            private void ReadTheme()
            {
                // The map's own, not the tab's: the map is a pane, and the bars around it may be light (KillerUI's PaneColors).
                Color ColorOf(string key, Color other) => _o._map.TryFindResource(key) is SolidColorBrush b ? b.Color : other;
                Color ground = ColorOf("BackgroundBrush", Colors.Black), text = ColorOf("TextBrush", Colors.White), muted = ColorOf("MutedTextBrush", text);
                for (int level = 0; level < StorageMapColors.Levels; level++)
                {
                    var surface = StorageMapColors.Surface(ground, level);
                    _surfaces[level] = Frozen(surface);
                    _headingInk[level] = Frozen(ColorContrast.ReadableOn(text, surface, 4.5));
                    _sizeInk[level] = Frozen(ColorContrast.ReadableOn(muted, surface, 4.5));
                }
                for (int kind = 0; kind < _kinds.Length; kind++) _kinds[kind] = Frozen(StorageAnalysisLogic.KindColor((StorageKind)kind));
                _face = new Typeface(_o.TryFindResource("UiFont") as FontFamily ?? new FontFamily("Segoe UI"),
                    FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            }

            // ---- the tree -------------------------------------------------------------------------------------------

            protected override string NameOf(FsNode node) => node.Name;
            protected override long SizeOf(FsNode node) => node.Size;
            protected override bool IsFolder(FsNode node) => node.IsDir;
            protected override IReadOnlyList<FsNode>? ChildrenOf(FsNode folder) => folder.Children;

            // ---- the painting ---------------------------------------------------------------------------------------

            protected override void Place(FsNode node, Rect rect)
            {
                node.Rect = rect;
                node.Gen = _o._gen;
            }

            protected override void DrawSurface(Rect rect, int level) => _dc.DrawRectangle(SurfaceAt(_surfaces, level), null, Snapped(rect));
            protected override void DrawLines(Rect row) => _dc.DrawRectangle(Lines, null, Snapped(row));
            protected override void DrawShade(Rect rect) => _dc.DrawRectangle(Shade, null, Snapped(rect));

            protected override void DrawBlock(FsNode node, Rect rect, int branch, bool summary)
            {
                var at = Snapped(rect);
                // The line to the right and below is the row's dark ground, one pixel of it.
                double pixel = 1 / _scale;
                if (at.Width > 3 * pixel && at.Height > 3 * pixel) at = new Rect(at.X, at.Y, at.Width - pixel, at.Height - pixel);
                if (at.Width > 0 && at.Height > 0) _dc.DrawRectangle(FillOf(node, branch, summary), null, at);
            }

            protected override void DrawRest(FsNode largest, Rect rect, int branch) =>
                _dc.DrawRectangle(FillOf(largest, branch, summary: false), null, Snapped(rect));

            protected override void DrawHeading(FsNode folder, string name, Rect strip, int level)
            {
                _o._headings[folder] = strip;
                bool first = level == 1;
                double room = strip.Width - 14;
                var size = Text(FormatSize(folder.Size), 12, SurfaceAt(_sizeInk, level), double.PositiveInfinity);
                double forName = room - size.Width - 8;
                bool both = forName > 40;
                var words = Text(name, first ? 15 : 13, SurfaceAt(_headingInk, level), both ? forName : room);
                // Both stand on one line of writing.
                double line = Math.Round(strip.Y + (strip.Height + words.Baseline * 0.72) / 2);
                _dc.DrawText(words, new Point(strip.X + 7, line - words.Baseline));
                if (both) _dc.DrawText(size, new Point(strip.X + 7 + words.WidthIncludingTrailingWhitespace + 8, line - size.Baseline));
            }

            protected override void DrawLabel(FsNode node, string name, Rect rect, int branch, bool summary, double light)
            {
                var ink = StorageMapColors.Ink(FillOf(node, branch, summary).Color, light) == Colors.White ? Brushes.White : Brushes.Black;
                _dc.DrawText(Text(name, 13, ink, rect.Width - 14), new Point(rect.X + 8, rect.Y + 5));
                _dc.DrawText(Text(FormatSize(node.Size), 12, ink, rect.Width - 14), new Point(rect.X + 8, rect.Y + 21));
            }

            private SolidColorBrush FillOf(FsNode node, int branch, bool summary) =>
                _o._colorByFolder ? BranchBrush(branch) : summary ? Summary : _kinds[(int)LeadKind(node)];

            private SolidColorBrush BranchBrush(int branch)
            {
                if (!_branches.TryGetValue(branch, out var brush)) _branches[branch] = brush = Frozen(StorageMapColors.Branch(Math.Max(0, branch)));
                return brush;
            }

            private static SolidColorBrush SurfaceAt(SolidColorBrush[] brushes, int level) => brushes[Math.Min(level, brushes.Length - 1)];

            private FormattedText Text(string text, double size, Brush ink, double width)
            {
                var words = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, _face, size, ink, _scale);
                if (words.Width > width)
                {
                    words.MaxLineCount = 1;
                    words.Trimming = TextTrimming.CharacterEllipsis;
                    words.MaxTextWidth = Math.Max(1, width);
                }
                return words;
            }

            // On whole pixels of the display, so an edge is never half a line.
            private Rect Snapped(Rect r)
            {
                double left = Math.Round(r.Left * _scale) / _scale, top = Math.Round(r.Top * _scale) / _scale;
                return new Rect(left, top, Math.Max(0, Math.Round(r.Right * _scale) / _scale - left), Math.Max(0, Math.Round(r.Bottom * _scale) / _scale - top));
            }
        }

        // ---- the legend ---------------------------------------------------------------------------------------------

        // What the shown folder's bytes are, by kind, until it or its contents change.
        private long[]? _kindBytes;
        private FsNode? _kindBytesOf;

        private long[] KindBytes(FsNode folder)
        {
            if (_kindBytes != null && ReferenceEquals(_kindBytesOf, folder)) return _kindBytes;
            var bytes = new long[StorageAnalysisLogic.Kinds];
            var todo = new Stack<FsNode>();
            todo.Push(folder);
            while (todo.Count > 0)
            {
                var children = todo.Pop().Children;
                if (children == null) continue;
                foreach (var child in children)
                    if (child.IsDir) todo.Push(child);
                    else bytes[(int)child.Kind] += child.Size;
            }
            _kindBytesOf = folder;
            return _kindBytes = bytes;
        }

        /// <summary>The kinds in the folder on the map, largest first, each with its color, its name and its share.</summary>
        private void UpdateLegend()
        {
            _legend.Children.Clear();
            bool shown = !_colorByFolder && !_scanning && _zoomRoot is { Size: > 0 };
            _legend.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            if (!shown) return;

            foreach (var (kind, share) in StorageAnalysisLogic.Shares(KindBytes(_zoomRoot!), _zoomRoot!.Size))
            {
                var color = new Border
                {
                    Width = 12, Height = 12, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(StorageAnalysisLogic.KindColor(kind)),
                };
                TextBlock Word(string ink, Thickness margin)
                {
                    var t = new TextBlock { FontSize = 13, Margin = margin, VerticalAlignment = VerticalAlignment.Center };
                    t.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
                    t.SetResourceReference(TextBlock.ForegroundProperty, ink);
                    return t;
                }
                var name = Word("TextBrush", new Thickness(0));
                name.SetResourceReference(TextBlock.TextProperty, StorageAnalysisLogic.KindName(kind).Key);
                var percent = Word("MutedTextBrush", new Thickness(6, 0, 0, 0));
                percent.Text = share;

                var label = new Controls.CutFace
                {
                    NoLine = true, Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 2, 5, 2),
                    Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { color, name, percent } },
                };
                Controls.CutTab.SetPlace(label, (int)kind);   // its own cut, wherever its share puts it
                label.SetResourceReference(Controls.CutFace.CutFillProperty, "QuietFaceBrush");
                _legend.Children.Add(label);
            }
        }
    }
}
