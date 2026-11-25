using System;
using System.IO;
using Xunit;

namespace KillerShell.Tests.Services;

// Clear all Data's fallback delete runs after a locked file stops the whole-folder delete. It
// must remove what it can under KillerShell's temp folder and never walk through a junction.
public sealed class ClearAllDataLinkTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ks-clear-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            foreach (string d in Directory.GetDirectories(_root, "*", SearchOption.AllDirectories))
                if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) Directory.Delete(d);
            Directory.Delete(_root, recursive: true);
        }
        catch { }
    }

    [Fact]
    public void FallbackDeleteNeverFollowsAJunction()
    {
        string temp = Path.Combine(_root, "KillerShell");
        string victim = Path.Combine(_root, "victim");
        Directory.CreateDirectory(Path.Combine(temp, "archive", "a1"));
        Directory.CreateDirectory(victim);
        File.WriteAllText(Path.Combine(victim, "keep.txt"), "not ours");
        File.WriteAllText(Path.Combine(temp, "archive", "a1", "entry.txt"), "ours");
        CreateJunction(Path.Combine(temp, "archive", "link"), victim);

        App.DeleteWhatCanBeDeleted(temp);

        Assert.True(File.Exists(Path.Combine(victim, "keep.txt")), "The fallback deleted a file behind a junction.");
        Assert.False(File.Exists(Path.Combine(temp, "archive", "a1", "entry.txt")));
    }

    [Fact]
    public void ATempFolderThatIsAJunctionIsRemovedAsALink()
    {
        string victim = Path.Combine(_root, "victim");
        Directory.CreateDirectory(Path.Combine(victim, "sub"));
        File.WriteAllText(Path.Combine(victim, "sub", "keep.txt"), "not ours");
        string temp = Path.Combine(_root, "KillerShell");
        CreateJunction(temp, victim);

        App.TryDeleteDir(temp);

        Assert.True(File.Exists(Path.Combine(victim, "sub", "keep.txt")), "Clear all Data deleted through a junction.");
    }

    private static void CreateJunction(string link, string target)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"")
        { CreateNoWindow = true, UseShellExecute = false };
        using var p = System.Diagnostics.Process.Start(psi)!;
        p.WaitForExit();
        Assert.True(Directory.Exists(link), "junction was not created");
    }
}
