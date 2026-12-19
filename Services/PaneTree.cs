using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;

namespace KillerShell.Services
{
    internal enum PaneSide { Left, Top, Right, Bottom }

    /// <summary>
    /// How the window is divided into panes: a tree whose leaves are panes and whose branches are rows or columns of
    /// any length, each child with its own share. Two rules keep one shape per layout, after every change: a branch
    /// has at least two children, and never sits inside a branch that runs the same way. That second rule is what
    /// makes three panes across thirds of the row rather than a half and two quarters.
    ///
    /// Pure arithmetic, no controls: Controls/PaneTiles.cs draws it and Shell/Tiling.cs drives it.
    /// </summary>
    internal sealed class PaneTree<T> where T : class
    {
        internal sealed class Node
        {
            internal T? Pane;
            internal bool Columns;
            internal double Weight = 1;
            internal Node? Parent;
            internal readonly List<Node> Children = [];
        }

        /// <summary>
        /// A piece of the gap between two neighbors, and the handle that resizes them. Where the lines inside the two
        /// meet across the gap it comes in pieces that move alone, with a crossing between them that moves every line
        /// that meets there.
        /// </summary>
        internal sealed class Divider(Node branch, int index, Rect bounds, Crossing? cross = null)
        {
            internal Node Branch { get; } = branch;
            internal int Index { get; } = index;
            internal Rect Bounds { get; } = bounds;
            /// <summary>The two lines that meet here, on a crossing only.</summary>
            internal Crossing? Cross { get; } = cross;
            /// <summary>True between two panes side by side, so it drags left and right.</summary>
            internal bool Columns => Branch.Columns;

            /// <summary>Whether both are on one gap, or are one crossing.</summary>
            internal bool IsOn(Divider other) => ReferenceEquals(Branch, other.Branch) && Index == other.Index
                && (Cross == null) == (other.Cross == null)
                && (Cross == null || (ReferenceEquals(Cross.Before, other.Cross!.Before) && Cross.BeforeIndex == other.Cross.BeforeIndex));
        }

        /// <summary>The lines on either side of a gap that end at the same place.</summary>
        internal sealed class Crossing(Node before, int beforeIndex, Node after, int afterIndex)
        {
            internal Node Before { get; } = before;
            internal int BeforeIndex { get; } = beforeIndex;
            internal Node After { get; } = after;
            internal int AfterIndex { get; } = afterIndex;
        }

        internal sealed class Arrangement
        {
            internal Dictionary<T, Rect> Panes { get; } = [];
            internal List<Divider> Dividers { get; } = [];

            /// <summary>Where a divider is now: the piece of its gap nearest to where it was.</summary>
            internal Divider? Find(Divider old) => Dividers.Where(old.IsOn)
                .OrderBy(d => Math.Abs(d.Bounds.X - old.Bounds.X) + Math.Abs(d.Bounds.Y - old.Bounds.Y)).FirstOrDefault();
        }

        private readonly struct Piece(Node node, Rect bounds)
        {
            internal Node Node { get; } = node;
            internal Rect Bounds { get; } = bounds;
        }

        // Well past what any screen fits at the minimum pane size; it stops a damaged setting from nesting the parser.
        private const int MaxDepth = 32;
        internal const int MaxSlots = 64;

        private Node _root;

        internal PaneTree(T first) => _root = new Node { Pane = first };
        private PaneTree(Node root) => _root = root;

        /// <summary>Every pane in reading order: across each row, then down.</summary>
        internal IReadOnlyList<T> Panes => [.. Leaves(_root).Select(leaf => leaf.Pane!)];

        internal int Count => Leaves(_root).Count();

        internal bool Contains(T pane) => Find(pane) != null;

        private static IEnumerable<Node> Leaves(Node node)
            => node.Pane != null ? [node] : node.Children.SelectMany(Leaves);

        private Node? Find(T pane) => Leaves(_root).FirstOrDefault(leaf => ReferenceEquals(leaf.Pane, pane));

        private Node Leaf(T pane) => Find(pane) ?? throw new ArgumentException("The pane is not in this layout.", nameof(pane));

