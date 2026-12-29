using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Desktop;
using KillerShell.Editing;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A KillerShell window is known by what its active tab shows, in the taskbar and everywhere else Windows
/// names it, and a taskbar button follows its window's icon.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class WindowNameWindowTests
{
    [Fact]
    public Task AWindowHasItsActiveTabsNameAndIcon() => RuntimeComponentProcess.Run(nameof(WindowNameScenario), 120000);

    [Fact]
    public Task ATaskbarButtonFollowsItsWindowsIcon() => RuntimeComponentProcess.Run(nameof(BarIconScenario), 120000);
}

public static class WindowNameScenario
{
    private const int GetIcon = 0x7F, Small = 0, Large = 1;

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var left = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");
        IntPtr handle = new WindowInteropHelper(window).Handle;
        string Text(string key) => MainWindow.LocStatic(key);
        string Whole(string name) => MainWindow.IsElevated ? string.Format(Text("Str_Title_EscalatedName"), name) : name;
        void Named(string name) => ShellWindowFixture.PumpUntil(() => NameOf(handle) == Whole(name),
            diagnostic: () => $"The window is called \"{NameOf(handle)}\" and not \"{Whole(name)}\".");
        var icons = new Dictionary<string, string>();
        string Icon() => Print(handle, Large);
        void Pictured(string kind)
        {
            // Its own, and the size this scaling asks for, so Windows has nothing to stretch.
            ShellWindowFixture.PumpUntil(() => !icons.ContainsValue(Icon()), diagnostic: () => kind + " has the icon of " + icons.FirstOrDefault(known => known.Value == Icon()).Key + ".");
            icons[kind] = Icon();
            Assert.Equal(GetSystemMetrics(11), Picture(handle, Large).PixelWidth);
            Assert.Equal(GetSystemMetrics(49), Picture(handle, Small).PixelWidth);
        }

        var plain = new Window { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/KillerShell;component/Resources/ksh-icon.ico")), Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
        plain.Show();
        icons["the shell"] = Print(new WindowInteropHelper(plain).Handle, Large);
        plain.Close();

        // A folder, and another one.
        Named(Path.GetFileName(fixture.Root));
        Pictured("a folder");
        string invoices = Path.Combine(fixture.Root, "Invoices");
        Directory.CreateDirectory(invoices);
        window.GoToFolder(invoices);
        Named("Invoices");
        var folder = left.Active;

        // The tools, by the names their tabs have.
        window.OpenPerformanceMonitor();
        Named(Text("Str_TabTitle_Performance"));
        Pictured("Performance");
        window.OpenTaskManager();
        Named(Text("Str_TabTitle_Processes"));
        Pictured("Processes");
        window.OpenEventViewer();
        Named(Text("Str_TabTitle_EventViewer"));
        Pictured("Event Viewer");
        window.OpenStorageAnalyzer();
        Named(Text("Str_TabTitle_Storage"));
        Pictured("Storage Analyzer");

        // In another language, both the one in front and the ones behind it, This PC included.
        string before = Text("Str_TabTitle_Performance");
        Show(window, left, folder);
        window.GoToFolder(MainWindow.ThisPc);
        Named(Text("Str_Nav_ThisPc"));
        LocaleManager.Apply(Locale.De);
        window.RelocalizeDynamicUi();
        Assert.NotEqual(before, Text("Str_TabTitle_Performance"));
        Named(Text("Str_Nav_ThisPc"));
        Assert.Equal(Text("Str_Nav_ThisPc"), left.ScopePathLabel.Text);
        // Settings has a button of its own when no other window is open.
        Assert.Equal(Text("Str_Sys_Settings"), new KillerShell.Controls.AppSettingsDialog().Title);
        Assert.Equal([Text("Str_TabTitle_Performance"), Text("Str_TabTitle_Processes"), Text("Str_TabTitle_EventViewer"), Text("Str_TabTitle_Storage")],
            left.Tabs.Where(tab => tab != folder).Select(tab => tab.Title));
        LocaleManager.Apply(Locale.EnUS);
        window.RelocalizeDynamicUi();
        window.GoToFolder(invoices);
        Named("Invoices");

        // The pane in use names the window.
        window.SplitPane();
        ShellWindowFixture.PumpUntil(() => right.IsVisible && right.Active != null);
        var editor = new SearchTab("setlist.txt") { Editor = new EditorControl("") };
        Show(window, right, editor);
        Named("setlist.txt");
        Pictured("a text file");
        window.FocusPane(left);
        Named("Invoices");

        // A terminal says what it is beside where it is. Its text comes from the program in it.
        var terminal = new SearchTab("code") { Term = new TerminalControl(TerminalSkin.Default), TabGlyph = "\uE756" };
        Show(window, right, terminal);
        string kind = " - " + MainWindow.TabKindTitle(terminal);
        Named("code" + kind);
        Pictured("a terminal");
        terminal.Title = "one\r\ntwo\u001b\u0007\u202Egnp.exe";
        Named("one two <U+202E>gnp.exe" + kind);
        terminal.TabGlyph = "\uE711";   // its program ended
        Pictured("an ended terminal");

        // 98SE has pictures of its own.
        window.FocusPane(left);
        Named("Invoices");
        ThemeManager.Apply(Theme.SE98);
        Pictured("a 98SE folder");
    }

