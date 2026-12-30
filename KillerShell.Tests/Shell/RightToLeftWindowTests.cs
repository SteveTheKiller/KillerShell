using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Trait("Category", "Window")]
public sealed class RightToLeftWindowTests
{
    [Fact]
    public Task SwitchingToArabicTurnsTheOpenWindowAndKeepsPathsLeftToRight()
        => RuntimeComponentProcess.Run(nameof(RightToLeftWindowScenario), 120000);

    [Fact]
    public Task EachNewLanguageTurnsTheWindowItsOwnWay()
        => RuntimeComponentProcess.Run(nameof(NewLanguagesWindowScenario), 120000);
}

/// <summary>
/// The languages added since 1.7.2 each set the window's direction and fill the About card in their own
/// words. With KILLERSHELL_UI_EVIDENCE set, each is saved as a picture: the file view and the About card,
/// whose sentence is built from two strings around the Killer Tools link.
/// </summary>
public static class NewLanguagesWindowScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        window.Width = 1280;
        window.Height = 800;
        LayoutDirection.Install();
        foreach (var (locale, code, direction) in new[]
        {
            (Locale.Ar, "ar", FlowDirection.RightToLeft), (Locale.HeIL, "he-IL", FlowDirection.RightToLeft),
            (Locale.FaIR, "fa-IR", FlowDirection.RightToLeft), (Locale.UrPK, "ur-PK", FlowDirection.RightToLeft),
            (Locale.HiIN, "hi-IN", FlowDirection.LeftToRight), (Locale.IdID, "id-ID", FlowDirection.LeftToRight),
            (Locale.NlNL, "nl-NL", FlowDirection.LeftToRight), (Locale.ThTH, "th-TH", FlowDirection.LeftToRight),
        })
        {
            LocaleManager.Apply(locale);
            ShellWindowFixture.PumpUntil(() => window.FlowDirection == direction);
            Assert.Equal(code, LocaleManager.LanguageTag);
            window.UpdateLayout();
            RightToLeftWindowScenario.Capture(window, code + "-files");
            RightToLeftWindowScenario.CaptureAbout(window, code + "-about");
            if (locale == Locale.HiIN) RightToLeftWindowScenario.CaptureLanguageMenu(window, "hi-IN-language-menu");
        }
        LocaleManager.Apply(Locale.EnUS);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.LeftToRight);
    }
}

