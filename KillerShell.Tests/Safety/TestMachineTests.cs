using System;
using System.IO;
using System.Linq;
using System.Reflection;
using KillerShell.Tests.Services;
using KillerShell.Tests.Shell;
using KillerShell.Tests.Terminal;
using Xunit;

namespace KillerShell.Tests.Safety;

/// <summary>What changes Windows refuses on a computer without the file. None of the tests' own bodies is entered here.</summary>
public sealed class TestMachineTests
{
    [Fact]
    public void WithoutTheFileNothingIsAllowed()
    {
        Assert.Throws<InvalidOperationException>(() => TestMachine.Require(marked: false));
        TestMachine.Require(marked: true);
        Assert.False(ChangesWindows.MayChange(marked: false, "TEST-VM", "TEST-VM"));
        Assert.True(ChangesWindows.MayChange(marked: true, "TEST-VM", "test-vm"));
        Assert.False(ChangesWindows.MayChange(marked: true, "TEST-VM", null));
        Assert.False(ChangesWindows.MayChange(marked: true, "TEST-VM", "OTHER-VM"));
        Assert.False(ChangesWindows.MayChange(marked: true, "", ""));
    }

    [Fact]
    public void OnlyTheFileMarksTheComputer()
    {
        Assert.Equal(File.Exists(TestMachine.Marker), TestMachine.IsMarked);
        Assert.Equal(@"\ProgramData\killer-test-machine", TestMachine.Marker.Substring(2), ignoreCase: true);
    }

    [Fact]
    public void AComputerWithoutItSkipsAndRefusesForReal()
    {
        if (File.Exists(TestMachine.Marker)) return;   // a test computer: the ones above still hold there

        var guarded = typeof(TestMachineTests).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .SelectMany(method => method.GetCustomAttributes<FactAttribute>().Select(fact => (method, fact)))
            .Where(test => test.fact is DisposableVmFactAttribute or ChangesWindowsFactAttribute).ToList();
        Assert.True(guarded.Count(test => test.fact is DisposableVmFactAttribute) >= 7);
        Assert.Contains(guarded, test => test.fact is ChangesWindowsFactAttribute);
        Assert.All(guarded, test => Assert.False(string.IsNullOrWhiteSpace(test.fact.Skip), test.method.Name));
        Assert.Throws<InvalidOperationException>(DisposableVmGuard.RequireDisposableVm);
        Assert.False(ChangesWindows.Allowed);
        Assert.Throws<InvalidOperationException>(TestMachine.Require);
    }

    /// <summary>Those use the PC's own Recycle Bin and files without an attribute, so the first line of each has to be the guard.
    /// Read from the source, because calling one to find out would be the accident itself.</summary>
    [Fact]
    public void EveryTestOfTheRealBinAsksFirst()
    {
        string folder = Path.GetDirectoryName(Path.GetDirectoryName(Here()))!;
        foreach (var (file, start) in new[]
        {
            (@"Services\BinPictureTests.cs", "Task WindowsTellsWhenTheBinIsFilledAndEmptied()"),
            (@"Services\BinPictureTests.cs", "class BinNewsScenario"),
            (@"Services\PortableDevicesTests.cs", "void FilesAreListedAndCopiedAndDeletedWithoutADisk()"),
            (@"Services\PortableDevicesTests.cs", "void FilesGoOnAndFoldersAreMadeAndRenamed()"),
            (@"Services\RecycleBinLiveTests.cs", "void ItemsComeBackWhereTheyWereAndGoForGood()"),
            (@"Shell\MakeAndRenameTests.cs", "class MakeAndRenameScenario"),
            (@"Shell\UndoFilesTests.cs", "class UndoFilesScenario"),
        })
        {
            string source = File.ReadAllText(Path.Combine(folder, file));
            int at = source.IndexOf(start, StringComparison.Ordinal);
            Assert.True(at >= 0, file + ": " + start);
            if (start.StartsWith("class", StringComparison.Ordinal)) at = source.IndexOf("public static void Run()", at, StringComparison.Ordinal);
            string body = source.Substring(source.IndexOf('{', at) + 1).TrimStart();
            Assert.True(body.StartsWith("Safety.TestMachine.Require();", StringComparison.Ordinal), file + ": " + start);
        }
    }

    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string file = "") => file;
}
