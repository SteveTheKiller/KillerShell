using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>What the taskbar's sound, network and battery buttons show and say.</summary>
public sealed class TrayLookTests
{
    /// <summary>Each text is its own key, so a test can tell which one was picked.</summary>
    private static string Key(string key) => key switch
    {
        "Str_Tray_Volume" => "Volume {0}%",
        "Str_Tray_Battery" => "Battery {0}%",
        "Str_Tray_TimeLeft" => "{0} left",
        _ => key.Replace("Str_Tray_", ""),
    };

    [Theory]
    [InlineData(100, 0xE995)]
    [InlineData(67, 0xE995)]
    [InlineData(66, 0xE994)]
    [InlineData(34, 0xE994)]
    [InlineData(33, 0xE993)]
    [InlineData(1, 0xE993)]
    [InlineData(0, 0xE992)]
    public void TheSpeakerHasMoreWavesTheLouderItIs(int percent, int glyph)
    {
        var sound = new SoundState("Speakers", percent, false);
        Assert.Equal(glyph, TrayLook.Glyph(sound));
        Assert.Equal($"Volume {percent}%", TrayLook.Words(sound, Key));
    }

    [Fact]
    public void MutedAndMissingSpeakersAreCrossedOut()
    {
        Assert.Equal((0xE74F, "Muted"), (TrayLook.Glyph(new SoundState("Speakers", 80, true)), TrayLook.Words(new SoundState("Speakers", 80, true), Key)));
        Assert.Equal((0xE74F, "NoDevice"), (TrayLook.Glyph(SoundState.None), TrayLook.Words(SoundState.None, Key)));
    }

    [Theory]
    [InlineData("Wired", true, 0xE839, "Online")]
    [InlineData("Wireless", true, 0xE701, "Online")]
    [InlineData("Wired", false, 0xE839, "NoInternet")]
    [InlineData("Wireless", false, 0xE701, "NoInternet")]
    [InlineData("None", false, 0xF384, "Offline")]
    [InlineData("None", true, 0xF384, "Offline")]
    public void TheNetworkSaysHowItIsConnected(string kind, bool internet, int glyph, string words)
    {
        var network = new NetworkState((NetworkKind)System.Enum.Parse(typeof(NetworkKind), kind), internet, "Home");
        Assert.Equal((glyph, words), (TrayLook.Glyph(network), TrayLook.Words(network, Key)));
    }

    // Windows' own answer: the power line, the battery's flags, its percentage and the seconds left.
    [Theory]
    [InlineData(1, 128, 255, -1)]   // no battery
    [InlineData(1, 255, 255, -1)]   // it can't tell
    [InlineData(0, 1, 255, 600)]    // a battery with no level to show
    public void WithoutABatteryThereIsNothingToShow(int line, int flags, int percent, int seconds)
        => Assert.Null(BatteryState.From((byte)line, (byte)flags, (byte)percent, seconds));

    [Theory]
    [InlineData(0, 1, 80, 8100, 0xE858, "2:15 left", false)]
    [InlineData(0, 1, 80, -1, 0xE858, "", false)]
    [InlineData(1, 9, 80, -1, 0xE862, "Charging", false)]
    [InlineData(1, 1, 100, -1, 0xE83E, "PluggedIn", false)]
    [InlineData(0, 1, 100, 60, 0xE83F, "0:01 left", false)]
    [InlineData(0, 4, 10, 540, 0xE851, "0:09 left", true)]
    [InlineData(1, 12, 10, -1, 0xE85B, "Charging", false)]
    [InlineData(0, 2, 11, 540, 0xE851, "0:09 left", false)]
    [InlineData(0, 4, 0, 0, 0xE850, "", true)]
    public void TheBatterySaysItsLevelAndHowLongIsLeft(int line, int flags, int percent, int seconds, int glyph, string detail, bool low)
    {
        var battery = BatteryState.From((byte)line, (byte)flags, (byte)percent, seconds)!;
        Assert.Equal((glyph, detail, low), (TrayLook.Glyph(battery), TrayLook.Detail(battery, Key), battery.Low));
        Assert.Equal($"Battery {percent}%", TrayLook.Words(battery, Key));
    }

    [Theory]
    [InlineData(40, 2, 42)]
    [InlineData(99, 2, 100)]
    [InlineData(1, -2, 0)]
    public void TheWheelStopsAtSilentAndFull(int percent, int by, int then) => Assert.Equal(then, TrayLook.Step(percent, by));

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("1", true)]
    [InlineData("0", false)]
    public void TheButtonsAreThereUntilTurnedOff(string? saved, bool shown) => Assert.Equal(shown, TrayLook.Shown(saved));

    // Pinned icons are the same kind of button as the arrow, and hold a picture instead of its symbol.
    [Theory]
    [InlineData("", true)]   // Windows 11, closed and open
    [InlineData("", true)]
    [InlineData("", false)]
    [InlineData("OneDrive", false)]
    [InlineData("", false)]
    public void OnlyTheArrowOpensTheHiddenIcons(string symbol, bool arrow) => Assert.Equal(arrow, HiddenIcons.IsArrow(symbol));
}
