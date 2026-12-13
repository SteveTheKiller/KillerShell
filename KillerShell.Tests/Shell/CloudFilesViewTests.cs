using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Microsoft.Win32.SafeHandles;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>A folder Windows really treats as synced, made for the test and unregistered at the end.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class CloudFilesViewTests
{
    [Fact]
    public Task EveryViewShowsWhereASyncedFileIs()
        => RuntimeComponentProcess.Run(nameof(CloudFilesViewScenario), 120000);
}

public static class CloudFilesViewScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture(new Dictionary<string, string> { ["ResultsViewL"] = "1" });
        string folder = Directory.CreateDirectory(Path.Combine(fixture.Root, "Synced")).FullName;
        using var root = new SyncedFolder(folder);
        root.Online("Online only.png");
        foreach (string name in new[] { "On this PC.png", "Kept here.png", "Not sent yet.png", "To be freed.png" }) Picture(Path.Combine(folder, name));
        Directory.CreateDirectory(Path.Combine(folder, "A folder"));
        root.Convert("A folder", free: false);
        root.Convert("On this PC.png", free: false);
        root.Convert("Kept here.png", free: false);
        root.Pin("Kept here.png");

        var pane = Thumbs.Open(fixture, folder);
        Assert.Equal(CloudState.OnlineOnly, Row("Online only.png").Cloud);
        Assert.Equal(CloudState.OnThisPc, Row("On this PC.png").Cloud);
        Assert.Equal(CloudState.AlwaysKept, Row("Kept here.png").Cloud);
        Assert.Equal(CloudState.NotSynced, Row("Not sent yet.png").Cloud);
        Assert.Equal(CloudState.None, Row("A folder").Cloud);
        Assert.Equal(Row("Online only.png").CloudLabel, AutomationProperties.GetItemStatus(pane.ResultsList.ItemContainerGenerator.ContainerFromItem(Row("Online only.png"))));

        // Windows builds these on links, and copying or deleting one has to treat it as the ordinary item it looks like.
        foreach (string name in new[] { "A folder", "On this PC.png" })
            Assert.False(DirectoryLink.IsLink(Path.Combine(folder, name)));
        Views.Save((FrameworkElement)fixture.Window.Content, "cloud-first");

        // Keeping a file and freeing one's space both show up while the folder is open.
        var picture = Thumbs.Tile(pane, "To be freed.png").Source;
        root.Pin("On this PC.png");
        Thumbs.Until(() => Row("On this PC.png").Cloud == CloudState.AlwaysKept, 15);
        root.Convert("To be freed.png", free: true);
        Thumbs.Until(() => Row("To be freed.png").Cloud == CloudState.OnlineOnly, 15);
        Assert.NotSame(picture, Thumbs.Tile(pane, "To be freed.png").Source);

        pane.ResultsList.SelectedItem = Row("Online only.png");
        if (!pane.DetailsPaneOpen) fixture.Window.DetailsPaneToggle_Click(pane);
        fixture.Window.UpdateDetailsPaneForSelection(pane);
        Thumbs.Until(() => pane.DetailsMetadataRows.Children.Count == 1, 10);

        var whole = (FrameworkElement)fixture.Window.Content;
        Views.Save(whole, "cloud-icons");
        fixture.Window.ViewList_Click(pane, new RoutedEventArgs());
        Views.Save(whole, "cloud-list");
        fixture.Window.ViewDetails_Click(pane, new RoutedEventArgs());
        Views.Save(whole, "cloud-details");
        ThemeManager.Apply(Theme.Light);
        Views.Save(whole, "cloud-details-light");
        fixture.Window.ViewIcons_Click(pane, new RoutedEventArgs());
        Views.Save(whole, "cloud-icons-light");
        ThemeManager.Apply(Theme.SE98);
        Views.Save(whole, "cloud-icons-98");
        ThemeManager.Apply(Theme.Dark);
        LayoutDirection.Install();
        LocaleManager.Apply(Locale.Ar);
        fixture.Window.ViewDetails_Click(pane, new RoutedEventArgs());
        fixture.Window.GoToFolder(fixture.Root);
        Views.Pump(800);
        fixture.Window.GoToFolder(folder);
        Views.Pump(1200);
        Views.Save(whole, "cloud-details-ar");
        LocaleManager.Apply(Locale.EnUS);

        SearchResult Row(string name) => pane.ResultsList.Items.Cast<SearchResult>().Single(r => r.FileName == name);
    }

    private static void Picture(string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(120, 90, 96, 96, PixelFormats.Bgr24, null,
            Enumerable.Range(0, 120 * 90).SelectMany(i => new byte[] { 160, (byte)(i / 120 * 2), 60 }).ToArray(), 360)));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    private sealed class SyncedFolder : IDisposable
    {
        private readonly string _folder;

        internal SyncedFolder(string folder)
        {
            _folder = folder;
            var who = new Registration { Size = (uint)Marshal.SizeOf<Registration>(), Name = "KillerShell tests", Version = "1", Provider = Guid.NewGuid() };
            var how = new Policies { Size = (uint)Marshal.SizeOf<Policies>(), Hydration = 2, Population = 3 };
            Assert.Equal(0, CfRegisterSyncRoot(folder, ref who, ref how, 0));
        }

        public void Dispose() => Assert.Equal(0, CfUnregisterSyncRoot(_folder));

        /// <summary>A file that was never here. Nothing answers for it, so reading it would fail.</summary>
        internal void Online(string name)
        {
            long now = DateTime.Now.ToFileTime();
            IntPtr id = Marshal.StringToHGlobalUni("x");
            try
            {
                var made = new[] { new Placeholder { Name = name, Created = now, Accessed = now, Written = now, Changed = now, Attributes = 128, Length = 5000, Id = id, IdLength = 2, Flags = 2 } };
                Assert.Equal(0, CfCreatePlaceholders(_folder, made, 1, 0, out _));
            }
            finally { Marshal.FreeHGlobal(id); }
        }

        /// <summary>Marks an item as sent, and for <paramref name="free"/> takes its contents off this PC.</summary>
        internal void Convert(string name, bool free)
        {
            IntPtr id = Marshal.StringToHGlobalUni("x");
            try
            {
                using var item = CreateFile(Path.Combine(_folder, name), free ? 0xC0000000 : 0x40000080, free ? 0u : 7u, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
                Assert.False(item.IsInvalid, "opening " + name + ": " + Marshal.GetLastWin32Error());
                Assert.Equal(0, CfConvertToPlaceholder(item, id, 2, free ? 3u : 1u, IntPtr.Zero, IntPtr.Zero));
            }
            finally { Marshal.FreeHGlobal(id); }
        }

        internal void Pin(string name)
        {
            using var item = CreateFile(Path.Combine(_folder, name), 0x100, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            Assert.Equal(0, CfSetPinState(item, 1, 0, IntPtr.Zero));
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Registration
        {
            public uint Size;
            [MarshalAs(UnmanagedType.LPWStr)] public string Name, Version;
            public IntPtr RootId; public uint RootIdLength;
            public IntPtr FileId; public uint FileIdLength;
            public Guid Provider;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Policies
        {
            public uint Size;
            public ushort Hydration, HydrationModifier, Population, PopulationModifier;
            public uint InSync, HardLinks, Management;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Placeholder
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string Name;
            public long Created, Accessed, Written, Changed;
            public uint Attributes;
            public long Length;
            public IntPtr Id;
            public uint IdLength, Flags;
            public int Result;
            public long Usn;
        }

        [DllImport("cldapi.dll", CharSet = CharSet.Unicode)]
        private static extern int CfRegisterSyncRoot(string path, ref Registration who, ref Policies how, uint flags);

        [DllImport("cldapi.dll", CharSet = CharSet.Unicode)]
        private static extern int CfUnregisterSyncRoot(string path);

        [DllImport("cldapi.dll", CharSet = CharSet.Unicode)]
        private static extern int CfCreatePlaceholders(string path, [In, Out] Placeholder[] items, uint count, uint flags, out uint done);

        [DllImport("cldapi.dll")]
        private static extern int CfConvertToPlaceholder(SafeFileHandle item, IntPtr id, uint idLength, uint flags, IntPtr usn, IntPtr overlapped);

        [DllImport("cldapi.dll")]
        private static extern int CfSetPinState(SafeFileHandle item, uint state, uint flags, IntPtr overlapped);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);
    }
}
