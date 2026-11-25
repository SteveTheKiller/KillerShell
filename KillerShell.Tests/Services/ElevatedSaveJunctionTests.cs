using System;
using System.Diagnostics;
using System.IO;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// The elevated save is started after a UAC prompt, which gives a same-user process all the time
// it wants to swap the document's folder for a junction. The admin write must land in the folder
// the window was saving to, or nowhere.
public sealed class ElevatedSaveJunctionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ks-esave-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            string link = Path.Combine(_root, "docs");
            if (Directory.Exists(link) && (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0) Directory.Delete(link);
            Directory.Delete(_root, recursive: true);
        }
        catch { }
    }

    [Fact]
    public void TheSaveRefusesAFolderSwappedForAJunctionWhileUacWasUp()
    {
        string docs = Path.Combine(_root, "docs");
        string victim = Path.Combine(_root, "victim");
        Directory.CreateDirectory(docs);
        Directory.CreateDirectory(victim);
        string target = Path.Combine(docs, "hosts");
        File.WriteAllText(target, "old");
        string? planned = PinnedDirectory.FinalPathOf(docs);

        byte[] payload = { 1, 2, 3 };
        string staged = Path.Combine(_root, "staged.bin");
        File.WriteAllBytes(staged, payload);

        Directory.Move(docs, docs + "-real");
        var psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + docs + "\" \"" + victim + "\"")
            { CreateNoWindow = true, UseShellExecute = false };
        using (var p = Process.Start(psi)!) p.WaitForExit();

        bool saved = VerifiedFile.TryCopy(staged, VerifiedFile.Sha256(payload), target, null,
                                          out _, out _, planned);

        Assert.False(saved);
        Assert.False(File.Exists(Path.Combine(victim, "hosts")));
    }

    [Fact]
    public void TheSaveStillWritesWhenTheFolderIsUnchanged()
    {
        Directory.CreateDirectory(_root);
        string target = Path.Combine(_root, "notes.txt");
        byte[] payload = { 65, 66 };
        string staged = Path.Combine(_root, "staged.bin");
        File.WriteAllBytes(staged, payload);

        bool saved = VerifiedFile.TryCopy(staged, VerifiedFile.Sha256(payload), target, null,
                                          out string error, out _, PinnedDirectory.FinalPathOf(_root));

        Assert.True(saved, error);
        Assert.Equal(payload, File.ReadAllBytes(target));
    }
}
