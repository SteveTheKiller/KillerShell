using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;

namespace KillerShell.Services
{
    /// <summary>
    /// A Word or Excel file opened up: a zip of XML parts that point at each other. Names are compared without their namespace,
    /// because the strict flavor of the format uses other ones for the same elements.
    /// </summary>
    internal sealed class OfficePackage : IDisposable
    {
        internal sealed record Relation(string Id, string Kind, string Target);

        // The parts are compressed, so a small file can hold far more than anyone would look at here.
        private static readonly XmlReaderSettings Settings = new()
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 60_000_000,
            IgnoreComments = true, IgnoreProcessingInstructions = true,
        };

        private readonly FileStream _file;
        private readonly ZipArchive _zip;

        internal OfficePackage(string path)
        {
            _file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            try { _zip = new ZipArchive(_file, ZipArchiveMode.Read); }
            catch { _file.Dispose(); throw; }
        }

        public void Dispose() { _zip.Dispose(); _file.Dispose(); }

        /// <summary>The part everything else hangs off. Its name is whatever the program that wrote the file chose.</summary>
        internal string Main => Related("").FirstOrDefault(part => part.Kind == "officeDocument")?.Target ?? throw new InvalidDataException();

        internal Stream? Open(string name) => _zip.Entries.FirstOrDefault(entry => entry.FullName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Open();

        internal XmlReader? Stream(string? name) => name != null && Open(name) is { } part ? XmlReader.Create(part, Settings) : null;

        // A Word body is read a paragraph or table at a time, and each one is built whole, so one enormous paragraph
        // would land in memory before the preview's own limits could stop it. A preview shows the first 400,000
        // characters of text, which ordinary markup carries in well under this.
        private static readonly XmlReaderSettings BodySettings = new()
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 16_000_000,
            IgnoreComments = true, IgnoreProcessingInstructions = true,
        };

        /// <summary>The main part, read under the tighter limit a paragraph-at-a-time read needs.</summary>
        internal XmlReader? Body(string name) => Open(name) is { } part ? XmlReader.Create(part, BodySettings) : null;

        internal XElement? Xml(string? name)
        {
            using var reader = Stream(name);
            if (reader == null) return null;
            reader.MoveToContent();
            return OfficeXml.Element(reader);
        }

        internal List<Relation> Related(string part)
        {
            int slash = part.LastIndexOf('/');
            string folder = part.Substring(0, slash + 1);
            return [.. (Xml(folder + "_rels/" + part.Substring(slash + 1) + ".rels")?.Elements() ?? [])
                .Where(each => each.Is("Relationship") && each.Value("TargetMode") != "External")
                .Select(each => new Relation(each.Value("Id") ?? "", (each.Value("Type") ?? "").Split('/').Last(), Full(folder, each.Value("Target") ?? "")))];
        }