    /// <summary>Makes a tab the active one of a pane in use.</summary>
    private static void Show(MainWindow window, FilePane pane, SearchTab tab)
    {
        if (!pane.Tabs.Contains(tab)) pane.Tabs.Add(tab);
        window.FocusPane(pane);
        TitlePathInputScenario.Invoke(window, "SwitchToTab", tab);
    }

    internal static string NameOf(IntPtr window)
    {
        var text = new StringBuilder(1024);
        return GetWindowText(window, text, text.Capacity) > 0 ? text.ToString() : "";
    }

    private static BitmapSource Picture(IntPtr window, int kind)
        => Imaging.CreateBitmapSourceFromHIcon(SendMessage(window, GetIcon, new IntPtr(kind), IntPtr.Zero), Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

    private static string Print(IntPtr window, int kind)
    {
        var picture = new FormatConvertedBitmap(Picture(window, kind), PixelFormats.Bgra32, null, 0);
        var bytes = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        picture.CopyPixels(bytes, picture.PixelWidth * 4, 0);
        return Convert.ToBase64String(bytes);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int which);
}

/// <summary>The real bar beside real windows whose icons are plain colors.</summary>
public static class BarIconScenario
{
    private sealed class Two(params OpenWindow[] windows) : IOpenWindows
    {
        IReadOnlyList<OpenWindow> IOpenWindows.Windows => windows;
        IReadOnlyList<OpenWindow> IOpenWindows.Recent => windows;
        public IntPtr InFront => IntPtr.Zero;
        public event Action? Changed { add { } remove { } }
        public void Dispose() { }
    }

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.Dark);
        var screen = DesktopNative.Screens().First(s => s.IsMain);
        var status = new TrayStatus(new SoundState("Speakers", 40, false), new NetworkState(NetworkKind.Wireless, true, "Home network"), null);
        var launcher = new Launcher(new InstalledApps([]), _ => null, (_, _) => { });
        var bar = new BarWindow(screen, new BarShape(BarEdge.Bottom, 48), new WindowIcons(), status, launcher, (_, _, _) => { });
        Window Colored(string title, Color color)
        {
            var window = new Window { Title = title, Icon = Plain(color), Width = 200, Height = 100, Left = 100, Top = 100, ShowActivated = false };
            window.Show();
            return window;
        }
        var first = Colored("first test window", Colors.Red);
        var second = Colored("second test window", Colors.Blue);
        using var open = new OpenWindows();
        try
        {
            bar.Show();
            void Follow() => bar.ShowWindows(open, everywhere: true, grouped: false, [], []);
            open.Changed += Follow;
            Follow();
            TaskButton Button() => Inside<TaskButton>(bar).First(b => b.Group.Windows.Any(w => w.Handle == HandleOf(first)));
            ShellWindowFixture.PumpUntil(() => Inside<TaskButton>(bar).Any(b => b.Group.Windows.Any(w => w.Handle == HandleOf(first))));
            void Shows(Color color, string when) => ShellWindowFixture.PumpUntil(() => Button().Icon is BitmapSource icon && Middle(icon) == color, diagnostic: () => when);
            Shows(Colors.Red, "The button never got its window's icon.");

            first.Title = "first test window, elsewhere";
            first.Icon = Plain(Colors.Lime);
            Shows(Colors.Lime, "The button kept the old icon after its window changed name and icon.");
            first.Icon = Plain(Colors.Yellow);
            Shows(Colors.Yellow, "The button kept the old icon after its window changed only the icon.");

            // Several KillerShell windows behind one button are called KillerShell, so the shell stands for them.
            open.Changed -= Follow;
            string shell = typeof(MainWindow).Assembly.Location, other = Path.Combine(Environment.SystemDirectory, "notepad.exe");
            OpenWindow Of(Window window, string program) => new(HandleOf(window), window.Title, IntPtr.Zero, false, new TaskApp(program.ToLowerInvariant(), Path.GetFileNameWithoutExtension(program), program));
            void Together(params OpenWindow[] windows) => bar.ShowWindows(new Two(windows), everywhere: true, grouped: true, [], []);
            Together(Of(first, shell), Of(second, shell));
            ShellWindowFixture.PumpUntil(() => Button().Icon is BitmapSource icon && Middle(icon) is var color && color != Colors.Yellow && color != Colors.Blue,
                diagnostic: () => "Two KillerShell windows show the icon of one of them.");
            Together(Of(first, shell));
            Shows(Colors.Yellow, "The last KillerShell window of a button didn't get its own icon back.");
            Together(Of(first, other), Of(second, other));
            Shows(Colors.Yellow, "Another program's button changed.");

            // An administrator's window glows red, in front or not, and so does a button with one among its windows.
            OpenWindow Escalated(Window window)
            {
                var plain = Of(window, other);
                return plain with { App = plain.App with { Escalated = true } };
            }
            double Red() { var foot = Foot(Button()); return foot.R - (foot.G + foot.B) / 2.0; }
            foreach (Theme theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                Together(Of(first, other));
                ShellWindowFixture.PumpUntil(() => Red() < 25, diagnostic: () => $"An ordinary window's button is red in {theme}: {Red()}.");
                Together(Escalated(first));
                ShellWindowFixture.PumpUntil(() => Red() > 60, diagnostic: () => $"An administrator window's button is not red in {theme}: {Red()}.");
                Together(Of(first, other), Escalated(second));
                ShellWindowFixture.PumpUntil(() => Red() > 60, diagnostic: () => $"A button with an administrator window among its windows is not red in {theme}: {Red()}.");
            }

            // The previews over that button tell which of its windows it is.
            ThemeManager.Apply(Theme.Dark);
            Button().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            ShellWindowFixture.PumpUntil(() => Application.Current.Windows.OfType<TaskPreviews>().Any(p => p.IsUp));
            var previews = Application.Current.Windows.OfType<TaskPreviews>().Single();
            BarTrayScenario.Pump(600);
            Assert.Equal([false, true], Inside<System.Windows.Controls.Button>(previews).Where(b => b.Content is System.Windows.Controls.StackPanel).Select(EscalatedMark.GetIsOn));
            BarTrayScenario.Save((FrameworkElement)previews.Content, "previews-escalated");

            // Once closed there is nothing left to see, even when the bar makes way for a full screen app and comes back.
            var place = DesktopNative.BoundsOf(HandleOf(previews));
            previews.Dismiss();
            Assert.True(DesktopNative.IsCloaked(HandleOf(previews)), "The previews are still in sight after closing.");
            for (int i = 0; i < 3; i++)   // a screenshot, a remote desktop, another screenshot
            {
                bar.OutOfSight(true);
                BarTrayScenario.Pump(200);
                bar.OutOfSight(false);
                Assert.False(DesktopNative.IsCloaked(HandleOf(bar)), "The bar didn't come back.");
                Assert.True(DesktopNative.IsCloaked(HandleOf(previews)), "The closed previews came back with the bar.");
                BarTrayScenario.Pump(300);
                Assert.True(DesktopNative.IsCloaked(HandleOf(previews)), "The closed previews came back after the bar.");
            }

            // Another window in front, with the pointer nowhere near the bar, opens nothing.
            SetCursorPos(5, 5);
            foreach (var window in new[] { first, second, first })
            {
                window.Activate();
                bar.StayOnTop();
                BarTrayScenario.Pump(700);
                Assert.False(previews.IsUp, "The previews opened because another window came to the front.");
                Assert.True(DesktopNative.IsCloaked(HandleOf(previews)), "The previews are in sight because another window came to the front.");
            }

            // Ones opened without the pointer close when another window comes to the front.
            Button().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            ShellWindowFixture.PumpUntil(() => previews.IsUp);
            second.Activate();
            ShellWindowFixture.PumpUntil(() => !previews.IsUp && DesktopNative.IsCloaked(HandleOf(previews)), diagnostic: () => "The previews stay after another window came to the front.");
            Button().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            ShellWindowFixture.PumpUntil(() => previews.IsUp && !DesktopNative.IsCloaked(HandleOf(previews)));
            Assert.Equal(place, DesktopNative.BoundsOf(HandleOf(previews)));

            // Whatever else brings the closed box back, the bar's own look every other second puts it away.
            previews.Dismiss();
            DesktopNative.Cloak(HandleOf(previews), false);
            bar.StayOnTop();
            Assert.True(DesktopNative.IsCloaked(HandleOf(previews)), "A closed box that came back stays there.");

            // Open ones go along when the bar makes way, and close once the pointer is on neither, also when Windows doesn't
            // say that it left.
            void Point(FrameworkElement at) { var to = at.PointToScreen(new Point(at.ActualWidth / 2, at.ActualHeight / 2)); SetCursorPos((int)to.X, (int)to.Y); }
            void Opens()
            {
                Point(Button());
                ShellWindowFixture.PumpUntil(() => previews.IsUp && !DesktopNative.IsCloaked(HandleOf(previews)), diagnostic: () => "Resting on the button opened nothing.");
                BarTrayScenario.Pump(500);
            }
            Opens();
            bar.OutOfSight(true);
            Assert.False(previews.IsUp, "The previews stay when the bar makes way.");
            bar.OutOfSight(false);
            SetCursorPos(5, 5);
            BarTrayScenario.Pump(500);
            Opens();
            var box = DesktopNative.BoundsOf(HandleOf(previews));
            foreach (var (x, y) in new[] { (box.Left - 40, box.Top + 20), (box.Right + 40, box.Top + 20), (box.Left + 20, box.Top - 40) })
            {
                SetCursorPos((box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2);
                BarTrayScenario.Pump(900);
                Assert.True(previews.IsUp, "The previews closed under the pointer.");
                SetCursorPos(x, y);
                ShellWindowFixture.PumpUntil(() => !previews.IsUp && DesktopNative.IsCloaked(HandleOf(previews)), diagnostic: () => $"The previews stay with the pointer at {x},{y}.");
                Opens();
            }
            SetCursorPos(5, 5);
            ShellWindowFixture.PumpUntil(() => !previews.IsUp);

            // Gone again before they open: they don't.
            Point(Button());
            BarTrayScenario.Pump(200);
            SetCursorPos(5, 5);
            BarTrayScenario.Pump(900);
            Assert.False(previews.IsUp, "The previews opened after the pointer had left.");
        }
        finally
        {
            first.Close();
            second.Close();
            launcher.Leave();
            bar.Leave();
        }
        Assert.Empty(Application.Current.Windows.OfType<TaskPreviews>());   // they go with their bar
    }

