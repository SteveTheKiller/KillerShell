using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Performance's tiles and cards are cut from paper like the rest of the app, and nothing in them runs over a slanted edge.</summary>
[Trait("Category", "Window")]
public sealed class PerformanceCutTests
{
    [Fact]
    public Task EveryCardIsCutAndHoldsWhatIsInItButNotIn98SE() => RuntimeComponentProcess.Run(nameof(PerformanceCutScenario), 90000);

    [Fact]
    public Task EveryCardsHeaderStandsEquallyFarBelowItsEdge() => RuntimeComponentProcess.Run(nameof(PerformanceHeaderRoomScenario), 90000);
}

/// <summary>A card of disks or network adapters begins as far below its edge as the memory card, and a line has 8 above and below it.</summary>
public static class PerformanceHeaderRoomScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        PerformanceMonitorControl.CanBeSeen = _ => true;
        ThemeManager.Apply(Theme.Dark);
        var hardware = new PerformanceHardwareInfo("Demo processor", "Demo memory", "-", "-", 32, 8, 16, 3600,
            [new PerformanceDiskInfo("0 C:", "Demo disk one", ["C:"]), new PerformanceDiskInfo("1 D:", "Demo disk two", ["D:"])], [], ["Demo adapter"]);
        var control = new PerformanceMonitorControl(_ => Task.FromResult(hardware), null, new PerformanceCutScenario.Waves());
        var window = new Window { Content = control, Width = 1000, Height = 1000, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None };
        try
        {
            window.Show();
            PerformanceCutScenario.Pump(3500);
            Check("Dark");
            foreach (var card in PerformanceCutScenario.CardObjects(control))
                typeof(PerformanceMonitorControl).GetMethod("SetCardFolded", PerformanceCutScenario.Inside)!.Invoke(control, [card, true]);
            PerformanceCutScenario.Pump(300);
            Check("Dark, folded");
            ThemeManager.Apply(Theme.SE98);
            PerformanceCutScenario.Pump(300);
            Check("98SE, folded");

            void Check(string when)
            {
                var all = PerformanceCutScenario.CardObjects(control).ToDictionary(card => (string)PerformanceCutScenario.Field(card, "Area") + ":" + PerformanceCutScenario.Field(card, "Id"));
                string panels = DashboardLayout.Panels + ":";
                var disks = all.Single(card => card.Key.StartsWith(panels + "disk", StringComparison.Ordinal)).Value;
                var network = all.Single(card => card.Key.StartsWith(panels + "net", StringComparison.Ordinal)).Value;
                double memory = Ink(all[panels + "ram"]), disk = Ink(disks), net = Ink(network);
                string said = $"{when}: memory {memory}, disks {disk}, network {net}";
                Console.WriteLine(said);
                Assert.True(Math.Abs(disk - memory) <= 1.5 && Math.Abs(net - memory) <= 1.5, said);   // the letters of 98SE's font begin a little higher

                var second = ((FrameworkElement[])PerformanceCutScenario.Field(disks, "Handles"))[1];
                var body = (Panel)((FrameworkElement)second.Parent).Parent;
                var line = (FrameworkElement)body.Children[1];
                Assert.Equal(8, second.TranslatePoint(new Point(), body).Y - line.TranslatePoint(new Point(0, line.ActualHeight), body).Y, 1);
            }
        }
        finally { control.Shutdown(); window.Close(); app.Shutdown(); }
    }

    // How far below the card's box its first icon or letter begins, as it is drawn.
    private static double Ink(object card)
    {
        const int fine = 4;
        var frame = (FrameworkElement)PerformanceCutScenario.Field(card, "Frame");
        var size = frame.RenderSize;
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
            dc.DrawRectangle(new VisualBrush(frame) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect((Point)VisualTreeHelper.GetOffset(frame), size) }, null, new Rect(size));
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(size.Width * fine), (int)(size.Height * fine), 96 * fine, 96 * fine, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        int stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        int Light(int x, int y) => pixels[y * stride + x * 4] + pixels[y * stride + x * 4 + 1] + pixels[y * stride + x * 4 + 2];
        // Past the slanted edge, which ends within the outer 8.
        int face = Light(12 * fine, 12 * fine);
        for (int y = 9 * fine; y < bitmap.PixelHeight; y++)
            for (int x = 14 * fine; x < bitmap.PixelWidth - 14 * fine; x++)
                if (Math.Abs(Light(x, y) - face) > 150) return (double)y / fine;
        throw new InvalidOperationException("The card is empty.");
    }
}

