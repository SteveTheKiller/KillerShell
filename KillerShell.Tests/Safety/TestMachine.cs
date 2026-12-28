using System;
using System.IO;

namespace KillerShell.Tests.Safety;

/// <summary>
/// Whether this computer is one that tests may change. A file says so, which somebody has to put there by hand, so every other
/// computer refuses. No test makes it, and nothing here offers another way in. Apart from the attributes, because the
/// process a scenario runs in has no xunit.core.
/// </summary>
internal static class TestMachine
{
    internal static readonly string Marker = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "killer-test-machine");

    internal static bool IsMarked => File.Exists(Marker);

    /// <summary>The first line of a test that uses this computer's own Recycle Bin, files or settings.</summary>
    internal static void Require() => Require(IsMarked);

    internal static void Require(bool marked)
    {
        if (!marked) throw new InvalidOperationException("This test changes the computer it runs on, and this one isn't marked for tests.");
    }
}
