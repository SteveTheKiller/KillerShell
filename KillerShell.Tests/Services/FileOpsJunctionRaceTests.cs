using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// A folder an operation already checked can be swapped for a junction before the operation
// writes into it or deletes from it. In an admin window that turns a copy in Downloads into a
// write to System32, and a delete into a delete of whatever the junction points at.
[Collection("FileOps planning seam")]
public sealed class FileOpsJunctionRaceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ks-race-" + Guid.NewGuid().ToString("N"));
    private string Victim => Path.Combine(_root, "victim");

    public FileOpsJunctionRaceTests()
    {
        Directory.CreateDirectory(Victim);
        File.WriteAllText(Path.Combine(Victim, "keep.txt"), "protected");
    }

    public void Dispose()
    {
        FileOps.AfterPlanForTest = null;
        try
        {
            foreach (var d in Directory.GetDirectories(_root, "*", SearchOption.AllDirectories))
                if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) Directory.Delete(d);
            Directory.Delete(_root, recursive: true);
        }
        catch { }
    }

    private static void Junction(string link, string target)
    {
        var psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"")
            { CreateNoWindow = true, UseShellExecute = false };
        using var p = Process.Start(psi)!;
        p.WaitForExit();
        Assert.True(Directory.Exists(link));
    }

    [Fact]
    public void ACopyNeverWritesThroughAFolderSwappedForAJunctionAfterPlanning()
    {
        string src = Path.Combine(_root, "src");
        Directory.CreateDirectory(Path.Combine(src, "sub"));
        File.WriteAllText(Path.Combine(src, "sub", "planted.txt"), "x");
        string dest = Path.Combine(_root, "dest");
        Directory.CreateDirectory(dest);

        FileOps.AfterPlanForTest = () => Junction(Path.Combine(dest, "src", "sub"), Victim);
        Directory.CreateDirectory(Path.Combine(dest, "src"));

        FileOpResult result = FileOps.CopyOrMove([src], dest, move: false,
            _ => ConflictChoice.Replace, _ => { }, CancellationToken.None);

        Assert.False(File.Exists(Path.Combine(Victim, "planted.txt")));
        Assert.NotEmpty(result.Failed);
    }

    [Fact]
    public void ADeleteNeverRemovesFilesThroughAFolderSwappedMidWalk()
    {
        string tree = Path.Combine(_root, "tree");
        string dir = Path.Combine(tree, "z");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "a.txt"), "x");
        File.WriteAllText(Path.Combine(dir, "keep.txt"), "x");

        bool swapped = false;
        FileOps.Delete([tree], _ => { }, CancellationToken.None, removed =>
        {
            if (swapped || !removed.EndsWith("a.txt", StringComparison.OrdinalIgnoreCase)) return;
            swapped = true;
            try
            {
                Directory.Move(dir, dir + "-real");
                Junction(dir, Victim);
            }
            catch (IOException) { /* refused while the folder is pinned: that is the fix */ }
        });

        Assert.True(File.Exists(Path.Combine(Victim, "keep.txt")));
    }

    [Fact]
    public void ACopyThroughALinkTheUserAlreadyHadStillWorks()
    {
        string real = Path.Combine(_root, "real");
        Directory.CreateDirectory(real);
        string link = Path.Combine(_root, "link");
        Junction(link, real);
        string src = Path.Combine(_root, "s");
        Directory.CreateDirectory(Path.Combine(src, "inner"));
        File.WriteAllText(Path.Combine(src, "inner", "f.txt"), "x");

        FileOpResult result = FileOps.CopyOrMove([src], link, move: false,
            _ => ConflictChoice.Replace, _ => { }, CancellationToken.None);

        Assert.Empty(result.Failed);
        Assert.True(File.Exists(Path.Combine(real, "s", "inner", "f.txt")));
    }
}
