using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Shell;

/// <summary>Asking Windows what is plugged in never throws, whatever the device layer does.</summary>
public sealed class DeviceAskTests
{
    private sealed class Broken(Exception error) : IPortableDevices
    {
        public IReadOnlyList<string> Devices() => throw error;
        public IReadOnlyList<DeviceEntry>? List(string folder) => null;
        public FileOpResult Copy(IReadOnlyList<string> sources, string target, IntPtr window) => new();
        public FileOpResult Delete(IReadOnlyList<string> paths) => new();
        public string? Rename(string path, string name) => null;
        public bool NewFolder(string folder, string name) => false;
    }

    [Fact]
    public async Task AFailingDeviceLayerAnswersNothing()
    {
        Assert.Null(await MainWindow.AskDevices(new Broken(new COMException("a phone pulled mid-question"))));
        Assert.Null(await MainWindow.AskDevices(new Broken(new System.IO.IOException("gone"))));
    }
}
