using System.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public class RemoteHostDrivesTests
{
    /// <summary>A remote desktop brings the host's drives over as \\tsclient shares. Each one is named the way
    /// Explorer names it, by its letter and the host it is on.</summary>
    [Fact]
    public void TheHostsDrivesAreNamedByLetterAndHost()
    {
        var drives = RemoteHostDrives.From("SHREDDER", [@"\\tsclient\D", @"\\TSCLIENT\C", @"\\tsclient\Media"], "{0} on {1}");
        Assert.Equal([@"\\tsclient\C", @"\\tsclient\D", @"\\tsclient\Media"], drives.Select(d => d.Path));
        Assert.Equal(["C on SHREDDER", "D on SHREDDER", "Media on SHREDDER"], drives.Select(d => d.Name));
    }

    [Fact]
    public void NoHostMeansNoDrives()
    {
        Assert.Empty(RemoteHostDrives.From("", [@"\\tsclient\C"], "{0} on {1}"));
        Assert.Empty(RemoteHostDrives.From("SHREDDER", [@"\\server\share", "junk"], "{0} on {1}"));
    }
}
