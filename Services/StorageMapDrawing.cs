using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace KillerShell.Services
{
    /// <summary>
    /// The storage map's layout, one for the tab and for the exported page. A folder has a gap around it, a heading with its
    /// name and size where there is room, and its files and folders inside, each as large as its share of that folder. What
    /// gets drawn, and with what, is up to the class that derives from it.
    /// <para>Children come largest first. The layout stops at the first one too small to see and fills what is left as one
    /// block, so a folder with a hundred thousand tiny files costs no more than one with a few.</para>
    /// </summary>
    internal abstract class StorageMapDrawing<T> where T : class
    {
        /// <summary>How many folder levels get their own rectangles, 0 for all of them.</summary>
        internal int DepthLimit { get; set; }
        /// <summary>Nothing smaller than this is drawn on its own. Its bytes stay in its folder's block.</summary>
        internal long MinSize { get; set; }

        /// <summary>Between the names of folders that hold nothing but the next one, as in the tab's path.</summary>
        internal const string Separator = " \\ ";

        internal const double FirstHeading = 26, Heading = 21;
        private const double FirstGap = 4, Gap = 2;
        private const double SmallestArea = 2;      // square units: below it a file is no longer a rectangle anyone can see
        private const double Tight = 24;            // a folder smaller than this has no room for a frame of its own

        // ---- the tree -----------------------------------------------------------------------------------------------

        protected abstract string NameOf(T node);
        protected abstract long SizeOf(T node);
        protected abstract bool IsFolder(T node);
        protected abstract IReadOnlyList<T>? ChildrenOf(T folder);

        // ---- what gets drawn, in this order --------------------------------------------------------------------------

        /// <summary>The rectangle this node ended up with.</summary>
        protected abstract void Place(T node, Rect rect);
        /// <summary>A folder's own surface, one step lighter for each level.</summary>
        protected abstract void DrawSurface(Rect rect, int level);
        /// <summary>The dark ground under a row of files. It shows as the thin lines between them.</summary>
        protected abstract void DrawLines(Rect row);
        /// <summary>One file, or a folder that is one block. <paramref name="branch"/> is its top folder.</summary>
        protected abstract void DrawBlock(T node, Rect rect, int branch, bool summary);
        /// <summary>The items too small to see, as one block. <paramref name="largest"/> is the largest of them.</summary>
        protected abstract void DrawRest(T largest, Rect rect, int branch);
        /// <summary>The light over a folder's files, from the upper left to the lower right.</summary>
        protected abstract void DrawShade(Rect rect);
        protected abstract void DrawHeading(T folder, string name, Rect strip, int level);
        /// <summary>Name and size on a block with room for both. <paramref name="light"/> is where it lies in the light, 0 to 1.</summary>
        protected abstract void DrawLabel(T node, string name, Rect rect, int branch, bool summary, double light);

        // ---- the layout ----------------------------------------------------------------------------------------------

        private Rect[] _rects = new Rect[256];      // a stack: a folder's own children, then those of the folder it goes into
        private int _top;

        /// <summary>Draws a folder's contents into the area. With <paramref name="branch"/> below 0 each child is a branch of its own.</summary>
        internal void Draw(T root, Rect area, int branch = -1)
        {
            _top = 0;
            Place(root, area);
            DrawContents(root, area, depth: 1, level: 0, branch);
        }

        private void DrawContents(T folder, Rect area, int depth, int level, int branch)
        {
            var children = ChildrenOf(folder);
            long total = SizeOf(folder);
            if (children == null || total <= 0 || area.Width < 1 || area.Height < 1) return;

            double x = area.X, y = area.Y, width = area.Width, height = area.Height;
            // Against the folder's full size: what is hidden keeps its room, and the rest keeps its true share.
            double scale = width * height / total;
            int first = _top, count = 0;
            bool shade = false;

            while (count < children.Count && width >= 0.5 && height >= 0.5)
            {
                long largest = SizeOf(children[count]);
                if (largest < MinSize || largest * scale < SmallestArea) break;

                // A row along the shorter side, for as long as another one makes its rectangles squarer.
                bool across = width < height;
                double side = across ? width : height, sum = 0, worst = double.MaxValue, top = largest * scale;
                int end = count;
                while (end < children.Count)
                {
                    long size = SizeOf(children[end]);
                    if (size <= 0 || size < MinSize) break;
                    double one = size * scale, next = sum + one;
                    double ratio = Math.Max(side * side * top / (next * next), next * next / (side * side * one));
                    if (ratio > worst) break;
                    sum = next;
                    worst = ratio;
                    end++;
                }

                double thick = sum / side, at = across ? x : y;
                var row = across ? new Rect(x, y, width, thick) : new Rect(x, y, thick, height);
                if (level > 0) DrawLines(row);
                for (; count < end; count++)
                {
                    double along = SizeOf(children[count]) * scale / thick;
                    var rect = across ? new Rect(at, y, along, thick) : new Rect(x, at, thick, along);
                    at += along;
                    if (!IsFolder(children[count]))
                    {
                        if (level == 0) rect = Framed(rect, 0);
                        Place(children[count], rect);
                        DrawBlock(children[count], rect, branch < 0 ? count : branch, summary: false);
                        shade = true;
                    }
                    Push(rect);
                }
                if (across) { y += thick; height = Math.Max(0, height - thick); }
                else { x += thick; width = Math.Max(0, width - thick); }
            }

            Rect? hidden = null;
            if (width >= 1 && height >= 1)
            {
                var rest = new Rect(x, y, width, height);
                if (level == 0) rest = Framed(rest, 0);
                if (count < children.Count && SizeOf(children[count]) >= Math.Max(1, MinSize))
                {
                    DrawRest(children[count], rest, branch < 0 ? count : branch);
                    if (level == 0) DrawShade(rest);
                    shade = true;
                }
                else hidden = rest;
            }
            // The first level's files stand on their own, so each has its own light.
            if (shade && level > 0) DrawShade(area);
            // Room that is taken by what the smallest size hides. It is no file, so it has no file's color.
            if (hidden is { } empty) DrawSurface(empty, level + 2);

            for (int i = 0; i < count; i++)
            {
                var rect = _rects[first + i];
                int own = branch < 0 ? i : branch;
                if (IsFolder(children[i])) DrawFolder(children[i], rect, depth, level, own);
                else
                {
                    if (level == 0) DrawShade(rect);
                    if (HasRoomForLabel(rect))
                        DrawLabel(children[i], NameOf(children[i]), rect, own, summary: false, level == 0 ? 0.1 : Light(rect, area));
                }
            }
            _top = first;
        }

        private void DrawFolder(T folder, Rect outer, int depth, int level, int branch)
        {
            // The row's dark ground is under it. Around a folder it is the surface of the folder it lies in.
            if (level > 0) DrawSurface(outer, level);
            var rect = Framed(outer, level);
            Place(folder, rect);

            string name = NameOf(folder);
            while ((DepthLimit <= 0 || depth < DepthLimit) && OnlyFolderIn(folder) is { } inner)
            {
                folder = inner;
                name += Separator + NameOf(folder);
                Place(folder, rect);
                depth++;
            }

            bool capped = DepthLimit > 0 && depth >= DepthLimit;
            double smaller = Math.Min(rect.Width, rect.Height);
            if (capped || smaller < 3)
            {
                DrawBlock(folder, rect, branch, summary: capped);
                if (smaller < 3) return;
                DrawShade(rect);
                if (HasRoomForLabel(rect)) DrawLabel(folder, name, rect, branch, summary: true, 0.1);
                return;
            }

            DrawSurface(rect, level + 1);
            double edge = smaller < Tight ? 0 : level == 0 ? FirstGap : Gap;
            double head = rect.Width >= 54 && rect.Height >= 40 ? (level == 0 ? FirstHeading : Heading) : 0;
            if (head > 0) DrawHeading(folder, name, new Rect(rect.X, rect.Y, rect.Width, head), level + 1);
            double above = head > 0 ? head : edge;
            DrawContents(folder, new Rect(rect.X + edge, rect.Y + above, rect.Width - 2 * edge, rect.Height - above - edge),
                depth + 1, level + 1, branch);
        }

        /// <summary>The folder that holds all of this one's bytes, if there is one. What it is beside is empty.</summary>
        private T? OnlyFolderIn(T folder)
        {
            var children = ChildrenOf(folder);
            return children is { Count: > 0 } && IsFolder(children[0]) && SizeOf(children[0]) == SizeOf(folder) ? children[0] : null;
        }

        /// <summary>The room around a folder. A small one keeps as much as it can spare and never disappears.</summary>
        private static Rect Framed(Rect rect, int level)
        {
            double smaller = Math.Min(rect.Width, rect.Height);
            double gap = smaller < 8 ? 0 : smaller < Tight ? 1 : level == 0 ? FirstGap : Gap;
            return new Rect(rect.X + gap, rect.Y + gap, rect.Width - 2 * gap, rect.Height - 2 * gap);
        }

        private static bool HasRoomForLabel(Rect rect) => rect.Width > 70 && rect.Height > 38;

        // Where a label starts in the light of the whole folder, which runs along the diagonal.
        private static double Light(Rect rect, Rect area) =>
            Math.Max(0, Math.Min(1, ((rect.X + 30 - area.X) / area.Width + (rect.Y + 20 - area.Y) / area.Height) / 2));

        private void Push(Rect rect)
        {
            if (_top == _rects.Length) Array.Resize(ref _rects, _rects.Length * 2);
            _rects[_top++] = rect;
        }
    }

    /// <summary>The storage map's colors: its surfaces, what a folder is colored by its place, the light and the letters.</summary>
    internal static class StorageMapColors
    {
        internal const int Levels = 7;

        /// <summary>The ground is the window's background, and each level is one step lighter. White has nowhere lighter to go, so there it is darker.</summary>
        internal static Color Surface(Color ground, int level)
        {
            if (level <= 0) return ground;
            double step = 0.045 + 0.05 * (Math.Min(level, Levels - 1) - 1), light = ColorContrast.Luminance(ground);
            if (light is > 0.4 and <= 0.85) step *= 2.8;   // from a light gray there is less way to go, so each step is longer
            return ColorContrast.Mix(ground, light > 0.85 ? Colors.Black : Colors.White, step);
        }

        /// <summary>A block that stands for a whole folder: it has no single kind.</summary>
        internal static readonly Color Summary = Color.FromRgb(0x6E, 0x7B, 0x91);
        internal static readonly Color Lines = Color.FromRgb(0x2A, 0x2B, 0x2E);

        /// <summary>A top folder's color, stepped by the golden angle so neighbors differ.</summary>
        internal static Color Branch(int index)
        {
            double h = index * 137.508 % 360 / 60, v = 0.72, s = 0.45, c = v * s, m = v - c, x = c * (1 - Math.Abs(h % 2 - 1));
            var (r, g, b) = (int)h switch { 0 => (c, x, 0d), 1 => (x, c, 0d), 2 => (0d, c, x), 3 => (0d, x, c), 4 => (x, 0d, c), _ => (c, 0d, x) };
            return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
        }

        internal const double LightAtStart = 0.10, DarkAtEnd = 0.30;

        /// <summary>Black or white, whichever reads better on this color at this point of the light. One of the two always has 4.5 to 1.</summary>
        internal static Color Ink(Color fill, double light)
        {
            // The gradient goes from white at 0.10 to black at 0.30, premultiplied, so both fade through each other.
            double white = LightAtStart * (1 - light), black = DarkAtEnd * light, keep = 1 - white - black;
            var shaded = Color.FromRgb((byte)(fill.R * keep + 255 * white), (byte)(fill.G * keep + 255 * white), (byte)(fill.B * keep + 255 * white));
            return ColorContrast.Luminance(shaded) > 0.179 ? Colors.Black : Colors.White;
        }
    }
}