        internal PaneTree<TOther> Map<TOther>(Func<T, TOther> map) where TOther : class
        {
            PaneTree<TOther>.Node Copy(Node from, PaneTree<TOther>.Node? parent)
            {
                var to = new PaneTree<TOther>.Node
                {
                    Pane = from.Pane is { } pane ? map(pane) : null,
                    Columns = from.Columns, Weight = from.Weight, Parent = parent,
                };
                foreach (var child in from.Children) to.Children.Add(Copy(child, to));
                return to;
            }
            return new PaneTree<TOther>(Copy(_root, null));
        }

        // ── Changing the layout ─────────────────────────────────

        /// <summary>
        /// Puts <paramref name="added"/> on one side of <paramref name="at"/>. Along a row or column the pane is
        /// already part of, it joins that row and everyone in it evens out; across it, the two share the old place.
        /// </summary>
        internal void Split(T at, PaneSide side, T added) => InsertBeside(Leaf(at), side, added);

        /// <summary>Gives <paramref name="added"/> a whole side of the window.</summary>
        internal void SplitEdge(PaneSide side, T added)
        {
            if (_root.Pane == null && _root.Columns == IsColumns(side))
                InsertAt(_root, IsAfter(side) ? _root.Children.Count : 0, added);
            else
                InsertBeside(_root, side, added);
        }

        internal static bool IsColumns(PaneSide side) => side is PaneSide.Left or PaneSide.Right;
        private static bool IsAfter(PaneSide side) => side is PaneSide.Right or PaneSide.Bottom;

        private void InsertBeside(Node node, PaneSide side, T added)
        {
            if (Contains(added)) throw new ArgumentException("The pane is already in this layout.", nameof(added));
            bool columns = IsColumns(side);
            if (node.Parent is { } row && row.Columns == columns)
            {
                InsertAt(row, row.Children.IndexOf(node) + (IsAfter(side) ? 1 : 0), added);
                return;
            }
            var branch = new Node { Columns = columns, Weight = node.Weight };
            Replace(node, branch);
            node.Weight = 1;
            node.Parent = branch;
            branch.Children.Add(node);
            InsertAt(branch, IsAfter(side) ? 1 : 0, added);
        }

        private static void InsertAt(Node branch, int index, T added)
        {
            branch.Children.Insert(index, new Node { Pane = added, Parent = branch });
            foreach (var child in branch.Children) child.Weight = 1;
        }

        private void Replace(Node old, Node with)
        {
            with.Parent = old.Parent;
            if (old.Parent is { } parent) parent.Children[parent.Children.IndexOf(old)] = with;
            else _root = with;
        }

        /// <summary>
        /// Takes a pane out; its neighbors keep their proportions and grow into the room. Returns the neighbor to focus.
        /// </summary>
        internal T Remove(T pane)
        {
            var leaf = Leaf(pane);
            if (leaf.Parent is not { } branch) throw new InvalidOperationException("The last pane stays.");
            int index = branch.Children.IndexOf(leaf);
            branch.Children.RemoveAt(index);
            T next = index > 0 ? Leaves(branch.Children[index - 1]).Last().Pane! : Leaves(branch.Children[0]).First().Pane!;
            if (branch.Children.Count == 1)
            {
                var only = branch.Children[0];
                only.Weight = branch.Weight;
                Replace(branch, only);
                MergeIntoParent(only);
            }
            return next;
        }

        /// <summary>Turns the row or column a pane is part of. False when it is alone or already runs that way.</summary>
        internal bool Orient(T pane, bool columns)
        {
            if (Leaf(pane).Parent is not { } branch || branch.Columns == columns) return false;
            branch.Columns = columns;
            foreach (var child in branch.Children.ToArray()) MergeIntoParent(child);
            MergeIntoParent(branch);
            return true;
        }

        internal bool HasNeighbors(T pane) => Leaf(pane).Parent != null;

        // A branch inside a branch that runs the same way is one longer row: its children take its place and its share.
        private static void MergeIntoParent(Node node)
        {
            if (node.Pane != null || node.Parent is not { } parent || parent.Columns != node.Columns) return;
            double total = node.Children.Sum(child => child.Weight);
            int index = parent.Children.IndexOf(node);
            parent.Children.RemoveAt(index);
            foreach (var child in node.Children)
            {
                child.Weight = node.Weight * child.Weight / total;
                child.Parent = parent;
                parent.Children.Insert(index++, child);
            }
        }

        // ── Measuring it ────────────────────────────────────────

        /// <summary>The smallest area that gives every pane its minimum.</summary>
        internal Size Minimum(Func<T, Size> minimum, double gap) => Minimum(_root, minimum, gap);

