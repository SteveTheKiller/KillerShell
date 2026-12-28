using System;
using System.Reflection;
using KillerShell.Tests.Services;
using Xunit;

namespace KillerShell.Tests.Safety;

public sealed class RegistryVmBoundaryTests
{
    [Theory]
    [InlineData(nameof(RegistryEditorLogicTests.RenameKey_PreservesProtectedPermissionsAndChildren))]
    [InlineData(nameof(RegistryEditorLogicTests.RenameKey_OntoAnExistingName_ChangesNothing))]
    [InlineData(nameof(RegistryEditorLogicTests.Renames_KeepUncommonValueTypes))]
    public void NativeRegistryTestsRequireVmAdmissionAtDiscovery(string methodName)
    {
        var method = typeof(RegistryEditorLogicTests).GetMethod(methodName)!;
        var fact = Assert.Single(method.GetCustomAttributes<FactAttribute>());

        Assert.IsType<DisposableVmFactAttribute>(fact);
        if (!TestMachine.IsMarked || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KILLERSHELL_DISPOSABLE_VM")))
            Assert.False(string.IsNullOrWhiteSpace(fact.Skip));
    }

    [Theory]
    [InlineData(false, "TEST-VM", "TEST-VM", "Microsoft Corporation", "Virtual Machine")]
    [InlineData(false, "test-vm", "TEST-VM", "Microsoft Corporation", "Virtual Machine")]
    [InlineData(false, "DESKTOP-PC", "DESKTOP-PC", "To Be Filled By O.E.M.", "To Be Filled By O.E.M.")]
    [InlineData(true, "TEST-VM", null, "Microsoft Corporation", "Virtual Machine")]
    [InlineData(true, "TEST-VM", "", "Microsoft Corporation", "Virtual Machine")]
    [InlineData(true, "TEST-VM", "OTHER-VM", "Microsoft Corporation", "Virtual Machine")]
    [InlineData(true, "TEST-VM", "TEST-VM", "To Be Filled By O.E.M.", "To Be Filled By O.E.M.")]
    [InlineData(true, "TEST-VM", "TEST-VM", "Microsoft Corporation", "Surface")]
    [InlineData(true, "TEST-VM", "TEST-VM", "Other", "Virtual Machine")]
    [InlineData(true, "TEST-VM", "TEST-VM", null, "Virtual Machine")]
    [InlineData(true, "TEST-VM", "TEST-VM", "Microsoft Corporation", null)]
    [InlineData(true, "", "", "Microsoft Corporation", "Virtual Machine")]
    public void AdmissionRefusesHostsAndUnverifiedOrUnacknowledgedGuests(bool marked, string machine,
        string? acknowledgment, string? manufacturer, string? product)
    {
        Assert.False(string.IsNullOrWhiteSpace(
            DisposableVmGuard.GetRefusalReason(marked, machine, acknowledgment, manufacturer, product)));
    }

    [Theory]
    [InlineData("TEST-VM", "TEST-VM")]
    [InlineData("Test-Vm", "test-vm")]
    public void AdmissionAllowsAnAcknowledgedHyperVGuest(string machine, string acknowledgment)
    {
        Assert.Null(DisposableVmGuard.GetRefusalReason(marked: true, machine, acknowledgment,
            "Microsoft Corporation", "Virtual Machine"));
    }
}
