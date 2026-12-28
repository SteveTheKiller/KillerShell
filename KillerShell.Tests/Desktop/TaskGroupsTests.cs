using System;
using System.Linq;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>Which windows share a taskbar button, what is pinned, and how one program is told from another.</summary>
public sealed class TaskGroupsTests
{
    private static readonly TaskApp Notes = new("notes", "Notes", @"C:\Apps\notes.exe"), Mail = new("mail", "Mail", @"C:\Apps\mail.exe");

    private static OpenWindow Window(int handle, TaskApp app, bool flashing = false)
        => new(new IntPtr(handle), "Window " + handle, IntPtr.Zero, flashing, app);

    private static TaskGroup[] Buttons(bool grouped, params OpenWindow[] windows) => [.. TaskGroups.Of(windows, grouped, [])];

    private static string Shape(OpenWindow[] windows, bool grouped, params TaskApp[] pins)
        => string.Join(" ", TaskGroups.Of(windows, grouped, pins).Select(g => g.Windows.Count == 0 ? g.App.Name : string.Join("+", g.Windows.Select(w => w.Handle.ToInt32()))));

    private static string Keys(System.Collections.Generic.IEnumerable<TaskGroup> groups) => string.Join(" ", groups.Select(g => g.App.Name));

    [Fact]
    public void AnOpenProgramCanBeMovedInFrontOfAPinnedOne()
    {
        var shown = TaskGroups.Of([Window(1, Mail)], grouped: true, [Notes]);
        Assert.Equal("Notes Mail", Keys(shown));
        var order = TaskOrder.Move([], shown, shown[1].Key, shown[0].Key, after: false);
        Assert.Equal("Mail Notes", Keys(TaskOrder.Apply(shown, order)));
    }

    [Fact]
    public void ANewButtonOpensBesideTheOneBeforeItAndNotAtTheFront()
    {
        var files = new TaskApp("files", "Files", @"C:\Apps\files.exe");
        string[] order = ["app mail", "app notes"];   // the user put Mail first
        var shown = TaskGroups.Of([Window(1, Notes), Window(2, files), Window(3, Mail)], grouped: true, []);
        Assert.Equal("Mail Notes Files", Keys(TaskOrder.Apply(shown, order)));
    }

    private static readonly TaskApp Files = new("files", "Files", @"C:\Apps\files.exe");

    // The order after one button was dragged to another and the bar started again, so it went through the settings.
    private static string[] Drag(string[] order, OpenWindow[] open, bool grouped, TaskApp[] pins, TaskApp moved, TaskApp beside, bool after)
    {
        var shown = TaskOrder.Apply(TaskGroups.Of(open, grouped, pins), order);
        string Key(TaskApp app) => shown.First(g => g.App == app).Key;
        return [.. TaskOrder.Load(TaskOrder.Save(TaskOrder.Move(order, shown, Key(moved), Key(beside), after)))];
    }

    [Fact]
    public void AProgramKeepsThePlaceItWasDraggedToWhenItOpens()
    {
        TaskApp[] pins = [Notes, Mail, Files];
        string[] order = Drag([], [], grouped: false, pins, Notes, Files, after: true);
        Assert.Equal("Mail Files Notes", Keys(TaskOrder.Apply(TaskGroups.Of([], false, pins), order)));
        Assert.Equal("Mail Files Notes", Keys(TaskOrder.Apply(TaskGroups.Of([Window(1, Notes)], false, pins), order)));
        Assert.Equal("Mail Files Notes Notes", Keys(TaskOrder.Apply(TaskGroups.Of([Window(1, Notes), Window(2, Notes)], false, pins), order)));
    }

    [Fact]
    public void AProgramDraggedWhileItIsOpenKeepsThePlaceWhenItCloses()
    {
        TaskApp[] pins = [Notes, Mail, Files];
        string[] order = Drag([], [Window(1, Notes), Window(2, Mail), Window(3, Files)], grouped: false, pins, Notes, Files, after: true);
        Assert.Equal("Mail Files Notes", Keys(TaskOrder.Apply(TaskGroups.Of([], false, pins), order)));
    }

    [Fact]
    public void DraggingOneButtonKeepsThePlaceOfAClosedProgram()
    {
        string[] order = Drag(["app files", "app mail", "app notes"], [Window(1, Notes), Window(2, Mail)], grouped: true, [], Notes, Mail, after: false);
        Assert.Equal("Files Notes Mail",Keys(TaskOrder.Apply(TaskGroups.Of([Window(1, Notes), Window(2, Mail), Window(3, Files)], true, []), order)));
    }

