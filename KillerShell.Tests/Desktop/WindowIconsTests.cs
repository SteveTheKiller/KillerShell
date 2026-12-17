using System;
using System.Threading;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>The taskbar's icon thread keeps answering after one lookup goes wrong.</summary>
public sealed class WindowIconsTests
{
    [Fact]
    public void AFailedLookupNeverStopsTheNextOne()
    {
        using var icons = new WindowIcons();
        using var answered = new ManualResetEventSlim();
        icons.Ask(IntPtr.Zero, TaskApp.Unknown, 16, _ => throw new InvalidOperationException("a broken window"));
        icons.Ask(IntPtr.Zero, TaskApp.Unknown, 16, _ => answered.Set());
        Assert.True(answered.Wait(TimeSpan.FromSeconds(10)));
    }
}