        private static Size Minimum(Node node, Func<T, Size> minimum, double gap)
        {
            if (node.Pane != null) return minimum(node.Pane);
            double along = gap * (node.Children.Count - 1), across = 0;
            foreach (var child in node.Children)
            {
                var size = Minimum(child, minimum, gap);
                along += node.Columns ? size.Width : size.Height;
                across = Math.Max(across, node.Columns ? size.Height : size.Width);
            }
            return node.Columns ? new Size(along, across) : new Size(across, along);
        }

        internal Arrangement Arrange(Rect area, Func<T, Size> minimum, double gap)
        {
            var result = new Arrangement();
            Place(_root, area);
            return result;

            void Place(Node node, Rect bounds)
            {
                if (node.Pane != null) { result.Panes[node.Pane] = bounds; return; }
                var pieces = Pieces(node, bounds, minimum, gap);
                for (int i = 0; i < pieces.Count; i++)
                {
                    Place(pieces[i].Node, pieces[i].Bounds);
                    if (i == pieces.Count - 1) break;
                    var line = Slice(node, bounds, End(pieces[i].Bounds, node.Columns), gap);
                    Divide(node, i, line, Start(line, !node.Columns), End(line, !node.Columns),
                        Face(pieces[i], node.Columns, true, minimum, gap), Face(pieces[i + 1], node.Columns, false, minimum, gap));
                }
            }

            // Cuts a gap where the panes on both sides of it end together, then looks again inside each piece.
            void Divide(Node branch, int index, Rect line, double from, double to, List<Piece> before, List<Piece> after)
            {
                var cuts = Cuts(before, after, branch.Columns, gap);
                if (cuts.Count == 0)
                {
                    var deeperBefore = before.Count == 1 ? Face(before[0], branch.Columns, true, minimum, gap) : before;
                    var deeperAfter = after.Count == 1 ? Face(after[0], branch.Columns, false, minimum, gap) : after;
                    if (deeperBefore.Count == before.Count && deeperAfter.Count == after.Count)
                        result.Dividers.Add(new Divider(branch, index, Stretch(from, to)));
                    else
                        Divide(branch, index, line, from, to, deeperBefore, deeperAfter);
                    return;
                }
                int b = 0, a = 0;
                foreach (var (lastBefore, lastAfter) in cuts)
                {
                    double at = End(before[lastBefore].Bounds, !branch.Columns);
                    Divide(branch, index, line, from, at, before.GetRange(b, lastBefore + 1 - b), after.GetRange(a, lastAfter + 1 - a));
                    Node one = before[lastBefore].Node, other = after[lastAfter].Node;
                    result.Dividers.Add(new Divider(branch, index, Stretch(at, at + gap),
                        new Crossing(one.Parent!, one.Parent!.Children.IndexOf(one), other.Parent!, other.Parent!.Children.IndexOf(other))));
                    from = at + gap;
                    b = lastBefore + 1;
                    a = lastAfter + 1;
                }
                Divide(branch, index, line, from, to, before.GetRange(b, before.Count - b), after.GetRange(a, after.Count - a));

                Rect Stretch(double start, double end) => branch.Columns
                    ? new Rect(line.X, start, line.Width, Math.Max(0, end - start))
                    : new Rect(start, line.Y, Math.Max(0, end - start), line.Height);
            }
        }

        private static double Start(Rect r, bool columns) => columns ? r.X : r.Y;
        private static double End(Rect r, bool columns) => columns ? r.Right : r.Bottom;

        private static List<Piece> Pieces(Node node, Rect bounds, Func<T, Size> minimum, double gap)
        {
            var pieces = new List<Piece>();
            double at = Start(bounds, node.Columns);
            double[] lengths = Lengths(node, Along(node, bounds), minimum, gap);
            for (int i = 0; i < lengths.Length; i++)
            {
                pieces.Add(new Piece(node.Children[i], Slice(node, bounds, at, lengths[i])));
                at += lengths[i] + gap;
            }
            return pieces;
        }

        // What stands along one side of a gap, in order. Of children stacked away from the gap only the last or the
        // first one meets it.
        private static List<Piece> Face(Piece piece, bool columns, bool last, Func<T, Size> minimum, double gap)
        {
            while (piece.Node.Pane == null)
            {
                var pieces = Pieces(piece.Node, piece.Bounds, minimum, gap);
                if (piece.Node.Columns != columns) return pieces;
                piece = pieces[last ? pieces.Count - 1 : 0];
            }
            return [piece];
        }

