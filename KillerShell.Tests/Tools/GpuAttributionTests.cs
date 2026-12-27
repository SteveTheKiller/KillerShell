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

    [Fact]
    public Task ReadingsFollowACardThatGetsANewIdWhenItsDriverRestarts()
        => RuntimeComponentProcess.Run(nameof(GpuDriverRestartScenario));

    [Fact]
    public Task CountersWithoutAnAdapterAreShownOnlyForACardThatHasNoName()
        => RuntimeComponentProcess.Run(nameof(UnnamedGpuScenario));

    [Fact]
    public void AnIdIsLookedUpInWhatWindowsListsNow()
    {
        var known = PerformanceGpuAdapterService.ReadAdapters(default);
        string software = known.NoCardLuids.First();
        const string gone = "0xffffffff_0xfffffff0";

        // Windows doesn't have the second one, so it is neither a card nor something without one.
        var list = PerformanceGpuAdapterService.LookUp([software.ToUpperInvariant().Replace("0X", "0x"), gone], default);
        Assert.Equal(known.Names.Keys.OrderBy(k => k), list.Names.Keys.OrderBy(k => k));
        Assert.Contains(software, list.NoCardLuids);
        Assert.DoesNotContain(gone, list.NoCardLuids);
        Assert.Empty(list.UnnamedCards);
    }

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
        var control = new PerformanceMonitorControl(_ => Task.FromResult(PerformanceHardwareInfo.Empty),
            (_, _) => Task.FromResult(new GpuAdapterList(new Dictionary<string, string>(), [], [])));
        try
        {
            const string real = "0x00000000_0x0000d99d", software = "0x00000000_0x0001314c", unknown = "0x00000000_0x00000abc";
            var hardware = new PerformanceHardwareInfo("CPU", "RAM", "GPU", "Network", 8, 1, 1, 1000,
                [], ["Adapter"], [], new Dictionary<string, string> { [real] = "Adapter" }, [software]);
            typeof(PerformanceMonitorControl).GetMethod("BuildTiles", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(control, new object[] { hardware });
            var live = (IDictionary)GpuAttributionScenario.Field(control, "_gpuCounterTiles");

            // Counter names spell the LUID in capitals. The counters of an adapter Windows no longer has get no card.
            var values = new Dictionary<string, double>
            { [real] = 10, ["0x00000000_0x0001314C"] = 90, [unknown] = 5 };
            control.PublishGpuSamples(values.Keys, values, values, values);
            Assert.Equal(new[] { real }, live.Keys.Cast<string>());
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

/// <summary>A page on a PC with the given adapters, and what Windows says about them from then on.</summary>
internal sealed class GpuPage : IDisposable
{
    private readonly System.Windows.Application _app = RuntimeComponentProcess.StartApplication();
    internal PerformanceMonitorControl Control { get; }
    internal GpuAdapterList Windows { get; set; } = new(new Dictionary<string, string>(), [], []);
    internal int Lookups { get; private set; }
    internal IDictionary Live => (IDictionary)GpuAttributionScenario.Field(Control, "_gpuCounterTiles");

    internal GpuPage(Dictionary<string, string> adapters)
    {
        Control = new PerformanceMonitorControl(_ => Task.FromResult(PerformanceHardwareInfo.Empty),
            (_, _) => { Lookups++; return Task.FromResult(Windows); });
        typeof(PerformanceMonitorControl).GetMethod("BuildTiles", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(Control, [new PerformanceHardwareInfo("CPU", "RAM", "GPU", "Network", 8, 1, 1, 1000, [], [.. adapters.Values], [], adapters)]);
    }

    /// <summary>One second's readings.</summary>
    internal void Second(params (string luid, double value)[] readings)
    {
        var values = readings.ToDictionary(r => r.luid, r => r.value);
        Control.PublishGpuSamples(values.Keys, values, values, values);
    }

    /// <summary>The ids of the graphics cards' panels, in order.</summary>
    internal string[] Panels() => [.. ((IEnumerable)GpuAttributionScenario.Field(Control, "_panelCards")).Cast<object>()
        .Select(card => (string)GpuAttributionScenario.Field(card, "Id"))
        .Where(id => id.StartsWith("gpu:", StringComparison.Ordinal))];

    public void Dispose() { Control.Shutdown(); _app.Shutdown(); }
}

public static class GpuDriverRestartScenario
{
    public static void Run()
    {
        const string oldA = "0x00000000_0x0000d99d", oldB = "0x00000000_0x0000e000", newA = "0x00000003_0xdb4b06e6", newB = "0x00000003_0xdb4b0700";
        using var page = new GpuPage(new() { [oldA] = "Radeon", [oldB] = "Arc" });
        for (int i = 0; i < 100; i++) page.Second((oldA, 40), (oldB, 5));
        Assert.Equal(0, page.Lookups);   // nothing to look up while every reading has its card
        object radeon = page.Live[oldA]!, arc = page.Live[oldB]!;

        // The driver is still starting: the counters have the new ID, the adapter list doesn't, and the kernel already knows the card.
        page.Windows = new(new Dictionary<string, string> { [oldB] = "Arc" }, [], [newA]);
        page.Second(("0x00000003_0xDB4B06E6", 25), (oldB, 6));
        Assert.Equal(new[] { "gpu:Radeon", "gpu:Arc" }, page.Panels());

        page.Windows = new(new Dictionary<string, string> { [newA] = "Radeon", [oldB] = "Arc" }, [], []);
        for (int i = 0; i < 12; i++)
        {
            page.Second(("0x00000003_0xDB4B06E6", 25), (oldB, 6));
            Assert.Equal(new[] { "gpu:Radeon", "gpu:Arc" }, page.Panels());
        }
        Assert.Same(radeon, page.Live[newA]);   // the same card goes on, with its graphs
        Assert.Same(arc, page.Live[oldB]);
        Assert.Equal(25d, GpuAttributionScenario.Field(radeon, "Primary"));
        int lookups = page.Lookups;
        for (int i = 0; i < 100; i++) page.Second((newA, 30), (oldB, 6));
        Assert.Equal(lookups, page.Lookups);

        // It happens again, and with a card that wasn't there before.
        page.Windows = new(new Dictionary<string, string> { [newA] = "Radeon", [newB] = "Arc", ["0x00000004_0x00000001"] = "Eye" }, [], []);
        for (int i = 0; i < 3; i++) page.Second((newA, 30), (newB, 7), ("0x00000004_0x00000001", 9));
        Assert.Same(arc, page.Live[newB]);
        Assert.Equal(7d, GpuAttributionScenario.Field(arc, "Primary"));
        Assert.Equal(new[] { "gpu:Radeon", "gpu:Arc", "gpu:Eye" }, page.Panels());
        Assert.Equal(9d, GpuAttributionScenario.Field(page.Live["0x00000004_0x00000001"]!, "Primary"));
    }
}

public static class UnnamedGpuScenario
{
    public static void Run()
    {
        const string known = "0x00000000_0x0000d99d", other = "0x00000000_0x0000e000";
        using var page = new GpuPage(new() { [known] = "Radeon" });

        // Counters of an adapter that is gone never get a card, and Windows is asked less and less often.
        page.Windows = new(new Dictionary<string, string> { [known] = "Radeon" }, [], []);
        for (int i = 0; i < 300; i++) page.Second((known, 40), (other, 5));
        Assert.Equal(new[] { "gpu:Radeon" }, page.Panels());
        Assert.InRange(page.Lookups, 4, 12);

        // A card Windows has but gives no name shows its readings under their own heading.
        page.Second((known, 40));
        page.Windows = new(new Dictionary<string, string> { [known] = "Radeon" }, [], [other]);
        for (int i = 0; i < 120; i++) page.Second((known, 40), (other, 5));
        Assert.Equal(new[] { "gpu:Radeon", "gpu:unassigned" }, page.Panels());
        Assert.Equal(5d, GpuAttributionScenario.Field(page.Live[other]!, "Primary"));

        // Once it has a name, it has a card of its own.
        page.Windows = new(new Dictionary<string, string> { [known] = "Radeon", [other] = "Arc" }, [], []);
        for (int i = 0; i < 120; i++) page.Second((known, 40), (other, 6));
        Assert.Equal(new[] { "gpu:Radeon", "gpu:Arc" }, page.Panels());
        Assert.Equal(6d, GpuAttributionScenario.Field(page.Live[other]!, "Primary"));

        // Something without a card of its own, such as a virtual display, gets none.
        const string display = "0x00000000_0x0000f000";
        page.Windows = new(new Dictionary<string, string> { [known] = "Radeon", [other] = "Arc" }, [display], []);
        for (int i = 0; i < 3; i++) page.Second((known, 40), (other, 6), (display, 90));
        int lookups = page.Lookups;
        for (int i = 0; i < 100; i++) page.Second((known, 40), (other, 6), (display, 90));
        Assert.Equal(lookups, page.Lookups);
        Assert.Equal(new[] { "gpu:Radeon", "gpu:Arc" }, page.Panels());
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
