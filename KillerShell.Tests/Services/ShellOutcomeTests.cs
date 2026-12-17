using System;
using System.IO;
using System.Runtime.InteropServices;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>A move Windows renamed on a clash says where the item really went.</summary>
public sealed class ShellOutcomeTests
{
    [Fact]
    public void AMovedItemReportsTheNameWindowsGaveIt()
    {
        string folder = Path.Combine(Path.GetTempPath(), "KillerShell-outcome-" + Guid.NewGuid().ToString("N"));
        string made = Path.Combine(folder, "taken (3).txt");
        Directory.CreateDirectory(folder);
        File.WriteAllText(made, "old");
        var item = ShellItems.At(made)!;
        IntPtr pointer = Marshal.GetIUnknownForObject(item);
        try
        {
            var outcome = new ShellOperation.Outcome();
            outcome.PostMoveItem(0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, pointer);
            Assert.True(outcome.Done);
            Assert.Equal(made, outcome.Made, StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            Marshal.Release(pointer);
            Marshal.ReleaseComObject(item);
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void AFailedMoveMadeNothing()
    {
        var outcome = new ShellOperation.Outcome();
        outcome.PostMoveItem(0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, unchecked((int)0x80070005), IntPtr.Zero);
        Assert.Null(outcome.Made);
    }
}
