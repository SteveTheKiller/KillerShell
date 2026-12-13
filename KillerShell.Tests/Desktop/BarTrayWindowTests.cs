using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class BarTrayWindowTests
{
    [Fact]
    public Task TheTrayFitsTheBarAndItsCardsOpenBesideIt()
        => RuntimeComponentProcess.Run(nameof(BarTrayScenario), 180000);
}

/// <summary>
/// The real bar on the main screen, with sound, a network and a battery the test made up, so it draws the same on a PC
/// without them. With KILLERSHELL_UI_EVIDENCE set, the bar and its cards are saved as pictures.
/// </summary>
public static class BarTrayScenario
{
    private static readonly string[] Ids = ["BarHiddenIcons", "BarNetwork", "BarSound", "BarBattery", "BarNotifications"];

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        App.ScrollLongCardTitles();
        var screen = DesktopNative.Screens().First(s => s.IsMain);
        var sound = new SoundState("Speakers (High Definition Audio Device)", 40, false);
        var network = new NetworkState(NetworkKind.Wireless, true, "Home network");
        var battery = new BatteryState(64, false, false, 8100);

        ThemeManager.Apply(Theme.Dark);
        Open(screen, new BarShape(BarEdge.Bottom, 40), new TrayStatus(sound, network, battery), bar => StaysOnTop(bar, screen));

        foreach (BarEdge edge in Enum.GetValues(typeof(BarEdge)))
            foreach (var locale in new[] { Locale.EnUS, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                ThemeManager.Apply(Theme.Dark);
                Open(screen, new BarShape(edge, 48), new TrayStatus(sound, network, battery),
                    bar => Check(bar, screen, $"tray-{edge}-{locale}".ToLowerInvariant()));
            }

        LocaleManager.Apply(Locale.EnUS);
        foreach (Theme theme in Enum.GetValues(typeof(Theme)))
        {
            ThemeManager.Apply(theme);
            Open(screen, new BarShape(BarEdge.Bottom, 40), new TrayStatus(sound with { Muted = true }, network with { Internet = false }, battery with { Percent = 8 }), bar =>
            {
                Save((FrameworkElement)bar.Content, $"tray-theme-{theme}-bar".ToLowerInvariant());
                Assert.Equal("attention", Find(bar, "BarBattery").Tag);
                WithCard(bar, "BarSound", card => Save(Root(card), $"tray-theme-{theme}-card".ToLowerInvariant()));
            });
        }

        // Nothing to show for a battery the PC doesn't have, and no slider for sound it can't make.
        ThemeManager.Apply(Theme.Dark);
        Open(screen, new BarShape(BarEdge.Bottom, 40), new TrayStatus(SoundState.None, new NetworkState(NetworkKind.None, false, ""), null), bar =>
        {
            Assert.Equal(Ids.Where(id => id != "BarBattery"), Ids.Where(id => Find(bar, id).IsVisible));
            Assert.Equal(("No sound device", "Not connected"), (AutomationProperties.GetName(Find(bar, "BarSound")), AutomationProperties.GetName(Find(bar, "BarNetwork"))));
            WithCard(bar, "BarSound", card => Assert.Empty(Inside<Slider>(card)));
            Save((FrameworkElement)bar.Content, "tray-nothing");
            bar.ShowTray(false);
            Pump(100);
            Assert.DoesNotContain(Ids, id => Find(bar, id).IsVisible);
        });
    }

