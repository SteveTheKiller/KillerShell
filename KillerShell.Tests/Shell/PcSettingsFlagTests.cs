using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Shell;

public sealed class PcSettingsFlagTests
{
    [Theory]
    [InlineData("KillerShell.exe --pcsettings", "")]
    [InlineData("KillerShell.exe --new-window --PCSETTINGS:power", "power")]
    [InlineData("KillerShell.exe --pcsettings:", "")]
    [InlineData("KillerShell.exe --pcsettingsx", null)]
    [InlineData("KillerShell.exe --settings", null)]
    public void TheFlagNamesThePageToOpen(string line, string? page)
        => Assert.Equal(page, MainWindow.PcSettingsPage(line.Split(' ')));

    [Theory]
    [InlineData("KillerShell.exe --settings", "")]
    [InlineData("KillerShell.exe --new-window --settings:taskbar", "taskbar")]
    [InlineData("KillerShell.exe --settingsx", null)]
    [InlineData("KillerShell.exe --pcsettings:power", null)]
    public void TheFlagNamesTheAppSettingsTabToOpen(string line, string? tab)
        => Assert.Equal(tab, MainWindow.AppSettingsTab(line.Split(' ')));
}
