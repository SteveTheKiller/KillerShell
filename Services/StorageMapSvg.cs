using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using KillerShell.Tools;

namespace KillerShell.Services
{
    /// <summary>
    /// The storage map as an SVG for the exported page, laid out as the tab lays it out (StorageMapDrawing). The page changes
    /// its theme by itself, so surfaces and headings have classes, whose colors <see cref="ThemeVariables"/> gives each theme.
    /// </summary>
    internal sealed class StorageMapSvg : StorageMapDrawing<StorageReportNode>
    {
        private const double Width = 1200, Height = 620;
        private readonly StringBuilder _sb;
        private readonly bool _byFolder;
        private readonly long _total;
        private StorageReportNode? _folder;     // placed, and its surface not drawn yet
        private readonly Typeface _face = new("Segoe UI");

        private StorageMapSvg(StringBuilder sb, StorageReport report)
        {
            _sb = sb;
            _byFolder = report.ColorByFolder;
            _total = report.TotalSize;
            DepthLimit = report.DepthLimit;
            MinSize = report.MinimumSize;
        }

        internal static void Append(StringBuilder sb, StorageReport report, string label)
        {
            SortBySize(report.Root);
            sb.Append("<svg viewBox='0 0 ").Append(N(Width)).Append(' ').Append(N(Height)).Append("' role='img' aria-label='").Append(label)
              .Append("'><defs><linearGradient id='light' x1='0' y1='0' x2='1' y2='1'><stop offset='0' stop-color='#fff' stop-opacity='")
              .Append(N(StorageMapColors.LightAtStart)).Append("'/><stop offset='1' stop-color='#000' stop-opacity='").Append(N(StorageMapColors.DarkAtEnd))
              .Append("'/></linearGradient></defs>");
            var all = new Rect(0, 0, Width, Height);
            var map = new StorageMapSvg(sb, report);
            map.Rectangle(all, "m0");
            map.Draw(report.Root, all, report.Branch);
            sb.Append("</svg>");
        }

        /// <summary>The kinds under the map, largest first. By folder there is none: the headings name the folders.</summary>
        internal static void AppendLegend(StringBuilder sb, StorageReport report, Func<string, string, string> text)
        {
            if (report.ColorByFolder) return;
            sb.Append("<div class='legend'>");
            foreach (var (kind, share) in StorageAnalysisLogic.Shares(report.KindBytes ?? Count(report.Root), report.TotalSize))
            {
                var name = StorageAnalysisLogic.KindName(kind);
                sb.Append("<span><i class='k").Append((int)kind).Append("'></i>").Append(E(text(name.Key, name.English)))
                  .Append(" <b>").Append(E(share)).Append("</b></span>");
            }
            sb.Append("</div>");
        }

        /// <summary>What a theme has to say: the folder surfaces, and the words on them.</summary>
        internal static void ThemeVariables(StringBuilder sb, Color ground, Color text, Color muted)
        {
            for (int level = 0; level < StorageMapColors.Levels; level++)
            {
                var surface = StorageMapColors.Surface(ground, level);
                sb.Append(";--m").Append(level).Append(':').Append(Hex(surface))
                  .Append(";--h").Append(level).Append(':').Append(Hex(ColorContrast.ReadableOn(text, surface, 4.5)))
                  .Append(";--s").Append(level).Append(':').Append(Hex(ColorContrast.ReadableOn(muted, surface, 4.5)));
            }
        }

        internal static void Styles(StringBuilder sb)
        {
            sb.Append("svg{display:block;width:100%;height:auto}svg rect{shape-rendering:crispEdges}svg text{font:13px 'Segoe UI',sans-serif;pointer-events:none}")
              .Append("svg .t{font-size:15px}svg .z{font-size:12px}.l{fill:").Append(Hex(StorageMapColors.Lines)).Append("}.sum{fill:").Append(Hex(StorageMapColors.Summary)).Append('}');
            for (int level = 0; level < StorageMapColors.Levels; level++)
                sb.Append(".m").Append(level).Append("{fill:var(--m").Append(level).Append(")}.h").Append(level).Append("{fill:var(--h").Append(level)
                  .Append(")}.s").Append(level).Append("{fill:var(--s").Append(level).Append(")}");
            for (int kind = 1; kind < StorageAnalysisLogic.Kinds; kind++)
            {
                string color = Hex(StorageAnalysisLogic.KindColor((StorageKind)kind));
                sb.Append(".k").Append(kind).Append("{fill:").Append(color).Append(";background:").Append(color).Append('}');
            }
            sb.Append(".legend{display:flex;flex-wrap:wrap;gap:4px 6px;margin-top:8px}.legend span{display:flex;align-items:center;gap:7px;padding:5px 10px;background:var(--surface);clip-path:polygon(0 2px,100% 0,calc(100% - 2px) 100%,2px calc(100% - 1px))}")
              .Append(".legend span:nth-child(even){clip-path:polygon(2px 0,100% 2px,100% calc(100% - 2px),0 100%)}.legend i{width:12px;height:12px}.legend b{font-weight:400;color:var(--muted)}");
        }

        // ---- the tree -----------------------------------------------------------------------------------------------

        protected override string NameOf(StorageReportNode node) => node.Name;
        protected override long SizeOf(StorageReportNode node) => node.Size;
        protected override bool IsFolder(StorageReportNode node) => node.IsDirectory;
        protected override IReadOnlyList<StorageReportNode>? ChildrenOf(StorageReportNode folder) => folder.Children;

        private static void SortBySize(StorageReportNode folder)
        {
            folder.Children.Sort((left, right) => right.Size.CompareTo(left.Size));
            foreach (var child in folder.Children) if (child.IsDirectory) SortBySize(child);
        }

