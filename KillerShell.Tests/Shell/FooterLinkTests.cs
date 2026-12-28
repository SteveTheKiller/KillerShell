using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using KillerFamily.Controls;
using Xunit;

namespace KillerShell.Tests.Terminal
{
    /// <summary>The footer's right end, as the kit builds it.</summary>
    public static class FooterCornerScenario
    {
        public static void Run()
        {
            var corner = new FooterCorner();
            foreach (var link in new[] { corner.VersionText, corner.PortableText, corner.Copyright })
                Assert.Equal(AutomationControlType.Hyperlink, UIElementAutomationPeer.CreatePeerForElement(link).GetAutomationControlType());
            // The English line keeps its own order in a right-to-left language, so its sign stays in front.
            Assert.Equal(FlowDirection.LeftToRight, corner.Copyright.FlowDirection);
        }
    }
}

namespace KillerShell.Tests.Shell
{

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
    public Task EveryFooterLinkReadsAsALinkToAScreenReader() => Terminal.RuntimeComponentProcess.Run(nameof(Terminal.FooterCornerScenario));
}
}
