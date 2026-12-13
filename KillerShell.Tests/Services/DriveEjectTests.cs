using System.Collections.Generic;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>Which device to eject, and who Windows said was in the way. Nothing here asks a real device for anything.</summary>
public sealed class DriveEjectTests
{
    private static DeviceNode Node(string id, bool removable = false, bool staysPut = false) => new(id, removable, staysPut);

    [Fact]
    public void AUsbStickIsEjectedByItsUsbDeviceNotItsDiskOrItsHub()
        => Assert.Equal(@"USB\STICK", DriveEject.Target([Node(@"USBSTOR\DISK"), Node(@"USB\STICK", removable: true), Node(@"USB\HUB", removable: true)])!.Id);

    [Fact]
    public void ADiskThatWindowsNeverExpectsToLeaveIsNotOffered()
    {
        // A built-in disk behind a removable dock or a virtual machine's controller.
        Assert.Null(DriveEject.Target([Node(@"SCSI\DISK", staysPut: true), Node(@"PCI\CONTROLLER", removable: true)]));
        Assert.Null(DriveEject.Target([Node(@"SCSI\DISK"), Node(@"PCI\CONTROLLER"), Node(@"ACPI\ROOT")]));
        Assert.Null(DriveEject.Target([]));
    }

    [Fact]
    public void TheProgramsThatRefusedAreNamedOnceEach()
    {
        var devices = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase) { @"USB\STICK", @"USBSTOR\DISK" };
        RemovalRefusal[] log =
        [
            new(4, "System", @"USBSTOR\DISK"),
            new(812, @"\Device\HarddiskVolume3\Program Files\Word\WINWORD.EXE", @"usbstor\disk"),
            new(813, @"\Device\HarddiskVolume3\Program Files\Word\WINWORD.EXE", @"USBSTOR\DISK"),
            new(900, @"\Device\HarddiskVolume3\Windows\notepad.exe", @"USBSTOR\ANOTHER"),
            new(901, @"\Device\HarddiskVolume3\Tools\player.exe", @"USB\STICK"),
        ];

        Assert.Equal(["Word", "player"], DriveEject.Holders(log, devices, pid => pid is 812 or 813 ? "Word" : null));
    }

    [Fact]
    public void WindowsItselfIsNotAProgramToClose()
        => Assert.Empty(DriveEject.Holders([new(4, "System", @"USB\STICK")], new HashSet<string> { @"USB\STICK" }, _ => null));
}