        // Where both sides of a gap end a pane at the same place, as the last piece of each before it. Half a gap off
        // still counts as level: rows with different numbers of panes drift a pixel or two apart as the window grows.
        private static List<(int Before, int After)> Cuts(List<Piece> before, List<Piece> after, bool columns, double gap)
        {
            var cuts = new List<(int, int)>();
            for (int b = 0, a = 0; b < before.Count - 1 && a < after.Count - 1;)
            {
                double off = End(before[b].Bounds, !columns) - End(after[a].Bounds, !columns);
                if (Math.Abs(off) <= gap / 2) cuts.Add((b++, a++));
                else if (off < 0) b++;
                else a++;
            }
            return cuts;
        }

        /// <summary>The nearest pane on that side of <paramref name="pane"/>, the one it shares the most edge with
        /// when two are as near. Null when the pane already meets that side of the area.</summary>
        internal T? Neighbor(T pane, PaneSide side, Rect area, Func<T, Size> minimum, double gap)
        {
            var panes = Arrange(area, minimum, gap).Panes;
            var from = panes[pane];
            bool across = side is PaneSide.Left or PaneSide.Right;
            double Distance(Rect to) => side switch
            {
                PaneSide.Left => from.Left - to.Right,
                PaneSide.Right => to.Left - from.Right,
                PaneSide.Top => from.Top - to.Bottom,
                _ => to.Top - from.Bottom,
            };
            double Shared(Rect to) => across
                ? Math.Min(from.Bottom, to.Bottom) - Math.Max(from.Top, to.Top)
                : Math.Min(from.Right, to.Right) - Math.Max(from.Left, to.Left);
            return panes.Where(entry => !ReferenceEquals(entry.Key, pane) && Distance(entry.Value) >= 0 && Shared(entry.Value) > 0)
                .OrderBy(entry => Distance(entry.Value)).ThenByDescending(entry => Shared(entry.Value))
                .Select(entry => entry.Key).FirstOrDefault();
        }

        private static double Along(Node node, Rect bounds) => node.Columns ? bounds.Width : bounds.Height;

        private static Rect Slice(Node node, Rect bounds, double at, double length) => node.Columns
            ? new Rect(at, bounds.Y, length, bounds.Height)
            : new Rect(bounds.X, at, bounds.Width, length);

        private static double[] Minimums(Node node, Func<T, Size> minimum, double gap)
            => [.. node.Children.Select(child => Minimum(child, minimum, gap)).Select(size => node.Columns ? size.Width : size.Height)];

        // Every child gets its share, except that one whose share is under its minimum gets the minimum and the rest
        // share what is left. With no room for the minimums they all shrink together.
        private static double[] Lengths(Node node, double length, Func<T, Size> minimum, double gap)
        {
            int count = node.Children.Count;
            double room = Math.Max(0, length - gap * (count - 1));
            double[] least = Minimums(node, minimum, gap), lengths = new double[count];
            double needed = least.Sum();
            if (needed >= room) return [.. least.Select(size => needed > 0 ? size * room / needed : 0)];

            var pinned = new bool[count];
            while (true)
            {
                double weight = 0, left = room;
                for (int i = 0; i < count; i++)
                    if (pinned[i]) left -= least[i]; else weight += node.Children[i].Weight;
                bool again = false;
                for (int i = 0; i < count; i++)
                {
                    lengths[i] = pinned[i] ? least[i] : left * node.Children[i].Weight / weight;
                    if (pinned[i] || lengths[i] >= least[i]) continue;
                    pinned[i] = again = true;
                }
                if (!again) return lengths;
            }
        }

