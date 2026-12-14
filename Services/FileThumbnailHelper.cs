using System;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerShell.Services
{
    /// <summary>The other end of <see cref="FileThumbnails"/> and <see cref="FileFacts"/>: this exe with no window, drawing
    /// or reading one file after another until the window that started it closes the pipe.</summary>
    internal static class FileThumbnailHelper
    {
        internal const string Argument = "--thumbnails";

        // A request is one number. Above zero is the size of a thumbnail, zero asks for a file's facts, and below zero is for
        // the preview: everything the document says, or one page of a PDF at a width.
        internal const int WholeDocument = int.MinValue;
        private const int WidthBits = 12;
        internal const int LargestPage = (1 << WidthBits) - 1;

        internal static int PageRequest(int page, int width) => -((page << WidthBits) | width);

        /// <summary>The exit code, or null for any other command line.</summary>
        internal static int? TryRun(string[] args)
        {
            if (args.Length != 3 || args[0] != Argument) return null;
            // A crash in here is expected now and then, and is nobody's news.
            const uint FailCriticalErrors = 1, NoCrashBox = 2;
            SetErrorMode(FailCriticalErrors | NoCrashBox);
            try
            {
                using var from = new BinaryReader(new AnonymousPipeClientStream(PipeDirection.In, args[1]));
                using var to = new BinaryWriter(new AnonymousPipeClientStream(PipeDirection.Out, args[2]));
                to.Write((byte)1);
                to.Flush();
                while (true)
                {
                    int px = from.ReadInt32();
                    string path = from.ReadString();
                    if (px == 0) FileFacts.Read(path).Write(to);   // not a picture: what its columns show
                    else if (px == WholeDocument) PreviewDocument.Write(PreviewDocument.Read(path), to);
                    else if ((px < 0 ? PdfPage(path, -px >> WidthBits, -px & LargestPage) : Draw(path, px)) is { } picture)
                    {
                        to.Write(picture.Width);
                        to.Write(picture.Height);
                        to.Write(picture.Pixels);
                    }
                    else to.Write(0);
                    to.Flush();
                }
            }
            catch (Exception error) when (error is IOException or ArgumentException) { return 0; }   // the window has gone
        }

        private static (int Width, int Height, byte[] Pixels)? Draw(string path, int px)
        {
            try
            {
                return FromWindows(path, px)
                    ?? (Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase) ? FirstPage(path, px) : null);
            }
            catch (Exception) { return null; }   // whatever a handler throws, this file has no picture
        }

        /// <summary>What Explorer would show, or null where Explorer would show the type's icon.</summary>
        private static (int, int, byte[])? FromWindows(string path, int px)
        {
            const int ThumbnailOnly = 8;
            var kind = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref kind, out var item) != 0) return null;
            IntPtr bitmap = IntPtr.Zero, screen = IntPtr.Zero;
            try
            {
                if (item.GetImage(new PixelSize { Width = px, Height = px }, ThumbnailOnly, out bitmap) != 0) return null;
                if (GetObject(bitmap, Marshal.SizeOf<BitmapFacts>(), out var facts) == 0) return null;
                int width = facts.Width, height = Math.Abs(facts.Height);
                // A negative height asks for the top row first, whichever way round the handler made it.
                var header = new BitmapHeader { Size = Marshal.SizeOf<BitmapHeader>(), Width = width, Height = -height, Planes = 1, Bits = 32 };
                byte[] pixels = new byte[width * height * 4];
                screen = GetDC(IntPtr.Zero);
                return GetDIBits(screen, bitmap, 0, height, pixels, ref header, 0) == height ? (width, height, pixels) : null;
            }
            finally
            {
                if (screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screen);
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                Marshal.ReleaseComObject(item);
            }
        }

        /// <summary>Windows 10 and 11 can draw a PDF but register nothing that does. The calls are found by name,
        /// because naming their types in code would need a package .NET Framework doesn't come with.</summary>
        private static (int, int, byte[])? FirstPage(string path, int px)
        {
            using var pdf = new WindowsPdf(path);
            if (pdf.Pages == 0) return null;
            var (width, height) = pdf.Size(0);
            return pdf.Draw(0, px, byWidth: width > height);   // one side is enough, because the other follows the shape of the page
        }

        /// <summary>The shape of each page, so the preview can lay them all out before any is drawn.</summary>
        internal static PreviewDocument? PdfPages(string path)
        {
            using var pdf = new WindowsPdf(path);
            if (pdf.Pages == 0) return null;
            return new PreviewDocument
            {
                Kind = PreviewKind.Pages, Partial = pdf.Pages > PreviewDocument.MostPages,
                Pages = [.. Enumerable.Range(0, Math.Min(pdf.Pages, PreviewDocument.MostPages)).Select(page => pdf.Size(page)).Select(size => size.Height / size.Width)],
            };
        }

        internal static (int Width, int Height, byte[] Pixels)? PdfPage(string path, int page, int px)
        {
            try
            {
                using var pdf = new WindowsPdf(path);
                if (page >= pdf.Pages) return null;
                var (width, height) = pdf.Size(page);
                return px * height / width <= LargestPage ? pdf.Draw(page, px, byWidth: true) : pdf.Draw(page, LargestPage, byWidth: false);
            }
            catch (Exception) { return null; }
        }

        /// <summary>An open PDF.</summary>
        private sealed class WindowsPdf : IDisposable
        {
            const string Library = "System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089";
            const string From = "Windows.Data.Pdf.{0}, Windows.Data.Pdf, ContentType=WindowsRuntime";

            private static readonly Assembly Runtime = Assembly.Load(Library);
            private static readonly MethodInfo AsWindowsStream = Runtime.GetType("System.IO.WindowsRuntimeStreamExtensions", true)!.GetMethod("AsRandomAccessStream", [typeof(Stream)])!;
            private static readonly MethodInfo[] AsTask = [.. Runtime.GetType("System.WindowsRuntimeSystemExtensions", true)!.GetMethods()
                .Where(m => m.Name == "AsTask" && m.GetParameters().Length == 1)];
            private static readonly Type Documents = Type.GetType(string.Format(CultureInfo.InvariantCulture, From, "PdfDocument"), true)!;
            private static readonly Type Choices = Type.GetType(string.Format(CultureInfo.InvariantCulture, From, "PdfPageRenderOptions"), true)!;
            private static readonly MethodInfo GetPage = Documents.GetMethod("GetPage")!;

            private readonly FileStream _file;
            private readonly object _document;

            internal int Pages { get; }

            internal WindowsPdf(string path)
            {
                _file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                try
                {
                    var open = Documents.GetMethods().Single(m => m.Name == "LoadFromStreamAsync" && m.GetParameters().Length == 1);
                    var opening = (Task)AsTask.Single(m => m.IsGenericMethod && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1")
                        .MakeGenericMethod(Documents).Invoke(null, [open.Invoke(null, [AsWindowsStream.Invoke(null, [_file])])])!;
                    opening.Wait();
                    _document = opening.GetType().GetProperty("Result")!.GetValue(opening)!;
                    Pages = (int)Math.Min((uint)Documents.GetProperty("PageCount")!.GetValue(_document)!, int.MaxValue);
                }
                catch { _file.Dispose(); throw; }
            }

            public void Dispose() => _file.Dispose();

            internal (double Width, double Height) Size(int number)
            {
                object page = GetPage.Invoke(_document, [(uint)number])!;
                object size = GetPage.ReturnType.GetProperty("Size")!.GetValue(page)!;   // Windows' own Size, not WPF's
                double Side(string name) => Math.Max(1, (double)size.GetType().GetProperty(name)!.GetValue(size)!);
                var sides = (Side("Width"), Side("Height"));
                (page as IDisposable)?.Dispose();
                return sides;
            }

            internal (int, int, byte[]) Draw(int number, int px, bool byWidth)
            {
                object page = GetPage.Invoke(_document, [(uint)number])!;
                object choice = Activator.CreateInstance(Choices)!;
                Choices.GetProperty(byWidth ? "DestinationWidth" : "DestinationHeight")!.SetValue(choice, (uint)px);
                using var drawn = new MemoryStream();
                var draw = GetPage.ReturnType.GetMethods().Single(m => m.Name == "RenderToStreamAsync" && m.GetParameters().Length == 2);
                ((Task)AsTask.Single(m => !m.IsGenericMethod).Invoke(null, [draw.Invoke(page, [AsWindowsStream.Invoke(null, [drawn]), choice])])!).Wait();
                (page as IDisposable)?.Dispose();

                drawn.Position = 0;
                var picture = new FormatConvertedBitmap(BitmapFrame.Create(drawn, BitmapCreateOptions.None, BitmapCacheOption.OnLoad), PixelFormats.Pbgra32, null, 0);
                byte[] pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
                picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
                return (picture.PixelWidth, picture.PixelHeight, pixels);
            }
        }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(PixelSize size, int flags, out IntPtr bitmap);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PixelSize { public int Width, Height; }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapFacts { public int Type, Width, Height, Stride; public short Planes, Bits; public IntPtr Data; }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapHeader
        {
            public int Size, Width, Height;
            public short Planes, Bits;
            public int Compression, ImageBytes, XPerMeter, YPerMeter, ColorsUsed, ColorsThatMatter;
            public int Mask0, Mask1, Mask2;   // room for the color masks some bitmaps bring along
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid kind, out IShellItemImageFactory item);
        [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] private static extern int GetObject(IntPtr handle, int size, out BitmapFacts facts);
        [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr screen, IntPtr bitmap, int first, int rows, byte[] pixels, ref BitmapHeader header, uint usage);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr screen);
        [DllImport("kernel32.dll")] private static extern uint SetErrorMode(uint mode);
    }
}
