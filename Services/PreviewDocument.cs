using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media.Imaging;

namespace KillerShell.Services
{
    internal enum PreviewKind : byte { Pages = 1, Text, Lines, Sheets }

    internal sealed record PreviewRun(string Text, bool Bold, bool Italic);

    /// <summary>A paragraph, a line of a text file, a row of a table or a picture.</summary>
    internal sealed class PreviewBlock
    {
        internal List<PreviewRun> Runs { get; init; } = [];
        /// <summary>1 for the biggest heading, 0 for ordinary text.</summary>
        internal int Heading { get; init; }
        internal int Indent { get; init; }
        /// <summary>The number or bullet in front of a list item.</summary>
        internal string Marker { get; init; } = "";
        internal bool RightToLeft { get; init; }
        internal string[] Cells { get; init; } = [];
        internal byte[] Picture { get; init; } = [];
    }

    internal sealed record PreviewCell(string Text, bool IsNumber);

    internal sealed record PreviewSheet(string Name, bool RightToLeft, List<PreviewCell[]> Rows);

    /// <summary>
    /// A document as the details strip shows it, so a PDF, Word, Excel or text file can be read without opening it. The helper
    /// process reads the file (FileThumbnailHelper.cs) and sends this over, which is why it is plain text and small pictures.
    /// Only the beginning of a long one comes along.
    /// </summary>
    internal sealed class PreviewDocument
    {
        internal const int MostBlocks = 4000, MostPages = 500, MostSheets = 30, MostRows = 500, MostColumns = 50, MostCells = 60000;
        internal const int MostCharacters = 400000;
        private const int MostPictureBytes = 8 << 20;

        internal PreviewKind Kind { get; init; }
        /// <summary>There is more in the file than this.</summary>
        internal bool Partial { get; init; }
        /// <summary>Each page's height for a width of 1.</summary>
        internal List<double> Pages { get; init; } = [];
        internal List<PreviewBlock> Blocks { get; init; } = [];
        internal List<PreviewSheet> Sheets { get; init; } = [];

        /// <summary>Whether this file has such a preview. Reads nothing.</summary>
        internal static bool Wanted(string path)
            => CanRead(path) && !Shell.MainWindow.DemoMode && !DevicePath.Is(path) && FileThumbnails.MayAsk;

        internal static bool CanRead(string path) => Reader(path) != null;

        private static Func<string, PreviewDocument?>? Reader(string path)
        {
            string extension;
            try { extension = Path.GetExtension(path).ToLowerInvariant(); } catch (ArgumentException) { return null; }
            return extension switch
            {
                ".pdf" => FileThumbnailHelper.PdfPages,
                ".docx" or ".docm" or ".dotx" or ".dotm" => WordText.Read,
                ".xlsx" or ".xlsm" or ".xltx" or ".xltm" => ExcelText.Read,
                _ => Array.IndexOf(App.TextExtensions, extension) >= 0 || App.EditOnlyExtensions.Any(each => each.Ext == extension) ? PlainText : null,
            };
        }

        // ── In the helper process ────────────────────────────────

        internal static PreviewDocument? Read(string path)
        {
            try { return Reader(path)?.Invoke(path); }
            catch (Exception) { return null; }   // damaged, locked with a password, or not what its name says
        }

        private static PreviewDocument? PlainText(string path)
        {
            const int MostBytes = 512 << 10;
            byte[] bytes;
            bool partial;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bytes = new byte[(int)Math.Min(file.Length, MostBytes)];
                int got = 0, read;
                while (got < bytes.Length && (read = file.Read(bytes, got, bytes.Length - got)) > 0) got += read;
                if (got < bytes.Length) Array.Resize(ref bytes, got);
                partial = file.Length > got;
            }

            using var reader = new StreamReader(new MemoryStream(bytes), Guess(bytes), detectEncodingFromByteOrderMarks: true);
            return Lines(reader, partial);
        }

        /// <summary>Whether the file reads as plain lines of text.</summary>
        internal static bool IsPlainText(string path) => Reader(path) == PlainText;

        /// <summary>A text the program already holds, shown as a text file would be: --demo's invented files.</summary>
        internal static PreviewDocument? FromText(string text)
        {
            using var reader = new StringReader(text);
            return Lines(reader, false);
        }

        private static PreviewDocument? Lines(TextReader reader, bool partial)
        {
            var blocks = new List<PreviewBlock>();
            while (reader.ReadLine() is { } line)
            {
                if (line.IndexOf('\0') >= 0) return null;   // a program or a database with a text file's name
                if (blocks.Count == MostBlocks) { partial = true; break; }
                if (line.Length > 2000) { line = line.Substring(0, 2000); partial = true; }
                blocks.Add(new PreviewBlock { Runs = [new PreviewRun(line.Replace("\t", "    "), false, false)] });
            }
            return blocks.Count == 0 ? null : new PreviewDocument { Kind = PreviewKind.Lines, Blocks = blocks, Partial = partial };
        }