        /// <summary>
        /// Moves one piece of a divider. Only the panes it separates trade room, each down to its minimum. Within
        /// <paramref name="snap"/> of the next piece along it goes level with that one, which is what lets the line
        /// across them come apart again. Returns the divider as it is afterwards, because moving a piece alone can
        /// take another nesting of the same layout.
        /// </summary>
        internal Divider MoveDivider(Divider divider, double delta, Rect area, Func<T, Size> minimum, double gap, double snap = 0)
        {
            if (snap > 0)
            {
                double at = Start(divider.Bounds, divider.Columns);
                double from = Start(divider.Bounds, !divider.Columns), to = End(divider.Bounds, !divider.Columns);
                foreach (double off in Arrange(area, minimum, gap).Dividers
                    .Where(d => d.Cross == null && d.Columns == divider.Columns
                        && (Math.Abs(End(d.Bounds, !d.Columns) + gap - from) <= gap / 2 || Math.Abs(to + gap - Start(d.Bounds, !d.Columns)) <= gap / 2))
                    .Select(d => Start(d.Bounds, d.Columns) - at)
                    .Where(off => Math.Abs(off - delta) <= snap).OrderBy(off => Math.Abs(off - delta)).Take(1).ToArray())
                    delta = off;
            }
            if (delta == 0) return divider;
            var (branch, index) = Isolate(divider, area, minimum, gap);
            var (low, high) = Reach(branch, index, area, minimum, gap);
            Shift(branch, index, Math.Max(low, Math.Min(high, delta)), area, minimum, gap);
            return Arrange(area, minimum, gap).Find(new Divider(branch, index, divider.Bounds)) ?? divider;
        }

        /// <summary>Moves a crossing, and with it the whole of its own gap and the two lines that end there.</summary>
        internal Divider MoveCross(Divider divider, double across, double down, Rect area, Func<T, Size> minimum, double gap)
        {
            if (divider.Cross is not { } cross) return divider;
            var (low, high) = Reach(divider.Branch, divider.Index, area, minimum, gap);
            double along = Math.Max(low, Math.Min(high, divider.Columns ? across : down));
            var (lowBefore, highBefore) = Reach(cross.Before, cross.BeforeIndex, area, minimum, gap);
            var (lowAfter, highAfter) = Reach(cross.After, cross.AfterIndex, area, minimum, gap);
            double other = Math.Max(Math.Max(lowBefore, lowAfter), Math.Min(Math.Min(highBefore, highAfter), divider.Columns ? down : across));
            Shift(divider.Branch, divider.Index, along, area, minimum, gap);
            Shift(cross.Before, cross.BeforeIndex, other, area, minimum, gap);
            Shift(cross.After, cross.AfterIndex, other, area, minimum, gap);
            return Arrange(area, minimum, gap).Find(divider) ?? divider;
        }

        // How far a gap can go each way before a side is at its minimum.
        private (double Low, double High) Reach(Node branch, int index, Rect area, Func<T, Size> minimum, double gap)
        {
            if (BoundsOf(branch, area, minimum, gap) is not { } bounds) return (0, 0);
            double[] lengths = Lengths(branch, Along(branch, bounds), minimum, gap), least = Minimums(branch, minimum, gap);
            return (Math.Min(0, least[index] - lengths[index]), Math.Max(0, lengths[index + 1] - least[index + 1]));
        }

        private void Shift(Node branch, int index, double delta, Rect area, Func<T, Size> minimum, double gap)
        {
            if (delta == 0 || BoundsOf(branch, area, minimum, gap) is not { } bounds) return;
            var was = Pieces(branch, bounds, minimum, gap);
            double[] lengths = Lengths(branch, Along(branch, bounds), minimum, gap);
            lengths[index] += delta;
            lengths[index + 1] -= delta;
            SetWeights(branch, lengths);
            // Panes stacked up behind the ones at the gap hold still.
            var now = Pieces(branch, bounds, minimum, gap);
            Absorb(branch.Children[index], was[index].Bounds, now[index].Bounds, minimum, gap, first: false);
            Absorb(branch.Children[index + 1], was[index + 1].Bounds, now[index + 1].Bounds, minimum, gap, first: true);
        }