    private static IntPtr HandleOf(Window window) => new WindowInteropHelper(window).Handle;

    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);

    private static BitmapSource Plain(Color color)
    {
        var bytes = Enumerable.Range(0, 64 * 64).SelectMany(_ => new[] { color.B, color.G, color.R, (byte)255 }).ToArray();
        return BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, bytes, 64 * 4);
    }

    /// <summary>What the button's foot looks like, right of its words, on black.</summary>
    private static Color Foot(FrameworkElement button)
    {
        var picture = new RenderTargetBitmap((int)button.ActualWidth, (int)button.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
            context.DrawRectangle(new VisualBrush(button) { Stretch = Stretch.Fill }, null, new Rect(0, 0, picture.PixelWidth, picture.PixelHeight));
        picture.Render(drawing);
        var dot = new byte[4];
        picture.CopyPixels(new Int32Rect(picture.PixelWidth - 12, picture.PixelHeight - 8, 1, 1), dot, 4, 0);
        return Color.FromArgb(dot[3], dot[2], dot[1], dot[0]);
    }

    private static Color Middle(BitmapSource picture)
    {
        var dot = new byte[4];
        new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(picture.PixelWidth / 2, picture.PixelHeight / 2, 1, 1), dot, 4, 0);
        return Color.FromArgb(255, dot[2], dot[1], dot[0]);
    }

    private static IEnumerable<T> Inside<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T found) yield return found;
            foreach (var deeper in Inside<T>(child)) yield return deeper;
        }
    }
}