        /// <summary>UTF-8 when it reads as that, and otherwise what older Windows programs wrote.</summary>
        private static Encoding Guess(byte[] bytes)
        {
            // The last character may have been cut in half where the reading stopped, so a decoder that can wait for the rest decides.
            try { new UTF8Encoding(false, true).GetDecoder().GetCharCount(bytes, 0, bytes.Length, flush: false); return new UTF8Encoding(false); }
            catch (DecoderFallbackException) { return Editing.EditorControl.Ansi; }
        }

        // ── Between the two ──────────────────────────────────────

        internal static void Write(PreviewDocument? document, BinaryWriter to)
        {
            to.Write((byte)(document?.Kind ?? 0));
            if (document == null) return;
            to.Write(document.Partial);
            to.Write(document.Pages.Count);
            foreach (double shape in document.Pages) to.Write(shape);
            to.Write(document.Blocks.Count);
            foreach (var block in document.Blocks)
            {
                to.Write((byte)block.Heading);
                to.Write((byte)block.Indent);
                to.Write(block.Marker);
                to.Write(block.RightToLeft);
                to.Write(block.Runs.Count);
                foreach (var run in block.Runs) { to.Write(run.Text); to.Write(run.Bold); to.Write(run.Italic); }
                to.Write(block.Cells.Length);
                foreach (string cell in block.Cells) to.Write(cell);
                to.Write(block.Picture.Length);
                to.Write(block.Picture);
            }
            to.Write(document.Sheets.Count);
            foreach (var sheet in document.Sheets)
            {
                to.Write(sheet.Name);
                to.Write(sheet.RightToLeft);
                to.Write(sheet.Rows.Count);
                foreach (var row in sheet.Rows)
                {
                    to.Write(row.Length);
                    foreach (var cell in row) { to.Write(cell.Text); to.Write(cell.IsNumber); }
                }
            }
        }

        internal static bool TryRead(BinaryReader from, out PreviewDocument? document)
        {
            document = null;
            byte kind = from.ReadByte();
            if (kind == 0) return true;
            try
            {
                if (kind > (byte)PreviewKind.Sheets) return false;
                bool partial = from.ReadBoolean();
                document = new PreviewDocument
                {
                    Kind = (PreviewKind)kind,
                    Partial = partial,
                    Pages = List(MostPages, () => from.ReadDouble() is > 0 and < 1000 and var shape ? shape : throw new InvalidDataException()),
                    Blocks = List(MostBlocks, () => new PreviewBlock
                    {
                        Heading = from.ReadByte(), Indent = from.ReadByte(), Marker = from.ReadString(), RightToLeft = from.ReadBoolean(),
                        Runs = List(MostCharacters, () => new PreviewRun(from.ReadString(), from.ReadBoolean(), from.ReadBoolean())),
                        Cells = [.. List(MostCharacters, from.ReadString)],
                        Picture = from.ReadBytes(Count(MostPictureBytes)),
                    }),
                    Sheets = List(MostSheets, () => new PreviewSheet(from.ReadString(), from.ReadBoolean(),
                        List(MostRows, () => List(MostColumns, () => new PreviewCell(from.ReadString(), from.ReadBoolean())).ToArray()))),
                };
                return true;
            }
            catch (InvalidDataException) { document = null; return false; }

            int Count(int most) => from.ReadInt32() is >= 0 and var count && count <= most ? count : throw new InvalidDataException();

            List<T> List<T>(int most, Func<T> read)
            {
                int count = Count(most);
                var list = new List<T>(Math.Min(count, 1024));
                for (int i = 0; i < count; i++) list.Add(read());
                return list;
            }
        }
    }

    /// <summary>The documents being read for the details strip, and the last few that were.</summary>
    internal sealed class PreviewDocuments(Func<string, ProcessStartInfo>? start = null)
        : HelperQueue<PreviewDocument>(start, TimeSpan.FromSeconds(12), remembered: 12)
    {
        internal static PreviewDocuments Shared { get; set; } = new();

        internal HelperTicket<PreviewDocument> Load(string path, Action<PreviewDocument?> done) => Load(path, FileThumbnailHelper.WholeDocument, done);

        private protected override bool TryRead(BinaryReader from, out PreviewDocument? answer) => PreviewDocument.TryRead(from, out answer);
    }

    /// <summary>Pages of a PDF, each drawn when it scrolls into view. Big pictures, so only a few are kept.</summary>
    internal sealed class PreviewPages(Func<string, ProcessStartInfo>? start = null)
        : HelperQueue<BitmapSource>(start, TimeSpan.FromSeconds(12), remembered: 10)
    {
        internal static PreviewPages Shared { get; set; } = new();

        internal HelperTicket<BitmapSource> Load(string path, int page, int width, Action<BitmapSource?> done)
            => Load(path, FileThumbnailHelper.PageRequest(page, width), done);

        private protected override bool TryRead(BinaryReader from, out BitmapSource? answer) => FileThumbnails.TryRead(from, FileThumbnailHelper.LargestPage, out answer);
    }
}