    [Fact]
    public void OnlyProgramsAreKeptInTheSavedOrder()
    {
        Assert.Equal(["app mail", "app notes"], TaskOrder.Load(TaskOrder.Save(["app mail", "window 77", "app notes"])));
        Assert.Empty(TaskOrder.Load(null));
    }

    // Windows asks again and again while something is dragged over the bar, and a share that is gone takes seconds to say so.
    [Fact]
    public void ADragOverTheBarNeverLooksAtTheFiles()
    {
        var files = new System.Windows.DataObject(System.Windows.DataFormats.FileDrop, new[] { @"\\gone\share\set.lnk" });
        Assert.True(TaskPins.CanTake(files));
        Assert.True(TaskPins.CanTake(new System.Windows.DataObject(TaskPins.DragFormat, "x")));
        Assert.False(TaskPins.CanTake(new System.Windows.DataObject("some text")));
    }

    [Fact]
    public void ADroppedProgramIsPinnedAsItsWindowsKnowIt()
    {
        var pin = TaskPins.FromFile(@"C:\Apps\Notes.exe", isFolder: false, link: _ => null, described: _ => "Notes");
        Assert.Equal(new TaskApp(@"c:\apps\notes.exe", "Notes", @"C:\Apps\Notes.exe"), pin);
    }

    [Fact]
    public void ADroppedShortcutStartsItselfAndGroupsWithItsProgramsWindows()
    {
        var pin = TaskPins.FromFile(@"C:\Links\My Notes.lnk", isFolder: false, link: _ => @"C:\Apps\Notes.exe", described: _ => "Notes");
        Assert.Equal(new TaskApp(@"c:\apps\notes.exe", "My Notes", @"C:\Links\My Notes.lnk"), pin);
    }

