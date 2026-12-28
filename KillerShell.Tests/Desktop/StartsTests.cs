using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A click on an icon whose program is slow to open. Nothing showed that it had worked, and a second click opened a second
/// window. The programs here are made up: a launch is put aside, and its answer comes when the test says so.</summary>
public sealed class StartsTests
{
    private static readonly TaskApp Slow = new(@"c:\apps\slow.exe", "Slow", @"C:\Apps\Slow.exe"), Other = new("other", "Other", @"C:\Apps\Other.exe");

    private static OpenWindow Window(int handle, TaskApp app) => new((IntPtr)handle, app.Name, IntPtr.Zero, false, app);

    private sealed class Bench
    {
        internal TimeSpan Time;
        internal int Launched, Failed;
        internal readonly Queue<Action> Waiting = [];
        internal readonly Starts Starts;

        internal Bench() => Starts = new Starts(() => Time, Waiting.Enqueue, answer => answer());

        internal bool Click(ShellOpenResult result = ShellOpenResult.Opened, bool again = false)
            => Starts.Begin("app slow", Starts.WindowOf(Slow), () => { Launched++; return result; }, () => Failed++, again);

        internal bool Starting => Starts.Has("app slow");
    }

    [Fact]
    public void ASecondClickDoesNothingUntilTheWindowIsThere()
    {
        var bench = new Bench();
        bench.Starts.Look([Window(1, Other)], (IntPtr)1);
        Assert.True(bench.Click());
        Assert.False(bench.Click());
        bench.Waiting.Dequeue()();
        Assert.False(bench.Click());
        bench.Starts.Look([Window(1, Other), Window(2, Other)], (IntPtr)2);
        Assert.True(bench.Starting);     // another program's window
        bench.Starts.Look([Window(1, Other), Window(2, Other), Window(3, TaskApp.Unknown)], (IntPtr)3);
        Assert.True(bench.Starting);     // nobody has said yet whose it is
        bench.Starts.Look([Window(1, Other), Window(2, Other), Window(3, Slow)], (IntPtr)3);
        Assert.False(bench.Starting);
        Assert.Empty(bench.Waiting);
        Assert.Equal(1, bench.Launched);
        Assert.True(bench.Click());      // on purpose, now that the first one is there
    }

    // Some programs have one window and only bring it forward, perhaps on another screen.
    [Fact]
    public void AWindowThatComesForwardIsAnAnswerToo()
    {
        var bench = new Bench();
        bench.Starts.Look([Window(1, Slow), Window(2, Other)], (IntPtr)2);
        bench.Click();
        bench.Starts.Look([Window(1, Slow), Window(2, Other)], (IntPtr)2);
        Assert.True(bench.Starting);
        bench.Starts.Look([Window(1, Slow), Window(2, Other)], (IntPtr)1);
        Assert.False(bench.Starting);
    }

    [Fact]
    public void AProgramWithoutAWindowHasFifteenSeconds()
    {
        var bench = new Bench();
        bench.Click();
        bench.Time = TimeSpan.FromSeconds(20);
        bench.Starts.Expire();
        Assert.True(bench.Starting);     // Windows still asks for an administrator
        bench.Waiting.Dequeue()();
        Assert.False(bench.Starting);

        bench.Click();
        bench.Waiting.Dequeue()();
        bench.Time += TimeSpan.FromSeconds(14);
        bench.Starts.Expire();
        Assert.True(bench.Starting);
        bench.Time += TimeSpan.FromSeconds(1);
        bench.Starts.Expire();
        Assert.False(bench.Starting);

        bench.Click();                   // a launch that never answers
        bench.Time += TimeSpan.FromSeconds(60);
        bench.Starts.Expire();
        Assert.False(bench.Starting);
        Assert.Equal(0, bench.Failed);
    }

    [Theory]
    [InlineData("Failed", 1)]
    [InlineData("Declined", 0)]          // No to Windows' question is an answer and not a fault
    public void AStartThatFailsSaysSoAndEnds(string result, int told)
    {
        var bench = new Bench();
        bench.Click((ShellOpenResult)Enum.Parse(typeof(ShellOpenResult), result));
        bench.Waiting.Dequeue()();
        Assert.False(bench.Starting);
        Assert.Equal(told, bench.Failed);
    }

    [Fact]
    public void ASecondWindowOnPurposeStartsAtOnce()
    {
        var bench = new Bench();
        bench.Click();
        Assert.True(bench.Click(again: true));
        Assert.Equal(2, bench.Waiting.Count);
        bench.Waiting.Dequeue()();
        Assert.True(bench.Starting);     // the second one is still on its way
        bench.Starts.Look([Window(1, Slow)], (IntPtr)1);
        Assert.False(bench.Starting);
    }

