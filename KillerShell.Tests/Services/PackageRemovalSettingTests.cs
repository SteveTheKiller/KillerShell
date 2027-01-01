using System;
using System.Collections.Generic;
using KillerShell.Services;
using Microsoft.Win32;
using Xunit;

namespace KillerShell.Tests.Services;

// An uninstall for all users keeps each user's settings, and among them the note that the Windows package is registered.
// With that note left, the same version installed again never registered it. The settings here are a key of the test's
// own, and the step that would remove the package is only written down.
public sealed class PackageRemovalSettingTests : IDisposable
{
    private readonly string _path = @"Software\KillerShell.Tests." + Guid.NewGuid().ToString("N");

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_path, throwOnMissingSubKey: false);

    [Fact]
    public void RemovingThePackageForgetsThatItWasRegistered()
    {
        var steps = new List<string>();
        using (var settings = Registry.CurrentUser.CreateSubKey(_path))
        {
            settings.SetValue("PackageIdentityVersion", @"1.8.3.0|C:\App");
            settings.SetValue("Theme", "Decay");
            PackageIdentity.Remove([11, 22], settings, steps.Add);
            Assert.Equal(["Theme"], settings.GetValueNames());
        }
        string step = Assert.Single(steps);
        Assert.StartsWith("Wait-Process -Id 11,22 ", step);
        Assert.Contains("Remove-AppxPackage", step);
    }

    // An uninstall for one user has taken all the settings by then.
    [Fact]
    public void WithoutSettingsThePackageStillGoes()
    {
        var steps = new List<string>();
        PackageIdentity.Remove([11], null, steps.Add);
        Assert.Single(steps);
    }
}