public static class PerformanceCutScenario
{
    internal const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        PerformanceMonitorControl.CanBeSeen = _ => true;
        ThemeManager.Apply(Theme.Dark);
        // Two of everything, and a graphics card the page has under its own heading.
        var hardware = new PerformanceHardwareInfo("Demo processor", "Demo memory", "-", "-", 32, 8, 16, 3600,
            [new PerformanceDiskInfo("0 C:", "Demo disk one", ["C:"]), new PerformanceDiskInfo("1 D:", "Demo disk two", ["D:"])], ["Demo graphics"], ["Demo adapter"]);
        var control = new PerformanceMonitorControl(_ => Task.FromResult(hardware), null, new Waves());
        var window = new Window { Content = control, Width = 1000, Height = 1000, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None };
        try
        {
            window.Show();
            Pump(3500);
            Assert.True(Cards(control).Count >= 9, Cards(control).Count + " cards");
            Check("at first");
            var shapes = Shapes();

            window.Width = PaneTiles.LeastPane.Width;   // as narrow as a pane gets
            Pump(300);
            Check("narrow");
            Assert.Empty(PerformanceFit.Clipped((FrameworkElement)Field(control, "_summaryStrip")));
            window.Width = 1300;
            Pump(300);
            Check("wide");
            window.Width = 1000;
            control.TestDragHeight("cpu", 120);
            control.TestDragHeight("disks", -40);
            Pump(300);
            Check("resized");
            Assert.Empty(control.TestGripMisses());   // the line below a card is still there to be dragged

            // A card that moves to another place keeps the cut it has.
            var ram = control.TestCardBounds("ram")!.Value;
            control.TestPickUp("ram", new Point(ram.Left + 20, ram.Top + 20));
            var cpu = control.TestCardBounds("cpu")!.Value;
            control.TestCarryTo(new Point(cpu.Left + 20, cpu.Top + 20));
            control.TestDrop(commit: true);
            Pump(600);
            Check("moved");
            Assert.Equal(shapes, Shapes());

            foreach (var card in CardObjects(control))
                typeof(PerformanceMonitorControl).GetMethod("SetCardFolded", Inside)!.Invoke(control, [card, true]);
            Pump(300);
            Check("folded");

            ThemeManager.Apply(Theme.SE98);
            Pump(300);
            Assert.All(Cards(control), card => Assert.False(card is CutFace { IsCut: true }, "98SE has straight cards"));
            ThemeManager.Apply(Theme.Dark);
            Pump(300);
            Check("back from 98SE");

            void Check(string when)
            {
                foreach (var card in Cards(control).Where(card => card.IsVisible))
                {
                    var piece = Assert.IsAssignableFrom<CutFace>(card);
                    Assert.True(piece.IsCut, when + ": a straight card");
                    Point[] corners = piece.Corners();
                    foreach (var part in Parts(card))
                    {
                        Rect at = part.TransformToAncestor(card).TransformBounds(Drawn(part));
                        foreach (Point corner in new[] { at.TopLeft, at.TopRight, at.BottomLeft, at.BottomRight })
                            Assert.True(CutTab.Holds(corners, corner) && Away(corners, corner) >= 1,
                                $"{when}: {(part as TextBlock)?.Text ?? part.GetType().Name} at {at} runs over an edge of a card of {card.RenderSize}");
                    }
                }
            }
            List<int> Shapes() => [.. CardObjects(control).Select(card => CutFace.CutOf((FrameworkElement)Field(card, "Frame")))];
        }
        finally { control.Shutdown(); window.Close(); app.Shutdown(); }
    }

    internal static List<object> CardObjects(PerformanceMonitorControl control)
        => [.. ((IEnumerable)Field(control, "_stripCards")).Cast<object>(), .. ((IEnumerable)Field(control, "_panelCards")).Cast<object>()];

    private static List<Border> Cards(PerformanceMonitorControl control) => [.. CardObjects(control).Select(card => (Border)Field(card, "Frame"))];

    // The words and icons of a card, and the room each of its graphs is drawn in.
    private static IEnumerable<FrameworkElement> Parts(DependencyObject under)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(under); i++)
        {
            var child = VisualTreeHelper.GetChild(under, i);
            if (child is UIElement { IsVisible: false }) continue;
            if (child is TextBlock or Viewbox or Canvas { ClipToBounds: true }) yield return (FrameworkElement)child;
            else foreach (var deeper in Parts(child)) yield return deeper;
        }
    }

    // How far a point is from the nearest edge. An edge with a turn in it points inward, so only the edge itself counts, not its line.
    private static double Away(Point[] corners, Point at) => corners.Select((a, i) =>
    {
        Vector edge = corners[(i + 1) % corners.Length] - a;
        double along = Math.Max(0, Math.Min(1, (at - a) * edge / edge.LengthSquared));
        return (at - (a + edge * along)).Length;
    }).Min();

    private static Rect Drawn(FrameworkElement part) => new(part.RenderSize);

    internal static object Field(object of, string name)
        => of.GetType().GetField(name, Inside)?.GetValue(of) ?? of.GetType().GetProperty(name, Inside)!.GetValue(of)!;

    internal static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    internal sealed class Waves : IPerformanceSource
    {
        private int _reads;
        public string? Error => null;
        public PerformanceReading? Read()
        {
            _reads++;
            var reading = new PerformanceReading();
            reading.Set(PerformanceMetric.Processor, "_Total", 20 + _reads * 7 % 50);
            for (int i = 0; i < 16; i++) reading.Set(PerformanceMetric.Processor, i.ToString(), 10 + i * 5);
            reading.Set(PerformanceMetric.MemoryAvailable, "", 18000);
            reading.Set(PerformanceMetric.MemoryFree, "", 6e9);
            foreach (string disk in new[] { "0 C:", "1 D:" })
            {
                reading.Set(PerformanceMetric.DiskActive, disk, 30);
                reading.Set(PerformanceMetric.DiskRead, disk, 5e7);
                reading.Set(PerformanceMetric.DiskWrite, disk, 2e7);
            }
            reading.Set(PerformanceMetric.NetworkSent, "Demo adapter", 4e6);
            reading.Set(PerformanceMetric.NetworkReceived, "Demo adapter", 9e6);
            return reading;
        }
        public void Dispose() { }
    }
}