    [Fact]
    public Task TheButtonShowsIt() => RuntimeComponentProcess.Run(nameof(StartSignScenario), 120000);
}

public static class StartSignScenario
{
    private static readonly TaskApp Slow = new(@"c:\apps\slow.exe", "Slow program", @"C:\Apps\Slow.exe");

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        var waiting = new Queue<Action>();
        var starts = new Starts(() => TimeSpan.Zero, waiting.Enqueue, answer => answer());
        Starts.Use(starts);
        try
        {
            using var icons = new WindowIcons();
            var strip = new TaskStrip(icons, (_, _, _) => { }) { Shape = new BarShape(BarEdge.Bottom, 40) };
            starts.Changed += strip.ShowStarts;     // as the bar does
            var pin = new TaskGroup(TaskGroups.KeyOf(Slow), Slow, []);
            strip.Show([pin], IntPtr.Zero);
            var button = strip.Children.OfType<TaskButton>().Single();

            void Click() => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            foreach (var (theme, pointer) in new[] { (Theme.Dark, Cursors.AppStarting), (Theme.SE98, Cursors.Wait) })
            {
                ThemeManager.Apply(theme);
                var before = button.Cursor;
                Click();
                Click();
                Assert.Single(waiting);
                Assert.True(StartSign.GetIsOn(button));
                Assert.Equal(pointer, button.Cursor);
                var window = new OpenWindow((IntPtr)7, "Slow program", IntPtr.Zero, false, Slow);
                starts.Look([window], window.Handle);
                strip.Show([new TaskGroup(pin.Key, Slow, [window])], window.Handle);
                Assert.False(StartSign.GetIsOn(button));
                Assert.Equal(before, button.Cursor);
                starts.Look([], IntPtr.Zero);
                strip.Show([pin], IntPtr.Zero);
                waiting.Clear();
            }

            foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 }) Look(theme);
        }
        finally
        {
            Starts.Use(null);
            app.Shutdown();
        }
    }

    /// <summary>The bar's button and the menu's tile in their four states. The pointer can't be drawn here.</summary>
    private static void Look(Theme theme)
    {
        ThemeManager.Apply(theme);
        ThemeManager.LoadDict(theme, Accent.Blue);
        bool classic = theme == Theme.SE98;
        var rows = new StackPanel { UseLayoutRounding = true };
        foreach (string file in new[] { "BarStyles", "LauncherStyles" })
            rows.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/KillerShell;component/Desktop/" + file + ".xaml") });
        rows.SetResourceReference(Panel.BackgroundProperty, "FooterBackgroundBrush");
        foreach (string style in new[] { "BarButton", "LauncherTile" })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10) };
            foreach (string state in new[] { "normal", "hover", "pressed", "starting" })
            {
                var button = new Button { Content = new AppIcon { Width = 24, Height = 24, Source = BarMenu.Artwork() }, Width = 44, Height = 40, Margin = new Thickness(8), Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center };
                button.SetResourceReference(FrameworkElement.StyleProperty, style);
                if (state is "hover" or "pressed") Set(button, typeof(UIElement), "IsMouseOverPropertyKey");
                if (state == "pressed") Set(button, typeof(ButtonBase), "IsPressedPropertyKey");
                if (state == "starting") StartSign.SetIsOn(button, true);
                row.Children.Add(button);
            }
            rows.Children.Add(row);
        }
        rows.Measure(new Size(400, 400));
        rows.Arrange(new Rect(rows.DesiredSize));
        rows.UpdateLayout();
        foreach (StackPanel row in rows.Children)
        {
            var pictures = row.Children.OfType<Button>().Select(button => Pixels(button)).ToList();
            Assert.False(pictures[1].SequenceEqual(pictures[2]), theme + ": pressed looks like hover.");
            Assert.False(pictures[0].SequenceEqual(pictures[2]), theme + ": pressed looks like nothing.");
            Assert.Equal(classic, pictures[0].SequenceEqual(pictures[3]));
        }
        Views.Save(rows, "starting-" + theme, 3);
    }

    // A pointer and a pressed button are WPF's own to say, so the picture sets what they would.
    private static void Set(DependencyObject part, Type owner, string key)
        => part.SetValue((DependencyPropertyKey)owner.GetField(key, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null), true);

    private static byte[] Pixels(FrameworkElement part)
    {
        var picture = Views.Picture(part);
        var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        return pixels;
    }
}