        /// <summary>
        /// Nests the layout so that one piece of a gap is a whole gap of its own, with every pane where it was. Two
        /// rows whose lines meet are the same picture as columns of two, so the rows are cut at those lines and
        /// stacked the other way round.
        /// </summary>
        private (Node Branch, int Index) Isolate(Divider divider, Rect area, Func<T, Size> minimum, double gap)
        {
            var (branch, index) = (divider.Branch, divider.Index);
            bool columns = branch.Columns;
            double middle = (Start(divider.Bounds, !columns) + End(divider.Bounds, !columns)) / 2;
            while (BoundsOf(branch, area, minimum, gap) is { } bounds)
            {
                var sides = Pieces(branch, bounds, minimum, gap);
                Piece one = sides[index], other = sides[index + 1];
                if (one.Node.Pane != null || other.Node.Pane != null) break;
                var before = Pieces(one.Node, one.Bounds, minimum, gap);
                var after = Pieces(other.Node, other.Bounds, minimum, gap);
                var cuts = Cuts(before, after, columns, gap);
                if (cuts.Count == 0) break;

                // Every share becomes a length first, so a child that changes branches keeps its place on screen.
                var parent = branch.Parent;
                var exact = new List<(Node Node, double[] Lengths)>();
                foreach (var node in new[] { parent, branch, one.Node, other.Node }.Concat(one.Node.Children).Concat(other.Node.Children))
                    if (node is { Pane: null } && BoundsOf(node, area, minimum, gap) is { } room)
                        exact.Add((node, Lengths(node, Along(node, room), minimum, gap)));
                foreach (var (node, lengths) in exact) SetWeights(node, lengths);

                var turned = new Node { Columns = !columns, Weight = one.Node.Weight + gap + other.Node.Weight };
                Node? found = null;
                int foundIndex = 0, b = 0, a = 0;
                cuts.Add((before.Count - 1, after.Count - 1));
                foreach (var (lastBefore, lastAfter) in cuts)
                {
                    double start = Start(before[b].Bounds, !columns), end = End(before[lastBefore].Bounds, !columns);
                    var stack = new Node { Columns = columns, Weight = end - start, Parent = turned };
                    turned.Children.Add(stack);
                    Put(stack, before.GetRange(b, lastBefore + 1 - b), one.Node.Weight);
                    int split = stack.Children.Count - 1;
                    Put(stack, after.GetRange(a, lastAfter + 1 - a), other.Node.Weight);
                    if (found == null && (middle <= end || lastBefore == before.Count - 1)) { found = stack; foundIndex = split; }
                    b = lastBefore + 1;
                    a = lastAfter + 1;
                }

                if (branch.Children.Count > 2)
                {
                    turned.Parent = branch;
                    branch.Children.RemoveAt(index + 1);
                    branch.Children[index] = turned;
                }
                else if (parent == null) _root = turned;
                else
                {
                    // The branch is gone, and what replaces it runs the way its parent does.
                    int place = parent.Children.IndexOf(branch);
                    parent.Children.RemoveAt(place);
                    foreach (var stack in turned.Children) stack.Parent = parent;
                    parent.Children.InsertRange(place, turned.Children);
                }
                branch = found!;
                index = foundIndex;
            }
            return (branch, index);

            static void Put(Node stack, List<Piece> pieces, double length)
            {
                var only = pieces[0].Node;
                if (pieces.Count == 1 && only.Pane == null)
                {
                    // It runs the way the stack does, so its children join it, lengths and all.
                    foreach (var child in only.Children) child.Parent = stack;
                    stack.Children.AddRange(only.Children);
                    return;
                }
                if (pieces.Count > 1)
                {
                    only = new Node { Columns = !stack.Columns };
                    foreach (var piece in pieces) { piece.Node.Parent = only; only.Children.Add(piece.Node); }
                }
                only.Weight = length;
                only.Parent = stack;
                stack.Children.Add(only);
            }
        }

        private Rect? BoundsOf(Node wanted, Rect area, Func<T, Size> minimum, double gap)
        {
            return Search(_root, area);

            Rect? Search(Node node, Rect bounds)
            {
                if (ReferenceEquals(node, wanted)) return bounds;
                if (node.Pane != null) return null;
                double[] lengths = Lengths(node, Along(node, bounds), minimum, gap);
                double at = node.Columns ? bounds.X : bounds.Y;
                for (int i = 0; i < lengths.Length; i++)
                {
                    if (Search(node.Children[i], Slice(node, bounds, at, lengths[i])) is { } found) return found;
                    at += lengths[i] + gap;
                }
                return null;
            }
        }

        private static void SetWeights(Node branch, double[] lengths)
        {
            // Never zero: a weight is a share, and one that reached zero could not grow again.
            for (int i = 0; i < lengths.Length; i++) branch.Children[i].Weight = Math.Max(0.01, lengths[i]);
        }

        /// <summary>
        /// The window edge is being dragged: the last pane along each row takes the change and the others hold still,
        /// until it reaches its minimum and the one before it gives way.
        /// </summary>
        internal void Absorb(Rect before, Rect after, Func<T, Size> minimum, double gap)
            => Absorb(_root, before, after, minimum, gap, first: false);

