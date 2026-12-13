using System;
using Xunit;

namespace KillerShell.Tests.Safety;

/// <summary>A test that changes this computer's own Windows settings and puts them back.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ChangesWindowsFactAttribute : FactAttribute
{
    public ChangesWindowsFactAttribute() => Skip = ChangesWindows.Allowed ? null : "Changes Windows settings, so it runs only on a test VM.";
}

/// <summary>
/// True only where KILLERSHELL_CHANGE_WINDOWS names the computer, which is set on a test VM and nowhere else. Apart from
/// the attribute, because the process a scenario runs in has no xunit.core.
/// </summary>
internal static class ChangesWindows
{
    internal static bool Allowed
        => !string.Equals(Environment.MachineName, "SHREDDER", StringComparison.OrdinalIgnoreCase)
           && string.Equals(Environment.GetEnvironmentVariable("KILLERSHELL_CHANGE_WINDOWS"), Environment.MachineName, StringComparison.OrdinalIgnoreCase);
}