/// <summary>
/// A language switch turns the window that is already open, and the fields that hold paths and
/// commands keep reading left to right inside it. With KILLERSHELL_UI_EVIDENCE set, the window is
/// saved as a picture at each step so the mirrored layout can be looked at.
/// </summary>
public static class RightToLeftWindowScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        window.Width = 1280;
        window.Height = 800;
        LayoutDirection.Install();
        var left = (FilePane)window.FindName("LeftPane");
        window.UpdateLayout();
        Assert.Equal(FlowDirection.LeftToRight, window.FlowDirection);
        Capture(window, "en-files");

        // A left-to-right switch, to compare what a live switch leaves in the old language.
        LocaleManager.Apply(Locale.De);
        window.UpdateLayout();
        Assert.Equal(FlowDirection.LeftToRight, window.FlowDirection);
        Capture(window, "de-files");

        LocaleManager.Apply(Locale.Ar);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.RightToLeft);
        window.UpdateLayout();
        foreach (string name in new[] { "AddressBox", "RootPathBox" })
            Assert.Equal(FlowDirection.LeftToRight, ((FrameworkElement)left.FindName(name)).FlowDirection);
        Assert.Equal(FlowDirection.LeftToRight, ((KillerFamily.Controls.FooterCorner)window.FindName("FooterCell")).Copyright.FlowDirection);
        Capture(window, "ar-files");
        CheckSidebarChevron(window);
        CheckAdvancedChevron(window);
        CheckMenuArrow(window);
        CheckDetailsArrows(FlowDirection.RightToLeft);

        CaptureLanguageMenu(window, "ar-language-menu");

        // The family rule (2026-12-08): a pick leaves the menu open, and a pick across reading directions turns the
        // open menu with the window and moves it beside the rail's new side.
        PickInOpenMenu(window, Locale.FaIR, FlowDirection.RightToLeft, "fa-from-ar-language-menu");
        PickInOpenMenu(window, Locale.Fr, FlowDirection.RightToLeft, "fr-from-fa-language-menu");
        PickInOpenMenu(window, Locale.HeIL, FlowDirection.LeftToRight, "he-from-fr-language-menu");
        LocaleManager.Apply(Locale.Ar);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.RightToLeft);

        foreach (Theme theme in new[] { Theme.Light, Theme.SE98, Theme.TrashPolka })
        {
            ThemeManager.Apply(theme);
            window.UpdateLayout();
            Capture(window, "ar-files-" + theme);
        }
        ThemeManager.Apply(Theme.Dark);

        var right = (FilePane)window.FindName("RightPane");
        window.SplitPane();
        ShellWindowFixture.PumpUntil(() => right.Active != null && right.Active.IsBrowsing);
        var terminal = new TerminalControl(TerminalSkin.Default);
        left.Tabs.Add(new SearchTab("Terminal") { Term = terminal });
        window.UpdateLayout();
        MenuBarTabBlendScenario.SelectTab(left, left.Tabs[left.Tabs.Count - 1]);
        window.UpdateLayout();
        Assert.Equal(FlowDirection.LeftToRight, terminal.FlowDirection);
        Capture(window, "ar-dual-terminal");

        LocaleManager.Apply(Locale.EnUS);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.LeftToRight);
        CheckAdvancedChevron(window);
        CheckMenuArrow(window);
        CheckDetailsArrows(FlowDirection.LeftToRight);
    }

    /// <summary>The arrow beside Advanced points down when the section is open, and toward the words beside it, the way
    /// the language reads, when it is shut.</summary>
    private static void CheckAdvancedChevron(MainWindow window)
    {
        var chevron = (System.Windows.Controls.TextBlock)window.FindName("AdvancedChevron");
        bool mirrored = window.FlowDirection == FlowDirection.RightToLeft;
        Assert.Equal("", chevron.Text);
        bool flipped = chevron.RenderTransform.Value.M11 < 0;
        Assert.Equal(mirrored, flipped);
        Assert.Equal(new Point(0.5, 0.5), chevron.RenderTransformOrigin);
    }

    /// <summary>A submenu's arrow points to the side the submenu opens on.</summary>
    private static void CheckMenuArrow(MainWindow window)
    {
        var submenu = new System.Windows.Controls.MenuItem { Header = "Submenu" };
        submenu.Items.Add(new System.Windows.Controls.MenuItem { Header = "Item" });
        var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = window };
        menu.Items.Add(submenu);
        menu.IsOpen = true;
        ShellWindowFixture.PumpUntil(() => menu.IsLoaded && submenu.Template?.FindName("SubArrow", submenu) != null);
        var arrow = (System.Windows.Controls.TextBlock)submenu.Template.FindName("SubArrow", submenu);
        Assert.Equal(window.FlowDirection == FlowDirection.RightToLeft ? "" : "", arrow.Text);
        menu.IsOpen = false;
    }

    /// <summary>The process, service and event details windows step through the list with two buttons and the Left and
    /// Right keys. The button further right points right, the Right key presses it, and its tooltip names that key.</summary>
    private static void CheckDetailsArrows(FlowDirection expected)
    {
        EventLogEntryInfo Event(string source) => new EventLogEntryInfo("Application", "Information", new DateTime(2026, 1, 1),
            source, 1, "", "Message", "", "", "", "", "", "", "", "", "<Event/>");
        foreach (Window dialog in new Window[]
        {
            new ProcessDetailsDialog(new[] { new ProcessInfo(41) { Name = "One" }, new ProcessInfo(42) { Name = "Two" }, new ProcessInfo(43) { Name = "Three" } }, 1),
            new ServiceDetailsDialog(new[] { new ServiceInfo("One"), new ServiceInfo("Two"), new ServiceInfo("Three") }, 1),
            new EventDetailsDialog(new[] { Event("One"), Event("Two"), Event("Three") }, 1),
        })
        {
            string name = dialog.GetType().Name;
            dialog.WindowStartupLocation = WindowStartupLocation.Manual;
            dialog.Left = dialog.Top = -24000;
            dialog.ShowActivated = false;
            dialog.ShowInTaskbar = false;
            dialog.Show();
            dialog.UpdateLayout();
            try
            {
                Assert.Equal(expected, dialog.FlowDirection);
                var back = (System.Windows.Controls.Button)dialog.FindName("PrevBtn");
                var on = (System.Windows.Controls.Button)dialog.FindName("NextBtn");
                bool onIsRight = on.PointToScreen(new Point(on.ActualWidth / 2, 0)).X > back.PointToScreen(new Point(back.ActualWidth / 2, 0)).X;
                Assert.Equal(expected == FlowDirection.LeftToRight, onIsRight);
                if (dialog is EventDetailsDialog) AssertTheScreensLeftEdgeSizesLeft(dialog);
                // "0.0 %" drew as "% 0.0" and the event's date and time changed places.
                var values = Descendants<System.Windows.Controls.TextBlock>(dialog).Select(text => text.Text).ToArray();
                if (dialog is EventDetailsDialog)
                    Assert.Contains("‎" + Event("Two").TimeLabel + "‎", values);
                if (dialog is ProcessDetailsDialog)
                    Assert.Contains("‎" + new ProcessInfo(42).CpuLabel + "‎", values);
                Capture(dialog, name + (onIsRight ? "-en" : "-ar"));
                Assert.Equal((name, onIsRight ? "" : ""), (name, (string)back.Content));
                Assert.Equal((name, onIsRight ? "" : ""), (name, (string)on.Content));
                Assert.Contains(onIsRight ? "(Left arrow)" : "(Right arrow)", (string)back.ToolTip);
                Assert.Contains(onIsRight ? "(Right arrow)" : "(Left arrow)", (string)on.ToolTip);

                // From the middle of three, Right goes to the last when it presses Next and to the first when it
                // presses Previous, and the button that ran out is the one that greys out.
                var source = PresentationSource.FromVisual(dialog);
                dialog.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, source, 0, System.Windows.Input.Key.Right)
                    { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
                Assert.Equal((name, !onIsRight), (name, on.IsEnabled));
                Assert.Equal((name, onIsRight), (name, back.IsEnabled));
            }
            finally { dialog.Close(); }
        }
    }

    /// <summary>The folder tree's chevron points where the tree goes on screen, open and shut, and a live language
    /// switch turns it with the window. Starts and ends in Arabic, with the tree as it was.</summary>
    private static void CheckSidebarChevron(MainWindow window)
    {
        const string left = "", right = "";
        var toggle = (System.Windows.Controls.Button)window.FindName("SidebarToggleBtn");
        string arabic = (string)toggle.Content;
        bool open = ((FrameworkElement)window.FindName("TreePanel")).ActualWidth > 40;
        // The tree docks left in a new profile, which an Arabic window shows on the right.
        Assert.False(window.TreeDockedRight);
        Assert.Equal(open ? right : left, arabic);
        LocaleManager.Apply(Locale.EnUS);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.LeftToRight);
        Assert.Equal(open ? left : right, toggle.Content);
        LocaleManager.Apply(Locale.Ar);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.RightToLeft);
        Assert.Equal(arabic, toggle.Content);
        ShellWindowFixture.Click(window, "SidebarToggleBtn");
        Assert.Equal(open ? left : right, toggle.Content);
        ShellWindowFixture.Click(window, "SidebarToggleBtn");
        Assert.Equal(arabic, toggle.Content);
    }

    /// <summary>The language menu lists all 30 languages KillerShell ships, each behind its own flag.</summary>
    internal static void CaptureLanguageMenu(MainWindow window, string name)
    {
        var menu = (System.Windows.Controls.ContextMenu)window.FindName("LangMenu");
        ShellWindowFixture.Click(window, "LangButton");
        ShellWindowFixture.PumpUntil(() => menu.IsOpen && menu.IsLoaded);
        menu.UpdateLayout();
        var codes = new System.Collections.Generic.List<string>();
        foreach (var radio in Descendants<System.Windows.Controls.RadioButton>(menu))
            codes.Add(((System.Windows.Controls.TextBlock)((System.Windows.Controls.Grid)radio.Content).Children[2]).Text);
        Assert.Equal(30, codes.Count);
        Assert.Contains("hi-IN", codes);
        Assert.Contains("id-ID", codes);
        Assert.Contains("nl-NL", codes);
        Assert.Contains("th-TH", codes);
        // A menu turns itself inside its own popup, so its picture already reads the right way.
        Capture(menu, FlowDirection.LeftToRight, name);
        menu.IsOpen = false;
    }

    /// <summary>Opens the About card, saves the window with it, and closes it again.</summary>
    /// <summary>
    /// Opens the language menu, picks a language in it as a person would, and checks the menu is still open, faces
    /// the window's new direction and sits on the rail's side of the window.
    /// </summary>
    internal static void PickInOpenMenu(MainWindow window, Locale locale, FlowDirection startDirection, string name)
    {
        var menu = (System.Windows.Controls.ContextMenu)window.FindName("LangMenu");
        Assert.Equal(startDirection, window.FlowDirection);
        ShellWindowFixture.Click(window, "LangButton");
        ShellWindowFixture.PumpUntil(() => menu.IsOpen && menu.IsLoaded);
        var row = Descendants<System.Windows.Controls.RadioButton>(menu).First(r => (string)r.Tag == locale.ToString());
        row.IsChecked = true;
        var expected = LayoutDirection.Current;
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == expected && menu.IsOpen && menu.FlowDirection == expected);
        menu.UpdateLayout();
        Assert.True(menu.IsOpen, locale + ": the language menu stays open after the pick.");
        Assert.Equal(expected, menu.FlowDirection);
        double middle = menu.PointToScreen(new Point(menu.ActualWidth / 2, 0)).X - window.PointToScreen(new Point()).X;
        Assert.True((middle < window.ActualWidth / 2) == (expected == FlowDirection.LeftToRight),
            locale + ": the open language menu sits on the rail's side of the window.");
        Capture(menu, FlowDirection.LeftToRight, name);
        menu.IsOpen = false;
    }

    internal static void CaptureAbout(MainWindow window, string name)
    {
        var overlay = (FrameworkElement)window.FindName("AboutOverlay");
        typeof(MainWindow).GetMethod("ShowAboutOverlay", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(window, null);
        ShellWindowFixture.PumpUntil(() => overlay.Visibility == Visibility.Visible && overlay.Opacity >= 1, limitMilliseconds: 3000);
        Capture(window, name);
        overlay.BeginAnimation(UIElement.OpacityProperty, null);
        overlay.Visibility = Visibility.Collapsed;
    }

    internal static System.Collections.Generic.IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }

    /// <summary>A drag that starts on the window's left side on screen has to size its left side, in every language.</summary>
    internal static void AssertTheScreensLeftEdgeSizesLeft(Window dialog)
    {
        Assert.True(GetWindowRect(new System.Windows.Interop.WindowInteropHelper(dialog).Handle, out var bounds));
        var pointer = dialog.PointFromScreen(new Point(bounds.Left + 3, (bounds.Top + bounds.Bottom) / 2));
        var hit = dialog.GetType().GetMethod("HitTestEdge", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Assert.Equal((dialog.GetType().Name, 10), (dialog.GetType().Name, (int)hit.Invoke(dialog, [pointer])));   // HTLEFT
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Bounds { public int Left, Top, Right, Bottom; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Bounds bounds);

    // The window itself sits at opacity 0 in tests, so draw its content, which is fully opaque.
    internal static void Capture(Window window, string name)
        => Capture((FrameworkElement)window.Content, window.FlowDirection, name);

    private static void Capture(FrameworkElement root, FlowDirection direction, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        ShellWindowFixture.PumpUntil(() => true);
        root.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        // WPF mirrors a right-to-left window at its top, above the content drawn here, so turn the
        // picture the same way to show what is on screen.
        BitmapSource picture = direction == FlowDirection.RightToLeft
            ? new TransformedBitmap(bitmap, new ScaleTransform(-1, 1))
            : bitmap;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }
}