        private static long[] Count(StorageReportNode folder, long[]? into = null)
        {
            into ??= new long[StorageAnalysisLogic.Kinds];
            foreach (var child in folder.Children)
                if (child.IsDirectory) Count(child, into);
                else into[(int)StorageAnalysisLogic.KindOf(child.Name)] += child.Size;
            return into;
        }

        // ---- the drawing -------------------------------------------------------------------------------------------

        protected override void Place(StorageReportNode node, Rect rect) => _folder = node.IsDirectory ? node : null;

        protected override void DrawSurface(Rect rect, int level)
        {
            // The first surface after a folder got its place is its own, and says what it is.
            Rectangle(rect, "m" + Level(level), _folder);
            _folder = null;
        }

        protected override void DrawLines(Rect row) => Rectangle(row, "l");

        protected override void DrawShade(Rect rect) =>
            _sb.Append("<rect ").Append(Box(rect)).Append(" fill='url(#light)' pointer-events='none'/>");

        protected override void DrawBlock(StorageReportNode node, Rect rect, int branch, bool summary)
        {
            _folder = null;
            Filled(node, rect.Width > 3 && rect.Height > 3 ? new Rect(rect.X, rect.Y, rect.Width - 1, rect.Height - 1) : rect, branch, summary, node);
        }

        protected override void DrawRest(StorageReportNode largest, Rect rect, int branch) => Filled(largest, rect, branch, false, null);

        private void Filled(StorageReportNode node, Rect rect, int branch, bool summary, StorageReportNode? says)
        {
            if (_byFolder) Rectangle(rect, null, says, Hex(StorageMapColors.Branch(Math.Max(0, branch))));
            else Rectangle(rect, summary ? "sum" : "k" + (int)LeadKind(node), says);
        }

        protected override void DrawHeading(StorageReportNode folder, string name, Rect strip, int level)
        {
            double room = strip.Width - 14, letters = level == 1 ? 15 : 13;
            string size = StorageAnalysisLogic.FormatSize(folder.Size);
            double forName = room - Wide(size, 12) - 8;
            bool both = forName > 40;
            string shown = Cut(name, letters, both ? forName : room);
            double line = Math.Round(strip.Y + strip.Height / 2 + 5);
            Words(shown, strip.X + 7, line, (level == 1 ? "t " : "") + "h" + Level(level));
            if (both) Words(size, strip.X + 15 + Wide(shown, letters), line, "z s" + Level(level));
        }

        protected override void DrawLabel(StorageReportNode node, string name, Rect rect, int branch, bool summary, double light)
        {
            Color fill = _byFolder ? StorageMapColors.Branch(Math.Max(0, branch)) : summary ? StorageMapColors.Summary : StorageAnalysisLogic.KindColor(LeadKind(node));
            string ink = Hex(StorageMapColors.Ink(fill, light));
            Words(Cut(name, 13, rect.Width - 14), rect.X + 8, rect.Y + 18, null, ink);
            Words(Cut(StorageAnalysisLogic.FormatSize(node.Size), 12, rect.Width - 14), rect.X + 8, rect.Y + 33, "z", ink);
        }

        private static StorageKind LeadKind(StorageReportNode node)
        {
            while (node.IsDirectory && node.Children.Count > 0) node = node.Children[0];
            return node.IsDirectory ? StorageKind.Other : StorageAnalysisLogic.KindOf(node.Name);
        }

        private void Rectangle(Rect rect, string? look, StorageReportNode? says = null, string? fill = null)
        {
            _sb.Append("<rect ").Append(Box(rect));
            if (look != null) _sb.Append(" class='").Append(look).Append('\'');
            if (fill != null) _sb.Append(" fill='").Append(fill).Append('\'');
            if (says == null) { _sb.Append("/>"); return; }
            _sb.Append("><title>").Append(E(says.Path)).Append(" - ").Append(StorageAnalysisLogic.FormatSize(says.Size)).Append(" - ")
               .Append(_total > 0 ? (100.0 * says.Size / _total).ToString("0.0", CultureInfo.InvariantCulture) : "0").Append("%</title></rect>");
        }

        private void Words(string text, double x, double y, string? look, string? ink = null)
        {
            _sb.Append("<text x='").Append(N(x)).Append("' y='").Append(N(y)).Append('\'');
            if (look != null) _sb.Append(" class='").Append(look).Append('\'');
            if (ink != null) _sb.Append(" fill='").Append(ink).Append('\'');
            _sb.Append('>').Append(E(text)).Append("</text>");
        }

        private double Wide(string text, double size) => new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            _face, size, Brushes.Black, 1).WidthIncludingTrailingWhitespace;

        // SVG has no ellipsis of its own.
        private string Cut(string text, double size, double width)
        {
            if (Wide(text, size) <= width) return text;
            int fits = 0, over = text.Length;
            while (over - fits > 1)
            {
                int half = (fits + over) / 2;
                if (Wide(text[..half] + Ellipsis, size) <= width) fits = half; else over = half;
            }
            if (fits > 0 && char.IsHighSurrogate(text[fits - 1])) fits--;
            return text[..fits] + Ellipsis;
        }

        private static readonly string Ellipsis = ((char)0x2026).ToString();
        private static int Level(int level) => Math.Min(level, StorageMapColors.Levels - 1);
        private static string Box(Rect r) => "x='" + N(r.X) + "' y='" + N(r.Y) + "' width='" + N(r.Width) + "' height='" + N(r.Height) + "'";
        private static string N(double n) => n.ToString("0.##", CultureInfo.InvariantCulture);
        private static string E(string s) => System.Net.WebUtility.HtmlEncode(s);
        private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }
}
