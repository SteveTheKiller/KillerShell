using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class NetworkPlacesTests
{
    // Windows keeps network places (Explorer's "Network locations") in the Network Shortcuts
    // folder: each is a folder holding target.lnk, and older ones are a bare .lnk. Only places
    // that point at a share are listed; web and FTP places have no folder to open.
    [Fact]
    public void ListsEveryShareSortedByNameAndSkipsWhatIsNotAShare()
    {
        string root = Path.Combine(Path.GetTempPath(), "KillerShell-places-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string Place(string name, string? target)
            {
                string dir = Path.Combine(root, name);
                Directory.CreateDirectory(dir);
                string lnk = Path.Combine(dir, "target.lnk");
                if (target != null) File.WriteAllText(lnk, "");
                return lnk;
            }
            var targets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [Place("Office Share", "")] = @"\\fileserver\office\",
                [Place("Web Docs", "")] = "ftp://example.test/docs",
                [Place("Long Path", "")] = @"\\?\C:\Windows",
                [Path.Combine(root, "NAS.lnk")] = @"\\nas\media",
                [Place("Duplicate Office", "")] = @"\\FILESERVER\office",
            };
            File.WriteAllText(Path.Combine(root, "NAS.lnk"), "");
            Place("No Link", null);
            File.WriteAllText(Path.Combine(root, "desktop.ini"), "");

            var places = NetworkPlaces.Read(root, lnk => targets.TryGetValue(lnk, out var t) ? t : null);

            Assert.Equal(new[] { "Duplicate Office", "NAS" }, places.Select(p => p.Name).ToArray());
            Assert.Equal(new[] { @"\\FILESERVER\office", @"\\nas\media" }, places.Select(p => p.Path).ToArray());
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void AMissingFolderListsNothing()
        => Assert.Empty(NetworkPlaces.Read(Path.Combine(Path.GetTempPath(), "KillerShell-none-" + Guid.NewGuid().ToString("N")), _ => @"\\a\b"));

    [Theory]
    [InlineData(@"\\fileserver\office\docs", @"\\fileserver\office", true)]
    [InlineData(@"\\fileserver\office", @"\\fileserver\office", true)]
    [InlineData(@"\\FILESERVER\Office\docs", @"\\fileserver\office", true)]
    [InlineData(@"\\fileserver\office2", @"\\fileserver\office", false)]
    [InlineData(@"C:\office", @"\\fileserver\office", false)]
    public void APathIsInsideAPlaceOnlyAtAFolderBoundary(string path, string place, bool inside)
        => Assert.Equal(inside, NetworkPlaces.Contains(place, path));
}
