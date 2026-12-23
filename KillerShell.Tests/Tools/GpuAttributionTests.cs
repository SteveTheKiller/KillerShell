using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Controls;
using KillerShell.Services;
using KillerShell.Tests.Terminal;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

public sealed class GpuAttributionTests
{
    [Fact]
    public Task ReversedCounterOrderDoesNotAssignReadingsToNamedAdapters()
        => RuntimeComponentProcess.Run(nameof(GpuAttributionScenario));

    [Fact]
    public Task SoftwareRendererCountersGetNoCard()
        => RuntimeComponentProcess.Run(nameof(SoftwareGpuCountersScenario));

    [Theory]
    [InlineData(0u, 0x230bu, true)]    // a Radeon with the screens on it: render, display, start screen
    [InlineData(0u, 0x101u, true)]     // a card that only renders, such as the second one in a laptop
    [InlineData(1u, 0x103u, true)]     // remote
    [InlineData(0u, null, true)]       // Windows doesn't say
    [InlineData(2u, 0x105u, false)]    // software: Microsoft Basic Render Driver
    [InlineData(3u, null, false)]
    [InlineData(0u, 0x42u, false)]     // a display that isn't on a card, which Remote Desktop adds under the card's name
    [InlineData(0u, 0x43u, false)]
    public void OnlyGraphicsCardsAreListed(uint flags, uint? type, bool listed)
        => Assert.Equal(listed, PerformanceGpuAdapterService.IsGraphicsCard(flags, type));

    [Fact]
    public void TheSoftwareRendererIsReadApartFromTheGraphicsCards()
    {
        // Every Windows PC has Microsoft Basic Render Driver.
        var (names, others) = PerformanceGpuAdapterService.ReadAdapters(default);
        Assert.NotEmpty(others);
        Assert.All(others, luid => Assert.Matches("^0x[0-9a-f]{8}_0x[0-9a-f]{8}$", luid));
        Assert.DoesNotContain(others, names.ContainsKey);

        // Windows' graphics kernel answers for it too, and calls it software.
        const uint SoftwareDevice = 4;
        Assert.Contains(others, luid => PerformanceGpuAdapterService.AdapterType(Convert.ToUInt32(luid.Substring(13), 16), Convert.ToInt32(luid.Substring(2, 8), 16)) is { } type && (type & SoftwareDevice) != 0);
        Assert.Null(PerformanceGpuAdapterService.AdapterType(0xFFFFFFF0, -1));
    }
}

public static class SoftwareGpuCountersScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        var control = new PerformanceMonitorControl(_ => Task.FromResult(PerformanceHardwareInfo.Empty));
        try
        {
            const string real = "0x00000000_0x0000d99d", software = "0x00000000_0x0001314c", unknown = "0x00000000_0x00000abc";
            var hardware = new PerformanceHardwareInfo("CPU", "RAM", "GPU", "Network", 8, 1, 1, 1000,
                [], ["Adapter"], [], new Dictionary<string, string> { [real] = "Adapter" }, [software]);
            typeof(PerformanceMonitorControl).GetMethod("BuildTiles", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(control, new object[] { hardware });
            var live = (IDictionary)GpuAttributionScenario.Field(control, "_gpuCounterTiles");

            // Counter names spell the LUID in capitals. A counter no adapter explains still shows.
            var values = new Dictionary<string, double>
            { [real] = 10, ["0x00000000_0x0001314C"] = 90, [unknown] = 5 };
            control.PublishGpuSamples(values.Keys, values, values, values);
            Assert.Equal(new[] { unknown, real }, live.Keys.Cast<string>().OrderBy(k => k, StringComparer.Ordinal));
            Assert.Equal("10%", Summary(control));

            // With only the software renderer, the page has no GPU reading to show.
            values = new Dictionary<string, double> { [software] = 90 };
            control.PublishGpuSamples(values.Keys, values, values, values);
            Assert.Empty(live);
            Assert.Equal("-", Summary(control));
        }
        finally { control.Shutdown(); app.Shutdown(); }
    }

    /// <summary>The GPU box at the top of the page. Its number and unit are two runs, and
    /// TextBlock.Text doesn't follow them, so the runs are read.</summary>
    internal static string Summary(PerformanceMonitorControl control)
    {
        typeof(PerformanceMonitorControl).GetMethod("UpdateSummary", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(control, null);
        var value = (TextBlock)GpuAttributionScenario.Field(GpuAttributionScenario.Field(control, "_sumGpu"), "Value");
        return string.Concat(value.Inlines.OfType<System.Windows.Documents.Run>().Select(run => run.Text)).Replace(" ", "");
    }
}

