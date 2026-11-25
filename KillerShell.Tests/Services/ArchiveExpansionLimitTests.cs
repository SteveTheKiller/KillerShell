using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class ArchiveExpansionLimitTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ks-bomb-" + Guid.NewGuid().ToString("N"));

    public ArchiveExpansionLimitTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private string Zip(string name, int zeroBytes)
    {
        string path = Path.Combine(_dir, name);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var s = zip.CreateEntry("payload.bin", CompressionLevel.Optimal).Open();
            s.Write(new byte[zeroBytes], 0, zeroBytes);
        }
        return path;
    }

    [Fact]
    public void ExtractAllStopsAHighlyCompressedBomb()
    {
        string zip = Zip("bomb.zip", 4 * 1024 * 1024);
        string dest = Path.Combine(_dir, "out");
        var limits = new ArchiveProvider.ExtractionLimits(maxTotalBytes: long.MaxValue, maxRatio: 100, ratioFloorBytes: 1024 * 1024);

        bool ok = ArchiveProvider.ExtractAll(zip, dest, CancellationToken.None, out string? error, limits: limits);

        Assert.False(ok);
        Assert.Contains("extraction limit", error);
        Assert.False(File.Exists(Path.Combine(dest, "payload.bin")), "The partial output was left behind.");
    }

    [Fact]
    public void ExtractAllStopsAtTheTotalCap()
    {
        string zip = Zip("big.zip", 2 * 1024 * 1024);
        string dest = Path.Combine(_dir, "out");
        var limits = new ArchiveProvider.ExtractionLimits(maxTotalBytes: 1024 * 1024, maxRatio: long.MaxValue, ratioFloorBytes: 0);

        bool ok = ArchiveProvider.ExtractAll(zip, dest, CancellationToken.None, out string? error, limits: limits);

        Assert.False(ok);
        Assert.Contains("extraction limit", error);
    }

    [Fact]
    public void ExtractAllWithinTheLimitsSucceeds()
    {
        string zip = Zip("small.zip", 512 * 1024);
        string dest = Path.Combine(_dir, "out");
        var limits = new ArchiveProvider.ExtractionLimits(maxTotalBytes: 1024 * 1024, maxRatio: 100, ratioFloorBytes: 1024 * 1024);

        bool ok = ArchiveProvider.ExtractAll(zip, dest, CancellationToken.None, out string? error, limits: limits);

        Assert.True(ok, error);
        Assert.Equal(512 * 1024, new FileInfo(Path.Combine(dest, "payload.bin")).Length);
    }
}