        // The same for part of the layout, whose moving edge is at its end or, with first, at its start.
        private static void Absorb(Node node, Rect was, Rect now, Func<T, Size> minimum, double gap, bool first)
        {
            if (node.Pane != null) return;
            double[] old = Lengths(node, Along(node, was), minimum, gap), least = Minimums(node, minimum, gap);
            double[] lengths = [.. old];
            double change = Along(node, now) - Along(node, was);
            for (int step = 0; step < lengths.Length && change != 0; step++)
            {
                int i = first ? step : lengths.Length - 1 - step;
                double next = Math.Max(Math.Min(least[i], lengths[i]), lengths[i] + change);
                change -= next - lengths[i];
                lengths[i] = next;
            }
            if (Along(node, now) != Along(node, was)) SetWeights(node, lengths);
            double atOld = 0, atNew = 0;
            for (int i = 0; i < lengths.Length; i++)
            {
                Absorb(node.Children[i], Slice(node, was, atOld, old[i]), Slice(node, now, atNew, lengths[i]), minimum, gap, first);
                atOld += old[i] + gap;
                atNew += lengths[i] + gap;
            }
        }

        // ── Saving it ───────────────────────────────────────────
        // One pane is its slot number. A row of columns is c(share:child,share:child), stacked rows are r(...).

        internal string Serialize(Func<T, int> slot)
        {
            var text = new StringBuilder();
            Write(_root);
            return text.ToString();

            void Write(Node node)
            {
                if (node.Pane != null) { text.Append(slot(node.Pane).ToString(CultureInfo.InvariantCulture)); return; }
                double total = node.Children.Sum(child => child.Weight);
                text.Append(node.Columns ? "c(" : "r(");
                for (int i = 0; i < node.Children.Count; i++)
                {
                    if (i > 0) text.Append(',');
                    text.Append(Math.Max(0.0001, node.Children[i].Weight / total).ToString("0.####", CultureInfo.InvariantCulture)).Append(':');
                    Write(node.Children[i]);
                }
                text.Append(')');
            }
        }

        /// <summary>Reads a saved layout back, or null when any of it is damaged.</summary>
        internal static PaneTree<T>? TryParse(string? text, Func<int, T> pane)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string source = text!;
            int at = 0;
            var seen = new HashSet<int>();
            // Slots are checked before any pane is asked for, so a damaged layout creates none.
            var root = Read(0);
            if (root == null || at != source.Length) return null;
            return new PaneTree<int[]>(root).Map(slot => pane(slot[0]));

            PaneTree<int[]>.Node? Read(int depth)
            {
                if (depth > MaxDepth || at >= source.Length) return null;
                if (source[at] is not ('c' or 'r'))
                {
                    int start = at;
                    while (at < source.Length && source[at] is >= '0' and <= '9') at++;
                    return int.TryParse(source.Substring(start, at - start), NumberStyles.None, CultureInfo.InvariantCulture, out int slot)
                        && slot < MaxSlots && seen.Add(slot) ? new PaneTree<int[]>.Node { Pane = [slot] } : null;
                }
                var node = new PaneTree<int[]>.Node { Columns = source[at++] == 'c' };
                if (!Take('(')) return null;
                do
                {
                    int colon = source.IndexOf(':', at);
                    if (colon < 0 || !double.TryParse(source.Substring(at, colon - at), NumberStyles.AllowDecimalPoint,
                            CultureInfo.InvariantCulture, out double weight) || !(weight > 0) || weight > 1e6) return null;
                    at = colon + 1;
                    if (Read(depth + 1) is not { } child || (child.Pane == null && child.Columns == node.Columns)) return null;
                    child.Weight = weight;
                    child.Parent = node;
                    node.Children.Add(child);
                }
                while (Take(','));
                return Take(')') && node.Children.Count > 1 ? node : null;
            }

