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
/// True only on a computer marked for tests (TestMachine.cs) where KILLERSHELL_CHANGE_WINDOWS also names it. Apart from
/// the attribute, because the process a scenario runs in has no xunit.core.
/// </summary>
internal static class ChangesWindows
{
    internal static bool Allowed
        => MayChange(TestMachine.IsMarked, Environment.MachineName, Environment.GetEnvironmentVariable("KILLERSHELL_CHANGE_WINDOWS"));

    internal static bool MayChange(bool marked, string machine, string? acknowledged)
        => marked && machine.Length > 0 && string.Equals(acknowledged, machine, StringComparison.OrdinalIgnoreCase);
}
