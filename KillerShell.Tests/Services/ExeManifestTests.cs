using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>What KillerShell.exe tells Windows about itself, read from the built exe.</summary>
public sealed class ExeManifestTests
{
    private static readonly XDocument Manifest = Read(typeof(SavedWindowBounds).Assembly.Location);

    private static XElement The(string name) => Manifest.Descendants().Single(element => element.Name.LocalName == name);

    [Fact]
    public void ItsWindowsAreDrawnAtEachMonitorsOwnScale()
    {
        Assert.Equal("PerMonitorV2, PerMonitor", The("dpiAwareness").Value);
        Assert.Equal("true/PM", The("dpiAware").Value);
        Assert.Contains(Manifest.Descendants(), element => element.Name.LocalName == "supportedOS"
            && (string?)element.Attribute("Id") == "{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}");
    }

    [Fact]
    public void ItKeepsItsPackageIdentity()
        => Assert.Equal("KillerShell", (string?)The("msix").Attribute("packageName"));

    private static XDocument Read(string exe)
    {
        IntPtr module = LoadLibraryEx(exe, IntPtr.Zero, 0x22);   // as data only
        Assert.NotEqual(IntPtr.Zero, module);
        try
        {
            IntPtr found = FindResource(module, new IntPtr(1), new IntPtr(24));   // the manifest
            Assert.NotEqual(IntPtr.Zero, found);
            var bytes = new byte[SizeofResource(module, found)];
            Marshal.Copy(LockResource(LoadResource(module, found)), bytes, 0, bytes.Length);
            using var stream = new MemoryStream(bytes);
            return XDocument.Load(stream);
        }
        finally { FreeLibrary(module); }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);
    [DllImport("kernel32.dll")] private static extern uint SizeofResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll")] private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll")] private static extern IntPtr LockResource(IntPtr data);
    [DllImport("kernel32.dll")] private static extern bool FreeLibrary(IntPtr module);
}
