using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>What the Windows Update and Bluetooth pages work out about each thing they list.</summary>
public sealed class SettingsKindsTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>Reads what this PC already knows, with no connection, and changes nothing. No names go into the output.</summary>
    [Fact]
    public void ThisPcsUpdatesAndDevicesTellWhatTheyAre()
    {
        dynamic searcher = ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session", true))!).CreateUpdateSearcher();
        searcher.Online = false;
        var kinds = new System.Collections.Generic.List<PcUpdateKind>();
        foreach (dynamic update in searcher.Search("IsInstalled=1").Updates) kinds.Add(WindowsUpdates.Kind(update));
        output.WriteLine("installed updates: " + string.Join(", ", kinds.GroupBy(kind => kind).Select(same => $"{same.Key} {same.Count()}")));
        if (kinds.Count > 0) Assert.Contains(kinds, kind => kind != PcUpdateKind.Other);

        var time = System.Diagnostics.Stopwatch.StartNew();
        var bluetooth = new WindowsBluetooth().Read(look: false);
        output.WriteLine($"Bluetooth in {time.ElapsedMilliseconds} ms, on:{bluetooth.On}, paired: " + string.Join(", ", bluetooth.Devices.GroupBy(one => one.Kind).Select(same => $"{same.Key} {same.Count()}"))
            + $", with a mark {bluetooth.Devices.Count(one => one.Mark.Length > 0)}, pairings {bluetooth.Devices.Sum(one => one.Ids.Count)}");
    }

    // Microsoft's own numbers, the same in every language.
    private const string Security = "0fa1201d-4330-4fa8-8ae9-b877473b6441", Definitions = "E0789628-CE08-4437-BE74-2495B842F43B", Plain = "cd5ffd1e-e932-4e3a-bf74-18bf0b1bbd83",
        Drivers = "ebfc1fc5-71a4-4f7b-9aca-3b9a503104a0", Windows11 = "72e7624a-5b00-45d2-b92f-e561c0a6a160", WindowsFamily = "6964aab4-c5b5-43bd-a17d-ffb4346a8e1d",
        VisualStudio = "6e91d579-17d2-4d5f-852f-982e4ee6401b", Microsoft = "56309036-4c77-4dd9-951a-99ee9c246a94";

    [Theory]
    [InlineData(PcUpdateKind.Security, 1, Security + "," + Windows11 + "," + WindowsFamily + "," + Microsoft)]
    [InlineData(PcUpdateKind.Security, 1, Definitions + "," + WindowsFamily)]   // the virus definitions, with the number written large
    [InlineData(PcUpdateKind.Security, 1, Security + "," + VisualStudio)]
    [InlineData(PcUpdateKind.Windows, 1, Plain + "," + Windows11 + "," + WindowsFamily + "," + Microsoft)]
    [InlineData(PcUpdateKind.Other, 1, Plain + "," + VisualStudio + "," + Microsoft)]
    [InlineData(PcUpdateKind.Other, 1, "")]
    [InlineData(PcUpdateKind.Driver, 1, Drivers)]
    [InlineData(PcUpdateKind.Driver, 2, "")]   // Windows calls it a driver without saying so in a category
    [InlineData(PcUpdateKind.Driver, 2, Security)]
    public void AnUpdateIsWhatItsCategoriesSay(object kind, int type, string categories)
        => Assert.Equal((PcUpdateKind)kind, WindowsUpdates.KindOf(type, categories.Split(',')));

    [Theory]
    [InlineData("f6ce46c1-971c-43f9-a2aa-783df125f003 d 43", false, 43)]
    [InlineData("f6ce46c1-971c-43f9-a2aa-783df125f003 i 0", true, 0)]
    public void AnInstallTellsHowFarItIs(string line, bool installing, int percent)
        => Assert.Equal(new UpdateStep("f6ce46c1-971c-43f9-a2aa-783df125f003", installing, percent), WindowsUpdates.Step(line));

    [Theory]
    [InlineData("")]
    [InlineData("f6ce46c1-971c-43f9-a2aa-783df125f003 d")]
    [InlineData("f6ce46c1-971c-43f9-a2aa-783df125f003 d 101")]
    [InlineData("f6ce46c1-971c-43f9-a2aa-783df125f003 x 5")]
    [InlineData("an update d 5")]
    public void AnythingElseTellsNothing(string line) => Assert.Null(WindowsUpdates.Step(line));

    [Fact]
    public void AScriptTellsThroughThePipeItWasGiven()
    {
        var told = new ConcurrentQueue<string>();
        using (var pipe = new ProgressPipe(told.Enqueue))
        {
            Assert.True(AdminTask.RunAsUser(ProgressPipe.Open(pipe.Name) + "Say 'one';Say 'two'"));
            Assert.True(SpinWait.SpinUntil(() => told.Count == 2, 5000));
        }
        Assert.Equal(["one", "two"], told);
    }

    [Fact]
    public void AScriptWithoutAPipeRunsAllTheSame() => Assert.True(AdminTask.RunAsUser(ProgressPipe.Open("KillerShell-nobody-listens", 50) + "Say 'one'"));

    private static BluetoothDevice Paired(string id, string name, bool connected = false) => new(id, name, true, connected);

    // Windows keeps a pairing for every Bluetooth adapter the PC has had: Bluetooth#Bluetooth<adapter>-<device>.
    private const string Old = "Bluetooth#Bluetoothaa:00:00:00:00:01-", New = "Bluetooth#Bluetoothaa:00:00:00:00:02-", Low = "BluetoothLE#BluetoothLEaa:00:00:00:00:02-";

    [Fact]
    public void ADevicePairedWithTwoAdaptersIsOne()
    {
        var one = Assert.Single(BluetoothDevice.Each([Paired(Old + "02:00:00:00:00:10", "Headset"), Paired(New + "02:00:00:00:00:10", "Headset", connected: true), Paired(Low + "02:00:00:00:00:10", "Headset")]));
        Assert.True(one.Connected);
        Assert.Equal([Old + "02:00:00:00:00:10", New + "02:00:00:00:00:10", Low + "02:00:00:00:00:10"], one.Ids.OrderBy(id => id.Contains("LE#")).ThenBy(id => id));
        Assert.Equal("", one.Mark);
    }

    [Fact]
    public void TwoDevicesOfOneNameAreToldApart()
    {
        var both = BluetoothDevice.Each([Paired(New + "02:00:00:00:00:10", "Headset"), Paired(New + "02:00:00:00:00:11", "Headset"), Paired(New + "02:00:00:00:00:12", "Mouse")]);
        Assert.Equal(["02:00:00:00:00:10", "02:00:00:00:00:11", ""], both.Select(one => one.Mark));
    }

    [Fact]
    public void AnIdWithoutAnAddressIsADeviceOfItsOwn()
        => Assert.Equal(2, BluetoothDevice.Each([Paired("hp", "Headphones"), Paired("sp", "Speaker")]).Count);

    [Theory]
    [InlineData(4, 1, 0, 0, BluetoothKind.Headphones)]
    [InlineData(4, 6, 0, 0, BluetoothKind.Headphones)]
    [InlineData(4, 5, 0, 0, BluetoothKind.Speaker)]
    [InlineData(5, 16, 0, 0, BluetoothKind.Keyboard)]
    [InlineData(5, 32, 0, 0, BluetoothKind.Mouse)]
    [InlineData(5, 48, 0, 0, BluetoothKind.Keyboard)]   // a keyboard with a touchpad
    [InlineData(5, 2, 0, 0, BluetoothKind.Gamepad)]
    [InlineData(2, 3, 0, 0, BluetoothKind.Phone)]
    [InlineData(1, 3, 0, 0, BluetoothKind.Computer)]
    [InlineData(6, 32, 0, 0, BluetoothKind.Printer)]
    [InlineData(0, 0, 15, 1, BluetoothKind.Keyboard)]
    [InlineData(0, 0, 15, 2, BluetoothKind.Mouse)]
    [InlineData(0, 0, 15, 4, BluetoothKind.Gamepad)]
    [InlineData(0, 0, 1, 0, BluetoothKind.Phone)]
    [InlineData(0, 0, 0, 0, BluetoothKind.Other)]
    [InlineData(31, 0, 0, 0, BluetoothKind.Other)]
    public void ADeviceIsWhatItSaysItIs(int major, int minor, int look, int kindOfLook, object kind)
        => Assert.Equal((BluetoothKind)kind, BluetoothDevice.KindOf(major, minor, look, kindOfLook));
}
