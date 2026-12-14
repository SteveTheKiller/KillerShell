using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices.ComTypes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tests.Services;
using Xunit;
using IDataObject = System.Windows.IDataObject;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>Attachments dropped on a folder, on a row in it and in a zip, in a real window on real files.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class ContentsDropTests
{
    [Fact]
    public Task AttachmentsLandWhereTheyAreDropped() => RuntimeComponentProcess.Run(nameof(ContentsDropScenario), 120000);
}

public static class ContentsDropScenario
{
    private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void Run()
    {
        using var fixture = new ShellWindowFixture(new Dictionary<string, string> { ["ResultsViewL"] = "2" });
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        Directory.CreateDirectory(In("Sub"));
        using (var zip = ZipFile.Open(In("Box.zip"), ZipArchiveMode.Create)) zip.CreateEntry("old.txt");
        Show(fixture.Root, "Box.zip");

        // On the folder, with one the mail program can't hand over.
        var mail = Mail(new("report.pdf", TYMED.TYMED_HGLOBAL, "the report"), new("gone.txt", TYMED.TYMED_NULL, ""), new("photo.png", TYMED.TYMED_ISTREAM, "a photo"));
        Assert.Equal(DragDropEffects.Copy, Drag("Window_DragOver", mail, pane.ResultsList));
        Assert.Equal(DragDropEffects.Copy, Drag("Window_Drop", mail, pane.ResultsList));   // never a move, which would delete the attachment
        ShellWindowFixture.PumpUntil(() => Listed("report.pdf") && Listed("photo.png") && pane.Active.StatusKey == "Str_Status_OpPartial");
        Assert.Equal(("the report", "a photo"), (File.ReadAllText(In("report.pdf")), File.ReadAllText(In("photo.png"))));
        Assert.Equal(UndoKind.Copy, MainWindow.Undoable.Next);

        // On a folder in the list.
        Drag("Window_Drop", Mail(new DroppedContentsTests.Item("in sub.txt", TYMED.TYMED_ISTREAM, "x")), Row("Sub"));
        ShellWindowFixture.PumpUntil(() => File.Exists(In(@"Sub\in sub.txt")) && pane.Active.StatusKey == "Str_Status_OpDone");

        // In a zip.
        Show(In("Box.zip"), "old.txt");
        var one = Mail(new DroppedContentsTests.Item("packed.txt", TYMED.TYMED_HGLOBAL, "packed"));
        Assert.Equal(DragDropEffects.Copy, Drag("Window_DragOver", one, pane.ResultsList));
        Drag("Window_Drop", one, pane.ResultsList);
        ShellWindowFixture.PumpUntil(() => Listed("packed.txt"));
        using (var zip = ZipFile.OpenRead(In("Box.zip"))) Assert.Equal(["old.txt", "packed.txt"], zip.Entries.Select(entry => entry.FullName).OrderBy(name => name));

        // Nothing is left behind.
        string waiting = Path.Combine(AppTemp.Root(), "KillerShell", "drop");
        ShellWindowFixture.PumpUntil(() => !Directory.Exists(waiting) || Directory.GetDirectories(waiting).Length == 0);

        // This PC holds drives, not files.
        window.GoToFolder(MainWindow.ThisPc);
        ShellWindowFixture.PumpUntil(() => pane.Active.CurrentFolder == MainWindow.ThisPc);
        Assert.Equal(DragDropEffects.None, Drag("Window_DragOver", one, pane.ResultsList));
        Assert.Equal(DragDropEffects.None, Drag("Window_Drop", one, pane.ResultsList));

        string In(string name) => Path.Combine(fixture.Root, name);
        bool Listed(string name) => pane.Active.Results.Any(row => row.FileName == name);
        static DataObject Mail(params DroppedContentsTests.Item[] items) => new(new DroppedContentsTests.Sender(items));

        void Show(string folder, string expected)
        {
            window.GoToFolder(folder);
            ShellWindowFixture.PumpUntil(() => string.Equals(pane.Active.CurrentFolder, folder, StringComparison.OrdinalIgnoreCase) && Listed(expected));
            Views.Pump(300);
        }

        FrameworkElement Row(string name)
        {
            SearchResult row = pane.Active.Results.Single(each => each.FileName == name);
            pane.ResultsList.ScrollIntoView(row);
            pane.ResultsList.UpdateLayout();
            return (FrameworkElement)pane.ResultsList.ItemContainerGenerator.ContainerFromItem(row);
        }

        DragDropEffects Drag(string handler, IDataObject data, FrameworkElement over)
        {
            var args = Dragged(data, over);
            typeof(MainWindow).GetMethod(handler, Inside)!.Invoke(window, [window, args]);
            return args.Effects;
        }
    }

    /// <summary>WPF makes these itself while something is dragged.</summary>
    internal static DragEventArgs Dragged(IDataObject data, FrameworkElement over)
    {
        var args = (DragEventArgs)typeof(DragEventArgs).GetConstructors(Inside).Single()
            .Invoke([data, DragDropKeyStates.LeftMouseButton, DragDropEffects.Copy | DragDropEffects.Move, over, new Point(4, 4)]);
        args.RoutedEvent = DragDrop.DragOverEvent;
        args.Source = over;
        return args;
    }
}
