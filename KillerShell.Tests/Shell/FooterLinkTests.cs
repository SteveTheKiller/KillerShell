using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace KillerShell.Tests.Shell;

/// <summary>
/// The footer's version, PORTABLE and copyright links. The markup compiler drops an attached Click
/// written in XAML without an error, which left PORTABLE lighting up under the pointer and doing nothing,
/// so the clicks are wired in MainWindow's constructor.
/// </summary>
public sealed class FooterLinkTests
{
    private static string Source(string path, [CallerFilePath] string here = "")
        => File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", path));

    [Fact]
    public void NoLinkClickIsWrittenInMarkupWhereTheCompilerDropsIt()
    {
        // The comments may name the trap; only an attribute on an element falls into it.
        string markup = Regex.Replace(Source(@"Shell\MainWindow.xaml"), "<!--.*?-->", "", RegexOptions.Singleline);
        Assert.DoesNotContain("FooterLink.Click=", markup);
    }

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
