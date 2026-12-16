using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Windows;
using KillerShell.Services;
using Xunit;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace KillerShell.Tests.Services;

/// <summary>Files another program drags over without a place on disk, from Explorer's own zip view and from a stand-in for Outlook.</summary>
public sealed class DroppedContentsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "KillerShell.Dropped." + Guid.NewGuid().ToString("N"));
    private string Into => Path.Combine(_root, "into");

    public DroppedContentsTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void AnIdListIsReadOnlyWhenItEndsInsideWhatWasSent()
    {
        // One item of four bytes, then the empty one that ends the list.
        Assert.True(DroppedContents.IdListFits([4, 0, 9, 9, 0, 0], 0));
        Assert.False(DroppedContents.IdListFits([4, 0, 9, 9], 0));            // no end
        Assert.False(DroppedContents.IdListFits([40, 0, 9, 9, 0, 0], 0));     // an item longer than what is left
        Assert.False(DroppedContents.IdListFits([1, 0, 0, 0], 0));            // a size that can't move on
        Assert.False(DroppedContents.IdListFits([0, 0], 5));
    }

    private string[] Files() => [.. Directory.GetFiles(Into, "*", SearchOption.AllDirectories).Select(path => path.Substring(Into.Length + 1)).OrderBy(name => name, StringComparer.Ordinal)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFolderFromExplorersZipViewComesWithEverythingInIt(bool downloaded) => OnShellThread(() =>
    {
        string zip = Path.Combine(_root, "Trip.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            foreach (string name in new[] { "notes.txt", "photos/one.txt", "photos/more/two.txt" })
                using (var writer = new StreamWriter(archive.CreateEntry(name).Open())) writer.Write("this is " + name);
        if (downloaded) Cmd("(echo [ZoneTransfer]& echo ZoneId=3)>\"" + zip + ":Zone.Identifier\"");

        var data = FromExplorer(zip + @"\photos");
        Assert.True(DroppedContents.In(new DataObject(data)));
        var saved = DroppedContents.Save(new DataObject(data), Into);   // wrapped, as WPF hands it over

        Assert.Equal((0, Path.Combine(Into, "photos")), (saved.Failed.Length, Assert.Single(saved.Top)));
        Assert.Equal([@"photos\more\two.txt", @"photos\one.txt"], Files());
        Assert.Equal("this is photos/one.txt", File.ReadAllText(Path.Combine(Into, @"photos\one.txt")));
        // What came out of a downloaded zip still counts as downloaded.
        Assert.Equal(downloaded, Cmd("more < \"" + Path.Combine(Into, @"photos\one.txt") + ":Zone.Identifier\"").Contains("ZoneId=3"));
    });

    [Fact]
    public void EachAttachmentGetsItsOwnContentsWhicheverWayTheyAreSent() => OnShellThread(() =>
    {
        var changed = new DateTime(2026, 3, 4, 5, 6, 8, DateTimeKind.Utc);
        var data = new Sender(
            new("report.pdf", TYMED.TYMED_HGLOBAL, "the report", changed),
            new("image001.png", TYMED.TYMED_ISTREAM, "first picture"),
            new("image001.png", TYMED.TYMED_ISTREAM, "second picture"),
            new("empty.txt", TYMED.TYMED_ISTREAM, ""),
            new("Lunch.msg", TYMED.TYMED_ISTORAGE, "a message"));

        var saved = DroppedContents.Save(data, Into);

        Assert.Equal((0, 5), (saved.Failed.Length, saved.Top.Length));
        Assert.Equal(["Lunch.msg", "empty.txt", "image001 (2).png", "image001.png", "report.pdf"], Files());
        Assert.Equal("the report", File.ReadAllText(Path.Combine(Into, "report.pdf")));   // not the spare room the memory block came with
        Assert.Equal(changed, File.GetLastWriteTimeUtc(Path.Combine(Into, "report.pdf")));
        Assert.Equal("first picture", File.ReadAllText(Path.Combine(Into, "image001.png")));
        Assert.Equal("second picture", File.ReadAllText(Path.Combine(Into, "image001 (2).png")));
        Assert.Equal("a message", ReadStorage(Path.Combine(Into, "Lunch.msg")));
    });

    [Theory]
    [InlineData(@"..\escaped.txt")]
    [InlineData(@"sub\..\..\escaped.txt")]
    [InlineData(@"\escaped.txt")]
    [InlineData(@"C:\escaped.txt")]
    [InlineData(@"\\server\share\escaped.txt")]
    [InlineData("../escaped.txt")]
    [InlineData("note.txt:hidden")]
    [InlineData(". .")]
    [InlineData("")]
    public void ANameThatPointsSomewhereElseIsRefusedAndTheRestStillArrive(string name) => OnShellThread(() =>
    {
        var saved = DroppedContents.Save(new Sender(new(name, TYMED.TYMED_HGLOBAL, "bad"), new("good.txt", TYMED.TYMED_HGLOBAL, "good")), Into);

        Assert.Equal((name, Path.Combine(Into, "good.txt")), (Assert.Single(saved.Failed), Assert.Single(saved.Top)));
        Assert.Equal(["good.txt"], Files());
        Assert.Equal([Into], Directory.GetFileSystemEntries(_root));
    });

    [Fact]
    public void AFileItsProgramCannotHandOverIsCountedAndLeavesNothingBehind() => OnShellThread(() =>
    {
        var saved = DroppedContents.Save(new Sender(new("gone.txt", TYMED.TYMED_NULL, ""), new("here.txt", TYMED.TYMED_ISTREAM, "here")), Into);

        Assert.Equal(["gone.txt"], saved.Failed);
        Assert.Equal(["here.txt"], Files());
    });

    [Fact]
    public void AListThatClaimsMoreFilesThanItHoldsStopsAtTheEnd() => OnShellThread(() =>
    {
        var saved = DroppedContents.Save(new Sender(new Item("one.txt", TYMED.TYMED_HGLOBAL, "one")) { Claimed = int.MaxValue }, Into);

        Assert.Equal(["one.txt"], Files());
        Assert.Empty(saved.Failed);
        saved.Discard();
        Assert.False(Directory.Exists(Into));
    });

    [Fact]
    public void RealFilesAndTextAreNotMistakenForOne()
    {
        Assert.False(DroppedContents.In(new DataObject("text")));
        Assert.False(DroppedContents.In(null));
        var both = new DataObject(DataFormats.FileDrop, new[] { @"C:\a.txt" });
        both.SetData("FileGroupDescriptorW", new MemoryStream([0, 0, 0, 0]));
        Assert.False(DroppedContents.In(both));   // the file itself is the better offer
    }

    // Explorer, or as good as.

    private static ComDataObject FromExplorer(string path)
    {
        var item = ShellItems.At(path) ?? throw new InvalidOperationException("Windows doesn't open zips as folders here: " + path);
        Guid handler = new("B8C0BD9F-ED24-455c-83E6-D5390C4FE8C4"), wanted = new("0000010e-0000-0000-C000-000000000046");
        Assert.Equal(0, item.BindToHandler(IntPtr.Zero, ref handler, ref wanted, out object? data));
        return (ComDataObject)data!;
    }

    private static void OnShellThread(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { test(); } catch (Exception error) { failure = error; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    private static string Cmd(string command)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/d /c " + command)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return output;
    }

    // An IDataObject that answers by index, as mail programs do.

    internal sealed class Item(string name, TYMED how, string text, DateTime changed = default)
    {
        internal string Name => name;
        internal TYMED How => how;
        internal string Text => text;
        internal DateTime Changed => changed;
    }

    internal sealed class Sender(params Item[] items) : ComDataObject
    {
        internal int Claimed { get; set; } = items.Length;

        private static readonly short List = unchecked((short)DataFormats.GetDataFormat("FileGroupDescriptorW").Id), Contents = unchecked((short)DataFormats.GetDataFormat("FileContents").Id);

        public void GetData(ref FORMATETC format, out STGMEDIUM medium)
        {
            medium = default;
            if (format.cfFormat == List) { (medium.tymed, medium.unionmember) = (TYMED.TYMED_HGLOBAL, Block(Descriptors(), 0)); return; }
            if (format.cfFormat != Contents || format.lindex < 0 || format.lindex >= items.Length) throw new COMException("no such format", unchecked((int)0x80040064));
            var item = items[format.lindex];
            if (item.How == TYMED.TYMED_NULL || (format.tymed & item.How) == 0) throw new COMException("no such contents", unchecked((int)0x80040064));
            byte[] bytes = Encoding.UTF8.GetBytes(item.Text);
            medium.tymed = item.How;
            medium.unionmember = item.How switch { TYMED.TYMED_HGLOBAL => Block(bytes, 37), TYMED.TYMED_ISTREAM => Stream(bytes), _ => Storage(bytes) };
        }

        private byte[] Descriptors()
        {
            var bytes = new MemoryStream();
            var writer = new BinaryWriter(bytes);
            writer.Write(Claimed);
            foreach (var item in items)
            {
                bool dated = item.Changed != default;
                writer.Write(0x40 | (dated ? 0x20 : 0));   // has a size, and maybe a date
                writer.Write(new byte[16 + 8 + 8 + 4 + 8 + 8]);
                writer.Write(dated ? item.Changed.ToFileTimeUtc() : 0L);
                writer.Write(0);
                writer.Write(Encoding.UTF8.GetByteCount(item.Text));
                var name = new byte[520];
                Encoding.Unicode.GetBytes(item.Name, 0, item.Name.Length, name, 0);
                writer.Write(name);
            }
            return bytes.ToArray();
        }

        private static IntPtr Block(byte[] bytes, int spare)
        {
            IntPtr block = GlobalAlloc(0x42, (IntPtr)(bytes.Length + spare));
            Marshal.Copy(bytes, 0, GlobalLock(block), bytes.Length);
            GlobalUnlock(block);
            return block;
        }

        // Left at its end, as a program that has just written it leaves it.
        private static IntPtr Stream(byte[] bytes)
        {
            CreateStreamOnHGlobal(IntPtr.Zero, true, out var stream);
            stream.Write(bytes, bytes.Length, IntPtr.Zero);
            return Marshal.GetIUnknownForObject(stream);
        }

        private static IntPtr Storage(byte[] bytes)
        {
            StgCreateDocfile(null, 0x04001012, 0, out var storage);   // a temporary one that goes away by itself
            storage.CreateStream("body", 0x1011, 0, 0, out var stream);
            stream.Write(bytes, bytes.Length, IntPtr.Zero);
            Marshal.ReleaseComObject(stream);
            return Marshal.GetIUnknownForObject(storage);
        }

        public int QueryGetData(ref FORMATETC format) => format.cfFormat == List || format.cfFormat == Contents ? 0 : unchecked((int)0x80040064);
        public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium) => throw new NotImplementedException();
        public int GetCanonicalFormatEtc(ref FORMATETC formatIn, out FORMATETC formatOut) => throw new NotImplementedException();
        public void SetData(ref FORMATETC formatIn, ref STGMEDIUM medium, bool release) => throw new NotImplementedException();
        public IEnumFORMATETC EnumFormatEtc(DATADIR direction) => throw new NotImplementedException();
        public int DAdvise(ref FORMATETC format, ADVF advf, IAdviseSink sink, out int connection) => throw new NotImplementedException();
        public void DUnadvise(int connection) => throw new NotImplementedException();
        public int EnumDAdvise(out IEnumSTATDATA? advise) => throw new NotImplementedException();
    }

    private static string ReadStorage(string path)
    {
        Assert.Equal(0, StgOpenStorage(path, null, 0x20, IntPtr.Zero, 0, out var storage));
        storage.OpenStream("body", IntPtr.Zero, 0x10, 0, out var stream);
        var bytes = new byte[100];
        IntPtr count = Marshal.AllocHGlobal(4);
        stream.Read(bytes, bytes.Length, count);
        string text = Encoding.UTF8.GetString(bytes, 0, Marshal.ReadInt32(count));
        Marshal.FreeHGlobal(count);
        Marshal.ReleaseComObject(stream);
        Marshal.ReleaseComObject(storage);
        return text;
    }

    [ComImport, Guid("0000000b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IStorage
    {
        void CreateStream([MarshalAs(UnmanagedType.LPWStr)] string name, uint mode, uint reserved1, uint reserved2, out IStream stream);
        void OpenStream([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr reserved1, uint mode, uint reserved2, out IStream stream);
    }

    [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint flags, IntPtr bytes);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr block);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr block);
    [DllImport("ole32.dll")] private static extern int CreateStreamOnHGlobal(IntPtr block, bool deleteOnRelease, out IStream stream);
    [DllImport("ole32.dll", CharSet = CharSet.Unicode)] private static extern int StgCreateDocfile(string? name, uint mode, uint reserved, out IStorage storage);
    [DllImport("ole32.dll", CharSet = CharSet.Unicode)] private static extern int StgOpenStorage(string name, IStorage? priority, uint mode, IntPtr exclude, uint reserved, out IStorage storage);
}