    /// <summary>Windows says when an app fills the screen, and doesn't always say when it stops.</summary>
    private static void StaysOnTop(BarWindow bar, DesktopNative.Screen screen)
    {
        var handle = new WindowInteropHelper(bar).Handle;
        bool OnTop() => (DesktopNative.ExtendedStyle(handle) & 8) != 0;
        void Say(bool full) => SendMessage(handle, 0x8001, new IntPtr(DesktopNative.AbnFullScreenApp), new IntPtr(full ? 1 : 0));

        Say(full: true);
        Pump(1500);
        Assert.True(OnTop(), "Nothing fills the screen, and the bar stayed behind the windows.");

        var at = screen.Bounds;
        const int popup = unchecked((int)0x90000000);   // WS_POPUP, WS_VISIBLE
        using (new HwndSource(new HwndSourceParameters("full screen") { WindowStyle = popup, PositionX = at.Left, PositionY = at.Top, Width = at.Width, Height = at.Height }))
        {
            Say(full: true);
            Pump(1500);
            Assert.False(OnTop(), "The bar came back over an app that fills the screen.");
            bar.Place(new BarShape(BarEdge.Bottom, 40));
            Assert.False(OnTop(), "Moving the bar put it over an app that fills the screen.");
        }
        Pump(1500);
        Assert.True(OnTop(), "The app that filled the screen is gone, and the bar stayed behind the windows.");
    }

    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    private static void Check(BarWindow bar, DesktopNative.Screen screen, string name)
    {
        var content = (FrameworkElement)bar.Content;
        Save(content, name + "-bar");
        var inBar = new Rect(content.RenderSize);
        foreach (string id in Ids)
        {
            var button = Find(bar, id);
            var place = button.TransformToAncestor(content).TransformBounds(new Rect(button.RenderSize));
            Assert.True(button.IsVisible && inBar.Contains(place), $"{name}: {id} is at {place} in {inBar}.");
            Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(button)), $"{name}: {id} has no name.");
        }
        if (name.EndsWith("enus"))
            Assert.Equal(("Speakers (High Definition Audio Device), Volume 40%", "Battery 64%, 2:15 left"),
                (AutomationProperties.GetName(Find(bar, "BarSound")), AutomationProperties.GetName(Find(bar, "BarBattery"))));

        var barPlace = OnScreen(content);
        double scale = PresentationSource.FromVisual(bar).CompositionTarget.TransformToDevice.M11;
        foreach (string id in new[] { "BarNetwork", "BarSound", "BarBattery" })
            WithCard(bar, id, card =>
            {
                Save(Root(card), name + "-" + id.Substring(3).ToLowerInvariant());
                // The card's own edge. Its shadow may run under the bar or off the screen.
                var place = OnScreen(Root(card));
                var room = new Rect(screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Width, screen.Bounds.Height);
                room.Inflate(-7 * scale, -7 * scale);
                Assert.True(room.Contains(place), $"{name}: the {id} card is at {place}, with {room} to be in.");
                var near = barPlace;
                near.Inflate(7 * scale, 7 * scale);
                Assert.False(near.IntersectsWith(place), $"{name}: the {id} card at {place} touches the bar at {barPlace}.");
                if (id == "BarSound") Assert.Equal(40, Inside<Slider>(card).Single().Value);
            });
    }

    private static void Open(DesktopNative.Screen screen, BarShape shape, TrayStatus status, Action<BarWindow> check)
    {
        var bar = new BarWindow(screen, shape, new WindowIcons(), status, new Launcher(new InstalledApps([]), _ => null, (_, _) => { }), (_, _, _) => { });
        bar.Show();
        try
        {
            bar.ShowTray(true);
            Pump(250);
            check(bar);
        }
        finally
        {
            bar.Close();
            Pump(100);
        }
    }

    private static void WithCard(BarWindow bar, string id, Action<ContextMenu> check)
    {
        Find(bar, id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(350);   // it fades in
        var card = PresentationSource.CurrentSources.OfType<PresentationSource>().Select(s => s.RootVisual).OfType<DependencyObject>()
            .SelectMany(Inside<ContextMenu>).Single(menu => menu.IsOpen);
        try { check(card); }
        finally
        {
            card.IsOpen = false;
            Pump(250);
        }
    }

    private static FrameworkElement Root(ContextMenu card) => (FrameworkElement)card.Template.FindName("MenuRoot", card);

    private static Button Find(BarWindow bar, string id) => Inside<Button>(bar).Single(button => AutomationProperties.GetAutomationId(button) == id);

    private static Rect OnScreen(FrameworkElement part) => new(part.PointToScreen(new Point()), part.PointToScreen(new Point(part.ActualWidth, part.ActualHeight)));

    private static IEnumerable<T> Inside<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T found) yield return found;
            foreach (var deeper in Inside<T>(child)) yield return deeper;
        }
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static void Save(FrameworkElement part, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        var size = part.RenderSize;
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            // The part alone, without the shadow around it. A right-to-left part draws itself mirrored, which the
            // window then turns back, so the picture turns it back too.
            if (part.FlowDirection == FlowDirection.RightToLeft) context.PushTransform(new ScaleTransform(-1, 1, size.Width / 2, 0));
            context.DrawRectangle(new VisualBrush(part) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect((Point)VisualTreeHelper.GetOffset(part), size) }, null, new Rect(size));
        }
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }
}