        private static string Full(string folder, string target)
            => Uri.UnescapeDataString(new Uri(new Uri("http://part/" + folder), target).AbsolutePath).TrimStart('/');
    }

    internal static class OfficeXml
    {
        /// <summary>Deeper than Word and Excel write: Word's tables in tables stay under 200 levels.</summary>
        private const int MostLevels = 256;

        /// <summary>
        /// The element the reader is on with all it holds, and the reader moves past it. Null when it is nested too deep, because
        /// the previews read it with methods that call themselves for each level.
        /// </summary>
        internal static XElement? Element(XmlReader reader)
        {
            int top = reader.Depth;
            XElement? root = null, at = null;
            do
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        if (reader.Depth - top > MostLevels)
                        {
                            while (reader.Depth > top) reader.Read();
                            reader.Read();
                            return null;
                        }
                        var element = new XElement(XName.Get(reader.LocalName, reader.NamespaceURI));
                        bool empty = reader.IsEmptyElement;
                        while (reader.MoveToNextAttribute())
                            if (reader.NamespaceURI != XNamespace.Xmlns.NamespaceName) element.Add(new XAttribute(XName.Get(reader.LocalName, reader.NamespaceURI), reader.Value));
                        reader.MoveToElement();
                        at?.Add(element);
                        root ??= element;
                        if (!empty) at = element;
                        break;
                    case XmlNodeType.EndElement:
                        at = at!.Parent;
                        break;
                    case XmlNodeType.Text: case XmlNodeType.CDATA: case XmlNodeType.Whitespace: case XmlNodeType.SignificantWhitespace:
                        at!.Add(new XText(reader.Value));
                        break;
                }
            }
            while (reader.Read() && at != null);
            return root;
        }

        internal static bool Is(this XElement element, string name) => element.Name.LocalName == name;
        internal static XElement? Child(this XElement? element, string name) => element?.Elements().FirstOrDefault(child => child.Name.LocalName == name);
        internal static IEnumerable<XElement> Children(this XElement? element, string name) => (element?.Elements() ?? []).Where(child => child.Name.LocalName == name);
        internal static string? Value(this XElement? element, string name) => element?.Attributes().FirstOrDefault(each => each.Name.LocalName == name)?.Value;
        internal static int Number(this XElement? element, string name, int otherwise)
            => int.TryParse(element.Value(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : otherwise;

        /// <summary>A switch such as w:b is on by being there, unless it says otherwise.</summary>
        internal static bool IsOn(this XElement? properties, string name)
            => properties.Child(name) is { } found && (found.Value("val") ?? "1") is not ("0" or "false" or "off" or "none");
    }

    /// <summary>A Word document's text with its headings, lists, emphasis, tables and pictures, and none of its page layout.</summary>
    internal sealed class WordText
    {
        private const int MostPictures = 20, PictureSide = 800;
        private const long MostPictureBytes = 30 << 20;

        private sealed record Style(string? BasedOn, int? Heading, int? List, int Level);
        private sealed record ListLevel(string Format, string Shape, int Start);

        private readonly OfficePackage _package;
        private readonly Dictionary<string, Style> _styles = [];
        private readonly Dictionary<int, (int Kind, Dictionary<int, ListLevel> Levels)> _lists = [];
        private readonly Dictionary<int, int[]> _counts = [];
        private readonly Dictionary<string, string> _pictures = [];
        private readonly List<PreviewBlock> _blocks = [];
        private int _characters, _pictureCount;

        private bool Full => _blocks.Count >= PreviewDocument.MostBlocks || _characters >= PreviewDocument.MostCharacters;

        private WordText(OfficePackage package) => _package = package;

        internal static PreviewDocument? Read(string path)
        {
            using var package = new OfficePackage(path);
            return new WordText(package).Read();
        }

        private PreviewDocument? Read()
        {
            string main = _package.Main;
            var related = _package.Related(main);
            foreach (var picture in related.Where(part => part.Kind == "image")) _pictures[picture.Id] = picture.Target;
            ReadStyles(_package.Xml(related.FirstOrDefault(part => part.Kind == "styles")?.Target));
            ReadLists(_package.Xml(related.FirstOrDefault(part => part.Kind == "numbering")?.Target));

            bool partial = false;
            using var reader = _package.Body(main) ?? throw new InvalidDataException();
            try
            {
                // One paragraph or table at a time, so a book doesn't have to fit in memory.
                while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "body")) { }
                reader.Read();
                while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "body"))
                {
                    if (reader.NodeType != XmlNodeType.Element) { reader.Read(); continue; }
                    if (Full) { partial = reader.LocalName != "sectPr"; break; }
                    if (OfficeXml.Element(reader) is { } part) Add(part);
                    else partial = true;
                }
            }
            catch (XmlException) when (_blocks.Count > 0) { partial = true; }   // too long, or damaged further on
            return _blocks.Count == 0 ? null : new PreviewDocument { Kind = PreviewKind.Text, Blocks = _blocks, Partial = partial };
        }

        private void Add(XElement part)
        {
            if (Full) return;
            switch (part.Name.LocalName)
            {
                case "p": AddParagraph(part); break;
                case "tbl":
                    foreach (var row in Rows(part))
                    {
                        if (Full) break;
                        string[] cells = [.. Inside(row, "tc").Select(CellText)];
                        _characters += cells.Sum(cell => cell.Length);
                        if (cells.Length > 0) _blocks.Add(new PreviewBlock { Cells = cells, RightToLeft = part.Child("tblPr").IsOn("bidiVisual") });
                    }
                    break;
                case "sdt": case "sdtContent": case "ins": case "customXml": case "moveTo": case "txbxContent":
                    foreach (var inner in part.Elements()) Add(inner);
                    break;
            }
        }

        private static IEnumerable<XElement> Rows(XElement table) => Inside(table, "tr");

        /// <summary>The children with this name, looking through the wrappers Word puts around them.</summary>
        private static IEnumerable<XElement> Inside(XElement part, string name)
            => part.Elements().SelectMany(child => child.Is(name) ? [child]
                : child.Name.LocalName is "sdt" or "sdtContent" or "ins" or "customXml" ? Inside(child, name) : []);

        private string CellText(XElement cell)
        {
            var lines = new List<string>();
            foreach (var paragraph in cell.Descendants().Where(each => each.Is("p")))
            {
                var runs = new List<PreviewRun>();
                Walk(paragraph, runs, [], []);
                lines.Add(string.Concat(runs.Select(run => run.Text)));
            }
            return string.Join("\n", lines).Trim();
        }

        private void AddParagraph(XElement paragraph)
        {
            var properties = paragraph.Child("pPr");
            var (heading, list, level) = StyleOf(properties.Child("pStyle").Value("val"));
            if (properties.Child("outlineLvl") is { } outline) heading = outline.Number("val", 9) + 1;
            if (properties.Child("numPr") is { } numbering)
                (list, level) = (numbering.Child("numId") is { } id ? id.Number("val", 0) : list, numbering.Child("ilvl").Number("val", level));

            var runs = new List<PreviewRun>();
            var pictures = new List<string>();
            var boxes = new List<XElement>();
            Walk(paragraph, runs, pictures, boxes);
            string marker = list > 0 ? Marker(list, level) : "";
            if (runs.Count > 0)
            {
                _characters += runs.Sum(run => run.Text.Length);
                _blocks.Add(new PreviewBlock
                {
                    Runs = runs, Heading = heading is >= 1 and <= 6 ? heading : 0, Marker = marker, Indent = marker.Length > 0 ? Math.Max(0, Math.Min(level, 8)) : 0,
                    RightToLeft = properties.IsOn("bidi"),
                });
            }
            foreach (string picture in pictures)
            {
                if (Full) break;   // the pipe refuses a document over the block limit
                AddPicture(picture);
            }
            foreach (var box in boxes) Add(box);
        }

        /// <summary>Collects what a paragraph says, leaving out text that was deleted or hidden and the second copy kept for older programs.</summary>
        private static void Walk(XElement part, List<PreviewRun> runs, List<string> pictures, List<XElement> boxes)
        {
            foreach (var child in part.Elements())
                switch (child.Name.LocalName)
                {
                    case "pPr": case "rPr": case "del": case "moveFrom": case "Fallback": case "instrText": break;
                    case "txbxContent": boxes.Add(child); break;
                    case "r":
                        if (!child.Child("rPr").IsOn("vanish")) Walk(child, runs, pictures, boxes);
                        break;
                    case "t": Say(child.Value); break;
                    case "tab": Say("    "); break;
                    case "br": case "cr": Say("\n"); break;
                    case "noBreakHyphen": Say("-"); break;
                    case "blip": if (child.Value("embed") is { } id) pictures.Add(id); break;
                    case "imagedata": if (child.Value("id") is { } old) pictures.Add(old); break;
                    default: Walk(child, runs, pictures, boxes); break;
                }

            void Say(string text)
            {
                if (text.Length == 0) return;
                var properties = part.Is("r") ? part.Child("rPr") : null;
                bool bold = properties.IsOn("b"), italic = properties.IsOn("i");
                if (runs.Count > 0 && runs[^1] is var last && last.Bold == bold && last.Italic == italic) runs[^1] = last with { Text = last.Text + text };
                else runs.Add(new PreviewRun(text, bold, italic));
            }
        }

        private void AddPicture(string id)
        {
            if (_pictureCount >= MostPictures || !_pictures.TryGetValue(id, out string? name)) return;
            try
            {
                using var part = _package.Open(name);
                if (part == null) return;
                using var held = new MemoryStream();
                byte[] buffer = new byte[81920];
                int read;
                while ((read = part.Read(buffer, 0, buffer.Length)) > 0)
                {
                    held.Write(buffer, 0, read);
                    if (held.Length > MostPictureBytes) return;
                }
                held.Position = 0;
                var frame = BitmapFrame.Create(held, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                double scale = Math.Min(1, (double)PictureSide / Math.Max(frame.PixelWidth, frame.PixelHeight));
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(scale < 1 ? new TransformedBitmap(frame, new ScaleTransform(scale, scale)) : frame));
                using var small = new MemoryStream();
                encoder.Save(small);
                _blocks.Add(new PreviewBlock { Picture = small.ToArray() });
                _pictureCount++;
            }
            catch (Exception) { }   // a drawing Windows has no decoder for is left out, and the text around it stays
        }

        private void ReadStyles(XElement? styles)
        {
            foreach (var style in styles.Children("style"))
            {
                var properties = style.Child("pPr");
                string name = style.Child("name").Value("val") ?? "";
                int? heading = properties.Child("outlineLvl") is { } outline ? outline.Number("val", 9) + 1 : name.Equals("Title", StringComparison.OrdinalIgnoreCase) ? 1 : null;
                var numbering = properties.Child("numPr");
                _styles[style.Value("styleId") ?? ""] = new Style(style.Child("basedOn").Value("val"), heading,
                    numbering.Child("numId") is { } id ? id.Number("val", 0) : null, numbering.Child("ilvl").Number("val", 0));
            }
        }

        private (int Heading, int List, int Level) StyleOf(string? id)
        {
            int? heading = null, list = null;
            int level = 0;
            for (int depth = 0; depth < 12 && id != null && _styles.TryGetValue(id, out var style); depth++, id = style.BasedOn)
            {
                heading ??= style.Heading;
                if (list == null && style.List != null) (list, level) = (style.List, style.Level);
            }
            return (heading ?? 0, list ?? 0, level);
        }

        private void ReadLists(XElement? numbering)
        {
            var kinds = new Dictionary<int, Dictionary<int, ListLevel>>();
            foreach (var kind in numbering.Children("abstractNum"))
                kinds[kind.Number("abstractNumId", -1)] = kind.Children("lvl").GroupBy(level => level.Number("ilvl", 0)).ToDictionary(group => group.Key, group =>
                    new ListLevel(group.First().Child("numFmt").Value("val") ?? "decimal", group.First().Child("lvlText").Value("val") ?? "", group.First().Child("start").Number("val", 1)));
            foreach (var list in numbering.Children("num"))
            {
                int kind = list.Child("abstractNumId").Number("val", -1);
                if (kinds.TryGetValue(kind, out var levels)) _lists[list.Number("numId", 0)] = (kind, levels);
            }
        }

        private string Marker(int list, int level)
        {
            if (!_lists.TryGetValue(list, out var found) || !found.Levels.TryGetValue(level, out var shape) || level is < 0 or > 8) return "•";
            if (!_counts.TryGetValue(found.Kind, out int[]? counts)) _counts[found.Kind] = counts = new int[9];
            counts[level]++;
            Array.Clear(counts, level + 1, 8 - level);
            if (shape.Format == "bullet") return "•";
            if (shape.Format == "none") return "";
            string marker = shape.Shape;
            for (int i = 0; i <= level; i++)
                if (found.Levels.TryGetValue(i, out var each)) marker = marker.Replace("%" + (i + 1), Numeral(each.Format, Math.Max(counts[i], 1) + each.Start - 1));
            return marker;
        }

        private static string Numeral(string format, int number)
        {
            switch (format)
            {
                case "lowerLetter" or "upperLetter" when number > 0:
                    string letters = new((char)('a' + (number - 1) % 26), Math.Min((number - 1) / 26 + 1, 5));
                    return format == "upperLetter" ? letters.ToUpperInvariant() : letters;
                case "lowerRoman" or "upperRoman" when number is > 0 and < 4000:
                    var roman = new StringBuilder();
                    foreach (var (value, text) in new[] { (1000, "m"), (900, "cm"), (500, "d"), (400, "cd"), (100, "c"), (90, "xc"), (50, "l"), (40, "xl"), (10, "x"), (9, "ix"), (5, "v"), (4, "iv"), (1, "i") })
                        for (; number >= value; number -= value) roman.Append(text);
                    return format == "upperRoman" ? roman.ToString().ToUpperInvariant() : roman.ToString();
                case "decimalZero": return number.ToString("00", CultureInfo.InvariantCulture);
                default: return number.ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    /// <summary>An Excel workbook's visible sheets, with the values the last save left in the cells.</summary>
    internal static class ExcelText
    {
        private const int LongestCell = 300;

        internal static PreviewDocument? Read(string path)
        {
            using var package = new OfficePackage(path);
            string main = package.Main;
            var related = package.Related(main);
            var workbook = package.Xml(main);
            if (workbook == null || !workbook.Is("workbook")) return null;
            bool since1904 = (workbook.Child("workbookPr").Value("date1904") ?? "0") is "1" or "true";
            var formats = Formats(package.Xml(related.FirstOrDefault(part => part.Kind == "styles")?.Target));

            var sheets = new List<(string Name, bool RightToLeft, List<List<Cell>> Rows)>();
            bool partial = false;
            int cells = 0;
            foreach (var sheet in workbook.Child("sheets").Children("sheet"))
            {
                if ((sheet.Value("state") ?? "visible") != "visible") continue;
                if (sheets.Count == PreviewDocument.MostSheets || cells >= PreviewDocument.MostCells) { partial = true; break; }
                string? target = related.FirstOrDefault(part => part.Id == sheet.Value("id") && part.Kind == "worksheet")?.Target;
                var rows = new List<List<Cell>>();
                bool rightToLeft = false;
                ReadSheet(package, target, rows, ref rightToLeft, ref cells, ref partial);
                sheets.Add((sheet.Value("name") ?? "", rightToLeft, rows));
            }
            if (sheets.Count == 0) return null;

            // The shared strings come last, so only the ones these cells use are kept.
            var wanted = new HashSet<int>(sheets.SelectMany(sheet => sheet.Rows).SelectMany(row => row).Where(cell => cell.Kind == "s").Select(cell => Index(cell.Value)));
            var strings = Strings(package, related.FirstOrDefault(part => part.Kind == "sharedStrings")?.Target, wanted);
            return new PreviewDocument
            {
                Kind = PreviewKind.Sheets, Partial = partial,
                Sheets = [.. sheets.Select(sheet => new PreviewSheet(sheet.Name, sheet.RightToLeft, [.. sheet.Rows.Select(row => row.Select(Show).ToArray())]))],
            };

            PreviewCell Show(Cell cell)
            {
                string text = cell.Kind switch
                {
                    "s" => strings.TryGetValue(Index(cell.Value), out string? shared) ? shared : "",
                    "b" => cell.Value == "1" ? "TRUE" : "FALSE",
                    "n" => cell.Value.Length == 0 ? "" : Number(cell.Value, cell.Style >= 0 && cell.Style < formats.Count ? formats[cell.Style] : "", since1904),
                    _ => cell.Value,
                };
                return new PreviewCell(text.Length > LongestCell ? text.Substring(0, LongestCell) : text, cell.Kind is "n" or "b" && text.Length > 0);
            }
        }

        private sealed record Cell(string Kind, string Value, int Style)
        {
            internal static readonly Cell Empty = new("", "", 0);
        }

        private static int Index(string value) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) ? index : -1;

        private static void ReadSheet(OfficePackage package, string? name, List<List<Cell>> rows, ref bool rightToLeft, ref int cells, ref bool partial)
        {
            using var reader = package.Stream(name);
            if (reader == null) return;
            try
            {
                reader.Read();
                while (!reader.EOF)
                {
                    if (reader.NodeType != XmlNodeType.Element) { reader.Read(); continue; }
                    if (reader.LocalName == "sheetView") rightToLeft = reader.GetAttribute("rightToLeft") is "1" or "true";
                    if (reader.LocalName != "row") { reader.Read(); continue; }

                    if (OfficeXml.Element(reader) is not { } row) { partial = true; continue; }
                    int at = row.Number("r", rows.Count + 1) - 1;
                    if (at < 0 || !row.Elements().Any(cell => cell.HasElements)) continue;   // no such row, or only formatting
                    if (at >= PreviewDocument.MostRows || cells >= PreviewDocument.MostCells) { partial = true; return; }
                    while (rows.Count <= at) rows.Add([]);
                    var line = rows[at];
                    foreach (var cell in row.Children("c"))
                    {
                        int column = Column(cell.Value("r")) ?? line.Count;
                        string kind = cell.Value("t") ?? "n";
                        string value = kind == "inlineStr" ? Text(cell.Child("is")) : cell.Child("v")?.Value ?? "";
                        if (value.Length == 0) continue;
                        if (column >= PreviewDocument.MostColumns) { partial = true; break; }
                        while (line.Count <= column) line.Add(Cell.Empty);
                        line[column] = new Cell(kind, value, cell.Number("s", 0));
                        cells++;
                    }
                }
            }
            catch (XmlException) when (rows.Count > 0) { partial = true; }
        }

        /// <summary>The column in a cell's name: 0 for A7, 27 for AB7.</summary>
        private static int? Column(string? name)
        {
            int column = 0;
            foreach (char letter in name ?? "")
            {
                if (letter is < 'A' or > 'Z') break;
                column = Math.Min(column * 26 + letter - 'A' + 1, 100000);
            }
            return column == 0 ? null : column - 1;
        }

        private static string Text(XElement? item)
            => string.Concat((item?.Elements() ?? []).Select(part => part.Is("t") ? part.Value : part.Is("r") ? part.Child("t")?.Value ?? "" : ""));

        private static Dictionary<int, string> Strings(OfficePackage package, string? name, HashSet<int> wanted)
        {
            var strings = new Dictionary<int, string>();
            using var reader = package.Stream(name);
            if (reader == null) return strings;
            int index = 0;
            reader.Read();
            while (!reader.EOF && strings.Count < wanted.Count)
            {
                if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "si") { reader.Read(); continue; }
                if (wanted.Contains(index++)) strings[index - 1] = Text(OfficeXml.Element(reader));
                else reader.Skip();
            }
            return strings;
        }

        /// <summary>The number format of each cell style.</summary>
        private static List<string> Formats(XElement? styles)
        {
            var own = new Dictionary<int, string>();
            foreach (var format in styles.Child("numFmts").Children("numFmt")) own[format.Number("numFmtId", -1)] = format.Value("formatCode") ?? "";
            return [.. styles.Child("cellXfs").Children("xf").Select(style => style.Number("numFmtId", 0))
                .Select(id => own.TryGetValue(id, out string? code) ? code : BuiltIn(id))];
        }

        private static string BuiltIn(int id) => id switch
        {
            1 => "0", 2 => "0.00", 3 or 37 or 38 => "#,##0", 4 or 39 or 40 => "#,##0.00", 9 => "0%", 10 => "0.00%", 11 => "0.00E+00",
            >= 14 and <= 17 => "d/m/y", >= 18 and <= 21 => "h:mm", 22 => "d/m/y h:mm", >= 45 and <= 47 => "h:mm", _ => "",
        };

        internal static string Number(string value, string format, bool since1904)
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) return value;
            format = Bare(format);
            bool day = format.IndexOfAny(['d', 'y', 'D', 'Y']) >= 0, time = format.IndexOfAny(['h', 's', 'H', 'S']) >= 0;
            if (format.IndexOf("General", StringComparison.OrdinalIgnoreCase) < 0 && (day || time || format.IndexOfAny(['m', 'M']) >= 0))
            {
                double days = number + (since1904 ? 1462 : 0);
                if (number < 0 || days > 2958465) return value;
                var date = DateTime.FromOADate(days);
                return date.ToString(!time ? "d" : day ? "g" : "t", CultureInfo.CurrentCulture);
            }
            int point = format.IndexOf('.');
            string places = point < 0 ? "" : new string([.. format.Skip(point + 1).TakeWhile(digit => digit is '0' or '#' or '?')]);
            if (format.Contains("%")) return (number * 100).ToString("N" + places.Length, CultureInfo.CurrentCulture) + "%";
            if (format.Contains("E+") || format.Contains("E-")) return number.ToString("0." + places + "E+00", CultureInfo.CurrentCulture);
            if (format.IndexOfAny(['0', '#']) >= 0) return number.ToString((format.Contains(",") ? "N" : "F") + places.Length, CultureInfo.CurrentCulture);
            return number.ToString("G11", CultureInfo.CurrentCulture);   // what a cell with no format shows
        }

        /// <summary>The format for a positive number, without its colors, currencies and quoted words, which could look like date letters.</summary>
        private static string Bare(string format)
        {
            var bare = new StringBuilder();
            for (int i = 0; i < format.Length; i++)
                switch (format[i])
                {
                    case ';': return bare.ToString();
                    case '\\' or '_' or '*': i++; break;
                    case '"': i = Past('"', i); break;
                    case '[': i = Past(']', i); break;
                    default: bare.Append(format[i]); break;
                }
            return bare.ToString();

            int Past(char end, int from) => format.IndexOf(end, from + 1) is >= 0 and var found ? found : format.Length;
        }
    }
}