    [Fact]
    public void ADroppedFolderOrDocumentIsPinnedUnderItsOwnName()
    {
        Assert.Equal(new TaskApp(@"c:\work\songs", "Songs", @"C:\Work\Songs"), TaskPins.FromFile(@"C:\Work\Songs", isFolder: true, link: _ => null, described: _ => ""));
        Assert.Equal(new TaskApp(@"c:\work\set.txt", "set.txt", @"C:\Work\set.txt"), TaskPins.FromFile(@"C:\Work\set.txt", isFolder: false, link: _ => null, described: _ => ""));
        Assert.Equal(new TaskApp(@"d:\", @"D:\", @"D:\"), TaskPins.FromFile(@"D:\", isFolder: true, link: _ => null, described: _ => ""));
    }

    private const string Installed = @"C:\Program Files\KillerShell\KillerShell.exe", Package = "KillerShell_r8pg84hgj9zs0!KillerShell";
    private static readonly TaskApp Shell = new(@"c:\program files\killershell\killershell.exe", "KillerShell", Installed), PackagedShell = new(Package, "KillerShell", Installed);

    private static TaskApp[] Repaired(string running, string[] there, params TaskApp[] pins)
        => [.. TaskPins.Load(TaskPins.Repair(TaskPins.Save(pins), there.Contains, running))];

    [Fact]
    public void KillerShellsWindowsBelongToItsPinWithAndWithoutItsPackage()
    {
        Assert.Equal(Shell.Id, TaskApp.IdFrom("", "", Installed));
        Assert.Equal(Shell.Id, TaskApp.IdFrom("", Package, Installed));
        Assert.Equal("Claude_pzs8sxrjxfjjc!Claude", TaskApp.IdFrom("", "Claude_pzs8sxrjxfjjc!Claude", @"C:\Apps\claude.exe"));
    }

    [Fact]
    public void KillerShellPinnedUnderBothItsNamesBecomesOnePinThatUnpinTakesOff()
    {
        string[] there = [Installed, Shell.Id];
        var pins = Repaired(Installed, there, Mail, Shell, Notes, PackagedShell);
        Assert.Equal([Mail, Shell, Notes], pins);
        Assert.Equal([Mail, Notes], TaskPins.Load(TaskPins.Toggle(TaskPins.Save(pins), pins[1])));
        Assert.Equal([Mail, Shell], Repaired(Installed, there, Mail, PackagedShell));
        Assert.Equal(["app mail", Shell.Id.Insert(0, "app "), "app notes"],
            TaskOrder.Load(TaskOrder.Repair("app mail\napp " + Package + "\napp notes\napp " + Shell.Id, Installed)));
    }

    [Fact]
    public void AKillerShellPinFollowsACopyThatReplacedItsOwn()
    {
        const string own = @"C:\Users\Demo\AppData\Local\Programs\KillerShell\KillerShell.exe", link = @"C:\Links\Shell.lnk";
        var old = new TaskApp(own.ToLowerInvariant(), "KillerShell", own);
        Assert.Equal([Shell, Notes], Repaired(Installed, [Installed, Shell.Id], old, Notes));
        Assert.Equal([Shell with { Path = link }], Repaired(Installed, [Installed, Shell.Id, link], old with { Path = link }));
        // Two copies that are both there are two programs, and other programs' pins stay as they are, also without a file.
        Assert.Equal([old, Shell, Notes], Repaired(Installed, [Installed, Shell.Id, own, old.Id], old, Shell, Notes));
    }

    [Fact]
    public void PinsWithNothingToRepairAreLeftAsTheyWereSaved()
    {
        string saved = TaskPins.Save([Mail, Shell]) + "\nbroken line";
        Assert.Equal(saved, TaskPins.Repair(saved, _ => true, Installed));
        Assert.Equal("", TaskPins.Repair(null, _ => true, Installed));
    }

    [Fact]
    public void DroppingAddsNewPinsAfterTheOthersAndSkipsOnesAlreadyThere()
    {
        string saved = TaskPins.Save([Notes]);
        Assert.Equal([Notes, Mail], TaskPins.Load(TaskPins.Add(saved, [Mail, Notes])));
    }

    [Fact]
    public void UngroupedEveryWindowHasItsOwnButton()
        => Assert.Equal("1 2 3", Shape([Window(1, Notes), Window(2, Mail), Window(3, Notes)], grouped: false));

    [Fact]
    public void GroupedAProgramsWindowsShareTheButtonOfItsFirst()
        => Assert.Equal("1+3 2", Shape([Window(1, Notes), Window(2, Mail), Window(3, Notes)], grouped: true));

    [Fact]
    public void WindowsWhoseProgramIsNotKnownYetAreNeverPutTogether()
        => Assert.Equal("1 2", Shape([Window(1, TaskApp.Unknown), Window(2, TaskApp.Unknown)], grouped: true));

    [Fact]
    public void PinnedProgramsComeFirstAndStayWhenTheyAreClosed()
    {
        Assert.Equal("Mail 1", Shape([Window(1, Notes)], grouped: false, Mail));
        Assert.Equal("2 1", Shape([Window(1, Notes), Window(2, Mail)], grouped: false, Mail));
        Assert.Equal("2 3 1", Shape([Window(1, Notes), Window(2, Mail), Window(3, Mail)], grouped: false, Mail));
        Assert.Equal("2+3 1", Shape([Window(1, Notes), Window(2, Mail), Window(3, Mail)], grouped: true, Mail));
    }

    [Fact]
    public void AButtonKeepsItsKeyWhileItsProgramOpensAndClosesWindows()
    {
        Assert.Equal(Buttons(true, Window(1, Notes), Window(2, Notes))[0].Key, Buttons(true, Window(2, Notes))[0].Key);
        Assert.NotEqual(Buttons(false, Window(1, Notes))[0].Key, Buttons(false, Window(2, Notes))[0].Key);
    }

    [Fact]
    public void AGroupAsksForAttentionWhenAnyOfItsWindowsDoes()
        => Assert.True(Buttons(true, Window(1, Notes), Window(2, Notes, flashing: true))[0].Flashing);

    [Fact]
    public void AGroupsButtonShowsTheProgramsNameAndASingleWindowItsTitle()
    {
        Assert.Equal("Notes", Buttons(true, Window(1, Notes), Window(2, Notes))[0].Title);
        Assert.Equal("Window 1", Buttons(true, Window(1, Notes))[0].Title);
    }

    [Theory]
    [InlineData("Chrome.Profile1", "Chrome.Process", @"C:\Apps\chrome.exe", "Chrome.Profile1")]   // the window's own answer wins
    [InlineData("", "Microsoft.WindowsNotepad_x!App", @"C:\Program Files\WindowsApps\Notepad.exe", "Microsoft.WindowsNotepad_x!App")]
    [InlineData("", "", @"C:\Apps\Notes.EXE", @"c:\apps\notes.exe")]
    [InlineData("", "", "", "")]
    public void AProgramIsNamedByItsWindowThenItsProcessThenItsFile(string window, string process, string file, string id)
        => Assert.Equal(id, TaskApp.IdFrom(window, process, file));

    [Fact]
    public void PinsAreSavedAndReadBackInOrder()
    {
        string saved = TaskPins.Toggle(TaskPins.Toggle(null, Notes), Mail);
        Assert.Equal([Notes, Mail], TaskPins.Load(saved));
        Assert.Equal([Mail], TaskPins.Load(TaskPins.Toggle(saved, Notes)));
        Assert.Empty(TaskPins.Load(null));
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("||\n\n|")]
    public void ADamagedListOfPinsNeverBreaksTheBar(string saved) => Assert.Empty(TaskPins.Load(saved));
}
