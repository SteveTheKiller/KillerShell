using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>The Wi-Fi and Bluetooth pages read Windows' own radios. Reading changes nothing, so it runs on any PC,
/// with or without the hardware: a PC without a radio reads as having none, never as a failure.</summary>
public sealed class WindowsRadiosTests
{
    [Fact]
    public void WifiReadsWithoutFailing() => new WindowsWifi().Read();

    [Fact]
    public void BluetoothReadsWithoutFailing() => new WindowsBluetooth().Read(false);
}