public static class GpuAttributionScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        var control = new PerformanceMonitorControl(_ => Task.FromResult(PerformanceHardwareInfo.Empty));
        try
        {
            var hardware = new PerformanceHardwareInfo("CPU", "RAM", "GPU", "Network", 8, 1, 1, 1000,
                [], ["Adapter B", "Adapter A"], []);
            typeof(PerformanceMonitorControl).GetMethod("BuildTiles", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(control, new object[] { hardware });
            var values = new Dictionary<string, double> { ["0x0_0xA"] = 90, ["0x0_0xB"] = 10 };
            control.PublishGpuSamples(values.Keys, values, values, values);

            var named = ((IEnumerable)Field(control, "_gpuTiles")).Cast<object>().ToArray();
            Assert.Equal(new[] { "Adapter B", "Adapter A" }, named.Select(t => (string)Field(t, "Description")));
            Assert.All(named, tile => Assert.Equal("-", ((TextBlock)Field(tile, "TileSummaryText")).Text));

            var live = (IDictionary)Field(control, "_gpuCounterTiles");
            object firstA = live["0x0_0xA"]!, firstB = live["0x0_0xB"]!;
            Assert.Equal(90d, Field(firstA, "Primary"));
            Assert.Equal(10d, Field(firstB, "Primary"));
            Assert.Equal("LUID 0x0_0xA", Field(firstA, "Description"));
            Assert.Equal("LUID 0x0_0xB", Field(firstB, "Description"));
            object cpu = Field(control, "_cpuTile");

            var reversed = new Dictionary<string, double> { ["0x0_0xB"] = 25, ["0x0_0xA"] = 75 };
            control.PublishGpuSamples(reversed.Keys, reversed, reversed, reversed);
            Assert.Same(firstA, live["0x0_0xA"]);
            Assert.Same(firstB, live["0x0_0xB"]);
            Assert.Equal(75d, Field(firstA, "Primary"));
            Assert.Equal(25d, Field(firstB, "Primary"));

            var remaining = new Dictionary<string, double> { ["0x0_0xB"] = 40 };
            control.PublishGpuSamples(remaining.Keys, remaining, remaining, remaining);
            Assert.False(live.Contains("0x0_0xA"));
            Assert.Same(firstB, live["0x0_0xB"]);
            Assert.Equal(40d, Field(firstB, "Primary"));
            control.PublishGpuSamples(values.Keys, values, values, values);
            Assert.NotSame(firstA, live["0x0_0xA"]);
            Assert.Same(firstB, live["0x0_0xB"]);
            Assert.Same(cpu, Field(control, "_cpuTile"));
            Assert.All(named, tile => Assert.Equal("-", ((TextBlock)Field(tile, "TileSummaryText")).Text));

            var empty = new Dictionary<string, double>();
            control.PublishGpuSamples(empty.Keys, empty, empty, empty);
            Assert.Empty(live);
            Assert.Equal("-", SoftwareGpuCountersScenario.Summary(control));
        }
        finally { control.Shutdown(); app.Shutdown(); }
    }

    internal static object Field(object value, string name)
        => value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(value)!;
}
