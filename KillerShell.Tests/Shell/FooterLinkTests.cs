using System;
using System.IO;
using System.Runtime.CompilerServices;
using Xunit;

namespace KillerShell.Tests.Shell;

/// <summary>
/// The footer's version, PORTABLE and copyright links. The first two are wired in MainWindow's constructor
/// to FooterLink.Click, which the mouse, Enter, Space and a screen reader all raise.
/// </summary>
public sealed class FooterLinkTests
{
    private static string Source(string path, [CallerFilePath] string here = "")
        => File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", path));

    [Theory]
    [InlineData("VersionLabel", "VersionLabel_Click")]
    [InlineData("PortableBadge", "Install_Click")]
    public void EachFooterLinkIsWiredToItsClick(string link, string handler)
        => Assert.Contains($"FooterLink.AddClickHandler({link}, {handler});", Source(@"Shell\MainWindow.xaml.cs"));

    [Fact]
    public void EveryFooterLinkReadsAsALinkToAScreenReader()
    {
        string markup = Source(@"Shell\MainWindow.xaml");
        foreach (string name in new[] { "VersionLabel", "PortableBadge", "FooterCopyright" })
            Assert.Matches($"<kfc:LinkText x:Name=\"{name}\"", markup);
    }
}
