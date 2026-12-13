using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class DevicePathTests
{
    [Theory]
    [InlineData(@":Device:\Phone", false, false, null)]
    [InlineData(@":Device:\Phone\Internal storage", false, true, @":Device:\Phone")]
    [InlineData(@":Device:\Phone\Internal storage\DCIM", true, true, @":Device:\Phone\Internal storage")]
    public void OnlyWhatIsInsideAStorageCanBeRenamedOrDeleted(string path, bool item, bool holds, string? parent)
    {
        Assert.True(DevicePath.Is(path));
        Assert.Equal(item, DevicePath.IsItem(path));
        Assert.Equal(holds, DevicePath.CanHold(path));
        Assert.Equal(parent, DevicePath.ParentOf(path));
    }

    [Theory]
    [InlineData(@"C:\Phone\Internal storage\DCIM")]
    [InlineData(@"\\STUDIO\Music\a")]
    [InlineData("")]
    [InlineData(null)]
    public void APathOnADiskIsNeverADevice(string? path)
    {
        Assert.False(DevicePath.Is(path) || DevicePath.IsItem(path) || DevicePath.CanHold(path));
    }

    [Fact]
    public void ADevicePathIsNowhereOnDiskAndIsNotAnArchive()
    {
        const string zip = @":Device:\Phone\Internal storage\Download\songs.zip";
        Assert.False(File.Exists(zip) || Directory.Exists(zip));
        Assert.False(ArchiveProvider.TrySplit(zip, out _, out _));
        Assert.Equal(@"Phone\Internal storage\Download\songs.zip", DevicePath.Shown(zip));
        Assert.Equal("songs.zip", Path.GetFileName(zip));
    }

    [Fact]
    public void ANameAPathCantHoldIsMadeSafe()
    {
        string safe = DevicePath.Safe("a\\b/c:d*e?f\"g<h>i|j");
        Assert.Equal("a_b_c_d_e_f_g_h_i_j", safe);
        Assert.Equal(safe, Path.GetFileName(DevicePath.Combine(@":Device:\Phone\Storage", safe)));
    }

    [Theory]
    [InlineData("IMG_1.jpg", "img_1.JPG", true)]
    [InlineData("a_b.txt", "a-b.txt", true)]   // "a:b.txt" on the phone, whatever Windows makes of the colon
    [InlineData("a-b.txt", "a_b.txt", false)]
    [InlineData("a.txt", "a (2).txt", false)]
    public void ANameThatCouldLandOnAnotherCountsAsTaken(string source, string there, bool taken) => Assert.Equal(taken, PortableDevices.CouldBe(source, there));

    [Fact]
    public void TwoPhonesOfOneModelGetANumberEach()
        => Assert.Equal(["Phone", "Camera", "Phone (2)", "Phone (3)"], PortableDevices.Distinct(["Phone", "Camera", "Phone", "Phone"]));

    [Theory]
    [InlineData(@"::{20D04FE0-3AEA-1069-A2D8-08002B30309D}\\\?\usb#vid_18d1&pid_4ee1#0123#{6ac27878-a6fa-4155-ba85-f98f491d4f33}", true)]
    [InlineData(@"C:\", false)]
    [InlineData(@"::{20D04FE0-3AEA-1069-A2D8-08002B30309D}\::{F8278C54-A712-415B-B593-B77A2BE0DDA9}", false)]
    public void OnlyAPortableDeviceInThisPcIsOne(string parsingName, bool device) => Assert.Equal(device, PortableDevices.IsDevice(parsingName));

    [Fact]
    public void NothingOnADiskCanBeDeletedAsIfItWereOnADevice()
    {
        string file = Path.GetTempFileName();
        try
        {
            Assert.Throws<IOException>(() => new PortableDevices(() => []).Delete([file]));
            Assert.True(File.Exists(file));
        }
        finally { File.Delete(file); }
    }
}

/// <summary>
/// The real calls, on a zip opened as one of Windows' folders. That is the nearest thing to a phone on any PC: it is listed and
/// copied by the same code and none of it is on disk. Category=Window keeps it to the test machine.
/// </summary>
[Trait("Category", "Window")]
public sealed class PortableDevicesLiveTests
{
    [Fact]
    public void FilesAreListedAndCopiedAndDeletedWithoutADisk()
    {
        Assert.NotEqual("SHREDDER", Environment.MachineName.ToUpperInvariant());
        string root = Path.Combine(Path.GetTempPath(), "KillerShell-live-device-" + Guid.NewGuid().ToString("N"));
        string zip = Path.Combine(root, "Phone.zip"), here = Path.Combine(root, "here");
        Directory.CreateDirectory(here);
        try
        {
            using (var made = ZipFile.Open(zip, ZipArchiveMode.Create))
                foreach (string name in new[] { "Storage/DCIM/one.txt", "Storage/DCIM/two.txt", "Storage/DCIM/Trip/three.txt", "Storage/note.txt" })
                    using (var writer = new StreamWriter(made.CreateEntry(name).Open())) writer.Write("from the phone");

            const string storage = @":Device:\Phone.zip\Storage", pictures = storage + @"\DCIM";
            var devices = new PortableDevices(() => ShellItems.At(zip) is { } item ? [item] : []);
            Assert.Equal(["Phone.zip"], devices.Devices());
            Assert.Null(devices.List(@":Device:\Other phone"));
            Assert.Null(devices.List(storage + @"\Gone"));
            Assert.Equal(["DCIM", "note.txt"], devices.List(storage)!.Select(each => each.Name).OrderBy(name => name));

            var listed = devices.List(pictures)!.OrderBy(each => each.Name).ToArray();
            Assert.Equal(["one.txt", "Trip", "two.txt"], listed.Select(each => each.Name));
            Assert.Equal([false, true, false], listed.Select(each => each.IsFolder));
            Assert.Equal(14, listed[0].Size);

            // Off: a file and a folder together, then again beside the ones already there.
            var off = devices.Copy([pictures + @"\one.txt", pictures + @"\Trip"], here, IntPtr.Zero);
            Assert.Equal((2, 0), (off.Succeeded, off.Failed.Count));
            Assert.Equal("from the phone", File.ReadAllText(Path.Combine(here, "one.txt")));
            Assert.Equal("from the phone", File.ReadAllText(Path.Combine(here, "Trip", "three.txt")));
            File.WriteAllText(Path.Combine(here, "one.txt"), "mine");
            Assert.Equal(2, devices.Copy([pictures + @"\one.txt", pictures + @"\Trip"], here, IntPtr.Zero).Succeeded);
            Assert.Equal("mine", File.ReadAllText(Path.Combine(here, "one.txt")));
            Assert.Equal("from the phone", File.ReadAllText(Path.Combine(here, "one (2).txt")));
            Assert.Equal(["one (2).txt", "one.txt", "Trip", "Trip (2)"], Directory.GetFileSystemEntries(here).Select(Path.GetFileName).OrderBy(name => name));

            var missing = devices.Copy([pictures + @"\never.txt"], here, IntPtr.Zero);
            Assert.Equal((0, 1), (missing.Succeeded, missing.Failed.Count));

            var gone = devices.Delete([pictures + @"\two.txt"]);
            Assert.Equal("1 done, 0 skipped", Told(gone));
            Assert.DoesNotContain(devices.List(pictures)!, each => each.Name == "two.txt");
            Assert.Throws<IOException>(() => devices.Delete([storage]));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Windows refuses every copy into a zip, so an ordinary folder is the phone for these.</summary>
    [Fact]
    public void FilesGoOnAndFoldersAreMadeAndRenamed()
    {
        Assert.NotEqual("SHREDDER", Environment.MachineName.ToUpperInvariant());
        string root = Path.Combine(Path.GetTempPath(), "KillerShell-live-device-" + Guid.NewGuid().ToString("N")), phone = Path.Combine(root, "Phone");
        string mine = Path.Combine(root, "mine.txt"), album = Path.Combine(root, "Album"), there = Path.Combine(phone, "Storage", "DCIM");
        Directory.CreateDirectory(there);
        Directory.CreateDirectory(album);
        File.WriteAllText(mine, "to the phone");
        File.WriteAllText(Path.Combine(album, "track.txt"), "to the phone");
        try
        {
            const string pictures = @":Device:\Phone\Storage\DCIM";
            var devices = new PortableDevices(() => ShellItems.At(phone) is { } item ? [item] : []);
            Assert.Equal("2 done, 0 skipped", Told(devices.Copy([mine, album], pictures, IntPtr.Zero)));
            Assert.Equal("to the phone", File.ReadAllText(Path.Combine(there, "Album", "track.txt")));
            Assert.True(File.Exists(mine) && Directory.Exists(album));

            File.WriteAllText(mine, "a newer one");
            Assert.Equal("already exists", Told(devices.Copy([mine], pictures, IntPtr.Zero)));
            Assert.Equal("to the phone", File.ReadAllText(Path.Combine(there, "mine.txt")));
            Assert.Throws<IOException>(() => devices.Copy([mine], @":Device:\Phone", IntPtr.Zero));   // a phone itself only holds its storages

            Assert.True(devices.NewFolder(pictures, "Trip"));
            Assert.True(Directory.Exists(Path.Combine(there, "Trip")));
            Assert.Null(devices.Rename(pictures + @"\mine.txt", "yours.txt"));
            Assert.Null(devices.Rename(pictures + @"\Trip", "TRIP"));
            Assert.Equal("already exists", devices.Rename(pictures + @"\yours.txt", "trip"));
            Assert.Equal("invalid characters", devices.Rename(pictures + @"\yours.txt", @"..\yours.txt"));
            Assert.Equal("not there any more", devices.Rename(pictures + @"\mine.txt", "again.txt"));
            Assert.Equal(["Album", "TRIP", "yours.txt"], devices.List(pictures)!.Select(each => each.Name).OrderBy(name => name));

            Assert.NotEmpty(devices.Delete([pictures + @"\yours.txt"]).Failed);   // what is on a disk stays there
            Assert.True(File.Exists(Path.Combine(there, "yours.txt")));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static string Told(FileOpResult result)
        => result.Failed.Count > 0 ? result.Failed[0].Error : $"{result.Succeeded} done, {result.Skipped} skipped{(result.Canceled ? ", canceled" : "")}";

    [Fact]
    public void APcWithNoPhoneSaysSo() => Assert.Empty(new PortableDevices().Devices());
}