            bool Take(char c)
            {
                if (at >= source.Length || source[at] != c) return false;
                at++;
                return true;
            }
        }
    }

    /// <summary>
    /// What letting go of a dragged tab at a point would do, and the area the tab's pane would cover. The middle of a
    /// pane takes the tab in, its edges split it, and the window's own edges give the tab that whole side.
    /// </summary>
    internal sealed class PaneDrop<T> where T : class
    {
        /// <summary>The pane dropped on; null for an edge of the window.</summary>
        internal T? Pane { get; private set; }
        /// <summary>The side to split off; null to join <see cref="Pane"/>.</summary>
        internal PaneSide? Side { get; private set; }
        internal Rect Preview { get; private set; }

        /// <summary>How far into a pane its edges reach, as a share of its size. The sides always take the long one, and
        /// the top and bottom only in a pane taller than it is wide.</summary>
        private const double LongShare = 1 / 3.0, EdgeShare = 0.25;
        /// <summary>How close to the window's edge takes the whole side. Narrow, because a tab on its way to the side
        /// of one pane easily ends up there.</summary>
        internal const double WindowEdge = 12;

        private static readonly PaneSide[] Sides = [PaneSide.Left, PaneSide.Top, PaneSide.Right, PaneSide.Bottom];

        /// <param name="sourceEmpties">The tab is its pane's only one, so the drop moves the pane itself.</param>
        /// <param name="body">A pane's area without its tab strip. The strip always means "join here".</param>
        /// <param name="added">The least room the dragged tab needs in a pane of its own.</param>
        internal static PaneDrop<T>? Find(PaneTree<T> tree, T source, bool sourceEmpties, Point point, Rect area,
            Func<T, Rect> body, Func<T, Size> minimum, Size added, double gap)
        {
            if (!area.Contains(point)) return null;
            var panes = tree.Arrange(area, minimum, gap).Panes;
            T? over = panes.FirstOrDefault(pair => pair.Value.Contains(point)).Key;
            if (over == null) return null;
            bool own = ReferenceEquals(over, source);
            var join = own ? null : new PaneDrop<T> { Pane = over, Preview = panes[over] };
            Rect inner = body(over);
            if (!inner.Contains(point) || inner.Width <= 0 || inner.Height <= 0) return join;

            if (tree.Count > 1)
                foreach (var side in Sides)
                    if (Distance(inner, point, side) < WindowEdge && Touches(panes[over], area, side)
                        && Try(null, side) is { } edge) return edge;

            if (!(own && sourceEmpties))
                foreach (var side in SidesAt(inner, point))
                    if (Try(over, side) is { } split) return split;
            return join;

            PaneDrop<T>? Try(T? at, PaneSide side)
            {
                // The drop is carried out on a copy, so the preview is exactly what letting go gives.
                var fresh = new object();
                var copy = tree.Map<object>(pane => pane);
                if (sourceEmpties) copy.Remove(source);
                if (at == null) copy.SplitEdge(side, fresh); else copy.Split(at, side, fresh);
                Size Least(object pane) => ReferenceEquals(pane, fresh) ? added : minimum((T)pane);
                var needed = copy.Minimum(Least, gap);
                if (needed.Width > area.Width + 0.5 || needed.Height > area.Height + 0.5) return null;
                return new PaneDrop<T> { Pane = at, Side = side, Preview = copy.Arrange(area, Least, gap).Panes[fresh] };
            }
        }

        /// <summary>The sides of a pane this point means, the likelier one first, and none for its middle. Left and right
        /// go first all the way along, whatever the pane's shape, because a tab on its way there starts out along the
        /// top. In a pane too narrow for two side by side, the top and bottom are left with their whole width.</summary>
        private static IEnumerable<PaneSide> SidesAt(Rect r, Point p)
        {
            double rows = r.Width >= r.Height ? EdgeShare : LongShare;
            return Sides.OrderBy(side => PaneTree<T>.IsColumns(side) ? 0 : 1)
                .Where(side => Share(r, p, side) < (PaneTree<T>.IsColumns(side) ? LongShare : rows));
        }

        private static double Distance(Rect r, Point p, PaneSide side) => side switch
        {
            PaneSide.Left => p.X - r.Left,
            PaneSide.Top => p.Y - r.Top,
            PaneSide.Right => r.Right - p.X,
            _ => r.Bottom - p.Y,
        };

        private static double Share(Rect r, Point p, PaneSide side)
            => Distance(r, p, side) / (PaneTree<T>.IsColumns(side) ? r.Width : r.Height);

        private static bool Touches(Rect pane, Rect area, PaneSide side) => side switch
        {
            PaneSide.Left => pane.Left <= area.Left + 0.5,
            PaneSide.Top => pane.Top <= area.Top + 0.5,
            PaneSide.Right => pane.Right >= area.Right - 0.5,
            _ => pane.Bottom >= area.Bottom - 0.5,
        };
    }
}
