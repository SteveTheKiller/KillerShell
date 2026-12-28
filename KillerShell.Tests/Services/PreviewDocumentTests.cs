using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    /// <summary>What the preview pane reads out of real files, and the trip through the pipe back to the window.</summary>
    public sealed class PreviewDocumentTests : IDisposable
    {
        private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ks-preview-" + Guid.NewGuid().ToString("N"))).FullName;

        public void Dispose() => Directory.Delete(_root, true);

        [Fact]
        public void AWordDocumentKeepsItsHeadingsListsTablesAndEmphasis()
        {
            var document = Read(Samples.Word(At("Letter.docx")))!;

            Assert.Equal(PreviewKind.Text, document.Kind);
            Assert.False(document.Partial);
            Assert.Equal(["Trip to the coast", "Bring a coat and boots.", "First", "Second", "Nested", "Third", "A bullet", "שלום", "In a box"],
                document.Blocks.Where(block => block.Runs.Count > 0).Select(Text));
            Assert.Equal(1, document.Blocks[0].Heading);
            Assert.Equal([("Bring a ", false, false), ("coat", true, false), (" and ", false, false), ("boots", false, true), (".", false, false)],
                document.Blocks[1].Runs.Select(run => (run.Text, run.Bold, run.Italic)));
            Assert.Equal(["1.", "2.", "a)", "3.", "•"], document.Blocks.Where(block => block.Marker.Length > 0).Select(block => block.Marker));
            Assert.Equal(1, Find(document, "Nested").Indent);
            Assert.True(Find(document, "שלום").RightToLeft);
            Assert.Equal(new[] { "Day", "Place" }, document.Blocks.First(block => block.Cells.Length > 0).Cells);
            Assert.Equal(2, document.Blocks.Count(block => block.Cells.Length > 0));
        }

        [Fact]
        public void APictureInAWordDocumentComesAlongScaledDown()
        {
            var picture = Assert.Single(Read(Samples.Word(At("Letter.docx")))!.Blocks, block => block.Picture.Length > 0).Picture;

            var frame = BitmapFrame.Create(new MemoryStream(picture), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Assert.Equal((800, 400), (frame.PixelWidth, frame.PixelHeight));
        }

        [Fact]
        public void AWorkbookShowsItsCellsTheWayTheyLookInExcel()
        {
            var culture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            try
            {
                var document = Read(Samples.Excel(At("Budget.xlsx")))!;

                Assert.Equal(PreviewKind.Sheets, document.Kind);
                Assert.Equal(["Costs", "Notes"], document.Sheets.Select(sheet => sheet.Name));   // the hidden one stays hidden
                Assert.Equal(new[]
                {
                    "Item|Cost|Share|Due",
                    "Rent|1,250.50|25%|3/1/2026",
                    "",
                    "Total||TRUE|0.1",
                }, document.Sheets[0].Rows.Select(row => string.Join("|", row.Select(cell => cell.Text))));
                Assert.Equal([false, true, true, true], document.Sheets[0].Rows[1].Select(cell => cell.IsNumber));
                Assert.Equal("typed in place", document.Sheets[1].Rows[0][0].Text);
            }
            finally { CultureInfo.CurrentCulture = culture; }
        }

        [Fact]
        public void APdfSaysHowBigEachPageIsAndDrawsTheOneAskedFor()
        {
            string path = Samples.Pdf(At("Paper.pdf"), (200, 300, "1 0 0"), (400, 200, "0 0 1"));

            var document = Read(path)!;
            Assert.Equal(PreviewKind.Pages, document.Kind);
            Assert.Equal([1.5, 0.5], document.Pages.Select(shape => Math.Round(shape, 2)));

            var page = FileThumbnailHelper.PdfPage(path, 1, 600)!.Value;
            Assert.Equal((600, 300), (page.Width, page.Height));
            int middle = (150 * 600 + 300) * 4;
            Assert.Equal((255, 0, 0), (page.Pixels[middle], page.Pixels[middle + 1], page.Pixels[middle + 2]));
            Assert.Null(FileThumbnailHelper.PdfPage(path, 2, 600));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void ATextFileIsReadInWhateverEncodingItHas(int which)
        {
            var encoding = new Encoding[] { new UTF8Encoding(false), new UTF8Encoding(true), Encoding.Unicode, Encoding.GetEncoding(1252) }[which];
            File.WriteAllText(At("notes.txt"), "naïve café\r\n\tindented\n\nlast", encoding);

            var document = Read(At("notes.txt"))!;

            Assert.Equal(PreviewKind.Lines, document.Kind);
            Assert.Equal(["naïve café", "    indented", "", "last"], document.Blocks.Select(Text));
        }

        [Fact]
        public void ALongFileShowsItsBeginningAndSaysSo()
        {
            File.WriteAllLines(At("long.log"), Enumerable.Range(0, 100000).Select(i => "line " + i));

            var document = Read(At("long.log"))!;

            Assert.True(document.Partial);
            Assert.InRange(document.Blocks.Count, 1000, PreviewDocument.MostBlocks);
            Assert.Equal("line 0", Text(document.Blocks[0]));
        }

        [Fact]
        public void AFileThatIsNotWhatItsNameSaysHasNoPreview()
        {
            File.WriteAllText(At("fake.docx"), "not a zip");
            File.WriteAllText(At("fake.pdf"), "not a pdf");
            File.WriteAllBytes(At("program.txt"), [77, 90, 0, 0, 1, 2, 0, 3]);
            using (var zip = ZipFile.Open(At("other.xlsx"), ZipArchiveMode.Create)) zip.CreateEntry("readme.txt");

            foreach (string name in new[] { "fake.docx", "fake.pdf", "program.txt", "other.xlsx" }) Assert.Null(Read(At(name)));
        }

        [Fact]
        public void ReadingAFileDoesNotHoldOnToIt()
        {
            string[] files = [Samples.Word(At("a.docx")), Samples.Excel(At("b.xlsx")), Samples.Pdf(At("c.pdf"), (200, 300, "1 0 0"))];
            foreach (string file in files)
            {
                Assert.NotNull(Read(file));
                File.Delete(file);
            }
        }

        [Fact]
        public void EverythingSurvivesTheTripThroughThePipe()
        {
            foreach (string path in new[] { Samples.Word(At("a.docx")), Samples.Excel(At("b.xlsx")), Samples.Pdf(At("c.pdf"), (200, 300, "1 0 0")) })
            {
                var document = Read(path)!;
                byte[] sent = Sent(document);
                Assert.True(PreviewDocument.TryRead(new BinaryReader(new MemoryStream(sent)), out var back));
                Assert.Equal(document.Kind, back!.Kind);
                Assert.Equal(sent, Sent(back));
            }
            Assert.True(PreviewDocument.TryRead(new BinaryReader(new MemoryStream(Sent(null))), out var none));
            Assert.Null(none);
            // Nonsense on the pipe ends the helper, and never becomes a huge list here.
            Assert.False(PreviewDocument.TryRead(new BinaryReader(new MemoryStream([1, 0, 255, 255, 255, 127, 0, 0, 0, 0])), out _));
        }

        [Theory]
        [InlineData("a.PDF", true)]
        [InlineData("a.docx", true)]
        [InlineData("a.xlsm", true)]
        [InlineData("a.txt", true)]
        [InlineData("a.doc", false)]
        [InlineData("a.exe", false)]
        [InlineData("noextension", false)]
        public void OnlyFilesItCanReadAreAskedAbout(string name, bool readable) => Assert.Equal(readable, PreviewDocument.CanRead(name));

        private string At(string name) => Path.Combine(_root, name);

        [Fact]
        public void AParagraphWithAPictureAtTheBlockLimitStillMakesItThroughThePipe()
        {
            string body = string.Concat(Enumerable.Range(1, PreviewDocument.MostBlocks - 1).Select(i => $"<w:p><w:r><w:t>Line {i}</w:t></w:r></w:p>"))
                + "<w:p><w:r><w:t>Last words</w:t></w:r><w:r><w:drawing><a:blip r:embed=\"r3\"/></w:drawing></w:r></w:p>";
            var document = Read(Samples.BareWord(At("Long.docx"), body))!;
            Assert.True(document.Blocks.Count <= PreviewDocument.MostBlocks);
            Assert.True(PreviewDocument.TryRead(new BinaryReader(new MemoryStream(Sent(document))), out var back));
            Assert.NotNull(back);
        }

        [Fact]
        public void OneEnormousParagraphIsCutShortInsteadOfLoadedWhole()
        {
            string body = "<w:p><w:r><w:t>First words</w:t></w:r></w:p><w:p><w:r><w:t>" + new string('a', 20_000_000) + "</w:t></w:r></w:p>";
            var document = Read(Samples.BareWord(At("Huge.docx"), body))!;
            Assert.True(document.Partial);
            Assert.Equal("First words", Text(Assert.Single(document.Blocks)));
        }

        [Theory]
        [InlineData("<w:p>", "<w:hyperlink>", "</w:hyperlink>", "</w:p>", 1000)]
        [InlineData("<w:sdt>", "<w:sdtContent>", "</w:sdtContent>", "</w:sdt>", 1000)]
        [InlineData("<w:tbl>", "<w:sdt>", "</w:sdt>", "</w:tbl>", 1000)]
        [InlineData("<w:p>", "<w:hyperlink>", "</w:hyperlink>", "</w:p>", 200000)]
        public void APartNestedDeeperThanWordWritesIsLeftOut(string open, string level, string close, string end, int levels)
        {
            string deep = open + string.Concat(Enumerable.Repeat(level, levels))
                + "<w:tr><w:tc><w:p><w:r><w:t>Deep</w:t></w:r></w:p></w:tc></w:tr><w:p><w:r><w:t>Deep</w:t></w:r></w:p>"
                + string.Concat(Enumerable.Repeat(close, levels)) + end;
            var document = Read(Samples.BareWord(At("Deep.docx"), "<w:p><w:r><w:t>Before</w:t></w:r></w:p>" + deep + "<w:p><w:r><w:t>After</w:t></w:r></w:p>"))!;
            Assert.True(document.Partial);
            Assert.Equal(["Before", "After"], document.Blocks.Select(Text));
        }

        [Fact]
        public void TablesInTablesAreRead()
        {
            string body = string.Concat(Enumerable.Repeat("<w:tbl><w:tr><w:tc>", 60)) + "<w:p><w:r><w:t>Innermost</w:t></w:r></w:p>" + string.Concat(Enumerable.Repeat("</w:tc></w:tr></w:tbl>", 60));
            var document = Read(Samples.BareWord(At("Tables.docx"), body))!;
            Assert.False(document.Partial);
            Assert.Equal("Innermost", Assert.Single(Assert.Single(document.Blocks).Cells!));
        }

        [Fact]
        public void AListItemWithANegativeLevelStaysAtTheMargin()
        {
            var document = Read(Samples.BareWord(At("Odd.docx"), "<w:p><w:pPr><w:numPr><w:ilvl w:val=\"-1\"/><w:numId w:val=\"2\"/></w:numPr></w:pPr><w:r><w:t>Odd</w:t></w:r></w:p>"))!;
            Assert.InRange(Find(document, "Odd").Indent, 0, 8);
        }

        [Fact]
        public void ARowNumberedZeroDoesNotCostTheWholeWorkbook()
        {
            var document = Read(Samples.BareExcel(At("Odd.xlsx"), "<row r=\"0\"><c t=\"inlineStr\"><is><t>zero</t></is></c></row><row r=\"1\"><c t=\"inlineStr\"><is><t>one</t></is></c></row>"));
            Assert.NotNull(document);
        }

        [Fact]
        public void ADateNearTheEndOfThe1904CalendarIsShownAsANumber()
            => Assert.Equal("2958000", ExcelText.Number("2958000", "yyyy-mm-dd", since1904: true));

        private static PreviewDocument? Read(string path) => PreviewDocument.Read(path);

        private static string Text(PreviewBlock block) => string.Concat(block.Runs.Select(run => run.Text));

        private static PreviewBlock Find(PreviewDocument document, string text) => document.Blocks.Single(block => Text(block) == text);

        private static byte[] Sent(PreviewDocument? document)
        {
            using var held = new MemoryStream();
            using var to = new BinaryWriter(held);
            PreviewDocument.Write(document, to);
            to.Flush();
            return held.ToArray();
        }
    }

    /// <summary>Small real documents, written by hand.</summary>
    internal static class Samples
    {
        private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

        internal static string Word(string path, int paragraphs = 0)
        {
            static string P(string text, string properties = "") => $"<w:p><w:pPr>{properties}</w:pPr><w:r><w:t>{text}</w:t></w:r></w:p>";
            static string Item(string text, int list, int level) => P(text, $"<w:numPr><w:ilvl w:val=\"{level}\"/><w:numId w:val=\"{list}\"/></w:numPr>");
            static string Row(params string[] cells) => "<w:tr>" + string.Concat(cells.Select(cell => $"<w:tc>{P(cell)}</w:tc>")) + "</w:tr>";
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            Related(zip, "_rels/.rels", ("r1", "officeDocument", "word/document2.xml"));   // the name isn't always document.xml
            Related(zip, "word/_rels/document2.xml.rels", ("r1", "styles", "styles.xml"), ("r2", "numbering", "/word/numbering.xml"), ("r3", "image", "media/photo.png"));
            Put(zip, "word/styles.xml", "<w:styles xmlns:w=\"w\"><w:style w:styleId=\"Base\"><w:pPr><w:outlineLvl w:val=\"0\"/></w:pPr></w:style><w:style w:styleId=\"Kop1\"><w:basedOn w:val=\"Base\"/></w:style></w:styles>");
            Put(zip, "word/numbering.xml", "<w:numbering xmlns:w=\"w\"><w:abstractNum w:abstractNumId=\"7\"><w:lvl w:ilvl=\"0\"><w:start w:val=\"1\"/><w:numFmt w:val=\"decimal\"/><w:lvlText w:val=\"%1.\"/></w:lvl>"
                + "<w:lvl w:ilvl=\"1\"><w:start w:val=\"1\"/><w:numFmt w:val=\"lowerLetter\"/><w:lvlText w:val=\"%2)\"/></w:lvl></w:abstractNum><w:abstractNum w:abstractNumId=\"8\"><w:lvl w:ilvl=\"0\"><w:numFmt w:val=\"bullet\"/></w:lvl></w:abstractNum>"
                + "<w:num w:numId=\"1\"><w:abstractNumId w:val=\"7\"/></w:num><w:num w:numId=\"2\"><w:abstractNumId w:val=\"8\"/></w:num></w:numbering>");
            Put(zip, "word/document2.xml", "<w:document xmlns:w=\"w\" xmlns:r=\"r\" xmlns:a=\"a\" xmlns:mc=\"mc\"><w:body>"
                + "<w:sdt><w:sdtContent>" + P("Trip to the coast", "<w:pStyle w:val=\"Kop1\"/>") + "</w:sdtContent></w:sdt>"
                + "<w:p><w:r><w:t>Bring a </w:t></w:r><w:r><w:rPr><w:b/></w:rPr><w:t>coat</w:t></w:r><w:del><w:r><w:delText>hat</w:delText></w:r></w:del><w:r><w:rPr><w:b w:val=\"0\"/></w:rPr><w:t> and </w:t></w:r>"
                + "<w:hyperlink><w:r><w:rPr><w:i/></w:rPr><w:t>boots</w:t></w:r></w:hyperlink><w:r><w:rPr><w:vanish/></w:rPr><w:t>secret</w:t></w:r><w:r><w:t>.</w:t></w:r></w:p>"
                + Item("First", 1, 0) + Item("Second", 1, 0) + Item("Nested", 1, 1) + Item("Third", 1, 0) + Item("A bullet", 2, 0) + P("שלום", "<w:bidi/>")
                + "<w:p><w:r><mc:AlternateContent><mc:Choice><w:drawing><w:txbxContent>" + P("In a box") + "</w:txbxContent></w:drawing></mc:Choice><mc:Fallback><w:t>twice</w:t></mc:Fallback></mc:AlternateContent></w:r></w:p>"
                + "<w:p><w:r><w:drawing><a:blip r:embed=\"r3\"/></w:drawing></w:r></w:p>"
                + "<w:tbl>" + Row("Day", "Place") + Row("Friday", "Harbor") + "</w:tbl>"
                + string.Concat(Enumerable.Range(1, paragraphs).Select(i => P($"Paragraph {i}. The road runs along the water for a while, and then it turns inland past the old mill.")))
                + "</w:body></w:document>");
            var photo = new PngBitmapEncoder();
            photo.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1600, 800, 96, 96, PixelFormats.Bgr32, null,
                Enumerable.Range(0, 1600 * 800).SelectMany(at => new byte[] { (byte)(at / 1600 / 4), 120, (byte)(at % 1600 / 8), 0 }).ToArray(), 6400)));
            using var held = new MemoryStream();
            photo.Save(held);
            using var entry = zip.CreateEntry("word/media/photo.png").Open();
            held.WriteTo(entry);
            return path;
        }

        internal static string Excel(string path, int rows = 0)
        {
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            Related(zip, "_rels/.rels", ("r1", "officeDocument", "/xl/workbook.xml"));
            Related(zip, "xl/_rels/workbook.xml.rels", ("r1", "worksheet", "worksheets/sheet1.xml"), ("r2", "worksheet", "worksheets/sheet2.xml"),
                ("r3", "worksheet", "worksheets/sheet3.xml"), ("r4", "sharedStrings", "sharedStrings.xml"), ("r5", "styles", "styles.xml"));
            Put(zip, "xl/workbook.xml", "<workbook xmlns=\"x\" xmlns:r=\"r\"><sheets><sheet name=\"Costs\" r:id=\"r1\"/><sheet name=\"Workings\" state=\"hidden\" r:id=\"r2\"/><sheet name=\"Notes\" r:id=\"r3\"/></sheets></workbook>");
            Put(zip, "xl/sharedStrings.xml", "<sst xmlns=\"x\"><si><t>Item</t></si><si><r><t>Co</t></r><r><t>st</t></r><rPh><t>no</t></rPh></si><si><t>Share</t></si><si><t>Due</t></si><si><t>Rent</t></si><si><t>Total</t></si></sst>");
            Put(zip, "xl/styles.xml", "<styleSheet xmlns=\"x\"><numFmts><numFmt numFmtId=\"164\" formatCode=\"#,##0.00&quot; days&quot;\"/></numFmts><cellStyleXfs><xf numFmtId=\"9\"/></cellStyleXfs>"
                + "<cellXfs><xf numFmtId=\"0\"/><xf numFmtId=\"164\"/><xf numFmtId=\"9\"/><xf numFmtId=\"14\"/></cellXfs></styleSheet>");
            Put(zip, "xl/worksheets/sheet1.xml", "<worksheet xmlns=\"x\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"s\"><v>1</v></c><c r=\"C1\" t=\"s\"><v>2</v></c><c r=\"D1\" t=\"s\"><v>3</v></c></row>"
                + "<row r=\"2\"><c r=\"A2\" t=\"s\"><v>4</v></c><c r=\"B2\" s=\"1\"><v>1250.5</v></c><c r=\"C2\" s=\"2\"><v>0.25</v></c><c r=\"D2\" s=\"3\"><v>46082</v></c></row>"
                + "<row r=\"4\"><c r=\"A4\" t=\"s\"><v>5</v></c><c r=\"C4\" t=\"b\"><v>1</v></c><c r=\"D4\"><v>0.10000000000000001</v></c></row>"
                + string.Concat(Enumerable.Range(5, rows).Select(i => $"<row r=\"{i}\"><c r=\"A{i}\" t=\"s\"><v>4</v></c><c r=\"B{i}\" s=\"1\"><v>{i * 37.25}</v></c><c r=\"C{i}\" s=\"2\"><v>0.5</v></c><c r=\"D{i}\" s=\"3\"><v>{46082 + i}</v></c></row>"))
                + "</sheetData></worksheet>");
            Put(zip, "xl/worksheets/sheet2.xml", "<worksheet xmlns=\"x\"><sheetData/></worksheet>");
            Put(zip, "xl/worksheets/sheet3.xml", "<worksheet xmlns=\"x\"><sheetData><row><c t=\"inlineStr\"><is><t>typed in place</t></is></c></row></sheetData></worksheet>");
            return path;
        }

        /// <summary>A Word document with just this body, the bullet list (numId 2) and the photo (r3).</summary>
        internal static string BareWord(string path, string body)
        {
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                Related(zip, "_rels/.rels", ("r1", "officeDocument", "word/document.xml"));
                Related(zip, "word/_rels/document.xml.rels", ("r2", "numbering", "numbering.xml"), ("r3", "image", "media/photo.png"));
                Put(zip, "word/numbering.xml", "<w:numbering xmlns:w=\"w\"><w:abstractNum w:abstractNumId=\"8\"><w:lvl w:ilvl=\"0\"><w:numFmt w:val=\"bullet\"/></w:lvl></w:abstractNum>"
                    + "<w:num w:numId=\"2\"><w:abstractNumId w:val=\"8\"/></w:num></w:numbering>");
                Put(zip, "word/document.xml", "<w:document xmlns:w=\"w\" xmlns:r=\"r\" xmlns:a=\"a\"><w:body>" + body + "</w:body></w:document>");
                var photo = new PngBitmapEncoder();
                photo.Frames.Add(BitmapFrame.Create(BitmapSource.Create(4, 4, 96, 96, PixelFormats.Bgr32, null, new byte[64], 16)));
                using var held = new MemoryStream();
                photo.Save(held);
                using var entry = zip.CreateEntry("word/media/photo.png").Open();
                held.WriteTo(entry);
            }
            return path;
        }

        /// <summary>A workbook with one sheet holding just these rows.</summary>
        internal static string BareExcel(string path, string rows)
        {
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            Related(zip, "_rels/.rels", ("r1", "officeDocument", "xl/workbook.xml"));
            Related(zip, "xl/_rels/workbook.xml.rels", ("r1", "worksheet", "worksheets/sheet1.xml"));
            Put(zip, "xl/workbook.xml", "<workbook xmlns=\"x\" xmlns:r=\"r\"><sheets><sheet name=\"One\" r:id=\"r1\"/></sheets></workbook>");
            Put(zip, "xl/worksheets/sheet1.xml", "<worksheet xmlns=\"x\"><sheetData>" + rows + "</sheetData></worksheet>");
            return path;
        }

        /// <summary>One page for each size, with a block of its color in the middle.</summary>
        internal static string Pdf(string path, params (int Width, int Height, string Color)[] pages)
        {
            var parts = new List<string> { "<</Type/Catalog/Pages 2 0 R>>", $"<</Type/Pages/Kids[{string.Join(" ", pages.Select((_, i) => 3 + i * 2 + " 0 R"))}]/Count {pages.Length}>>" };
            for (int i = 0; i < pages.Length; i++)
            {
                var (width, height, color) = pages[i];
                string ink = $"{color} rg {width / 10} {height / 10} {width * 8 / 10} {height * 8 / 10} re f";
                parts.Add($"<</Type/Page/Parent 2 0 R/MediaBox[0 0 {width} {height}]/Contents {4 + i * 2} 0 R>>");
                parts.Add($"<</Length {ink.Length}>>\nstream\n{ink}\nendstream");
            }
            var text = new StringBuilder("%PDF-1.4\n");
            var starts = new List<int>();
            for (int i = 0; i < parts.Count; i++)
            {
                starts.Add(text.Length);
                text.Append(i + 1).Append(" 0 obj").Append(parts[i]).Append("\nendobj\n");
            }
            int table = text.Length;
            text.Append($"xref\n0 {parts.Count + 1}\n0000000000 65535 f \n");
            foreach (int start in starts) text.Append(start.ToString("D10")).Append(" 00000 n \n");
            text.Append($"trailer<</Size {parts.Count + 1}/Root 1 0 R>>\nstartxref\n").Append(table).Append("\n%%EOF");
            File.WriteAllText(path, text.ToString(), Encoding.ASCII);
            return path;
        }

        private static void Related(ZipArchive zip, string name, params (string Id, string Kind, string Target)[] parts)
            => Put(zip, name, "<Relationships xmlns=\"p\">" + string.Concat(parts.Select(part => $"<Relationship Id=\"{part.Id}\" Type=\"{Office}/{part.Kind}\" Target=\"{part.Target}\"/>")) + "</Relationships>");

        private static void Put(ZipArchive zip, string name, string text)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            writer.Write("<?xml version=\"1.0\"?>" + text);
        }
    }
}
