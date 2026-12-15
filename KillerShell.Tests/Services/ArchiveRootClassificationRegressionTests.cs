using System;
using System.IO;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class ArchiveRootClassificationRegressionTests
{
    [Theory]
    [InlineData("Reports.zip")]
    [InlineData("Reports.tar.gz")]
    public void ArchiveNamedDirectoryIsAnOrdinaryPath(string name)
    {
        string root = Path.Combine(Path.GetTempPath(), "ks-archive-root-" + Guid.NewGuid().ToString("N"));
        string directory = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        try
        {
            Assert.False(ArchiveProvider.TrySplit(directory, out _, out _));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
