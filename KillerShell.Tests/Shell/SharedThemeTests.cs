using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The theme menu's "Theme all windows" box: every KillerShell window follows a theme change, or each keeps its own.</summary>
public sealed class SharedThemeMenuTests
{
    [Fact]
    public void TheBoxSitsBetweenFilmGrainAndFonts()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Shell", "MainWindow.xaml"))) dir = dir.Parent;
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var grain = XDocument.Load(Path.Combine(dir!.FullName, "Shell", "MainWindow.xaml")).Descendants()
            .Single(e => (string?)e.Attribute(x + "Name") == "FilmGrainCheck");
        Assert.Equal(new[] { "SharedThemeCheck", "FontsRowBtn" },
            grain.ElementsAfterSelf().Select(e => (string?)e.Attribute(x + "Name")));
    }
}

/// <summary>Film grain has its own setting, so turning it on or off saves that and never the theme.</summary>
public sealed class FilmGrainSavingTests
{
    [Fact]
    public Task ChangingTheGrainKeepsTheThemeAnotherWindowSaved()
        => RuntimeComponentProcess.Run(nameof(FilmGrainSavingScenario));
}

public static class FilmGrainSavingScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            var saved = new System.Collections.Generic.Dictionary<string, string>();
            ThemeManager.GetSetting = key => saved.TryGetValue(key, out string value) ? value : null;
            ThemeManager.SetSetting = (key, value) => saved[key] = value;
            ThemeManager.Apply(Theme.Dark);
            saved["Theme"] = "Light";   // picked in another window, with "Theme all windows" off
            var before = app.Resources.MergedDictionaries[0];
            int redrawn = 0;
            ThemeManager.ThemeChanged += () => redrawn++;

            FilmGrain.Set(false);

            Assert.Equal("Light", saved["Theme"]);
            Assert.Equal("0", saved["FilmGrain"]);
            Assert.Equal(Theme.Dark, ThemeManager.Current);
            Assert.NotSame(before, app.Resources.MergedDictionaries[0]);
            Assert.Equal(1, redrawn);
        }
        finally { app.Shutdown(); }
    }
}

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class SharedThemeTests
{
    [Fact]
    public Task AWindowFollowsAnotherOnesThemeOnlyWhenTheBoxIsOn()
        => RuntimeComponentProcess.Run(nameof(SharedThemeScenario));
}

public static class SharedThemeScenario
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var box = (CheckBox)window.FindName("SharedThemeCheck");
        var themeButton = (Button)window.FindName("ThemeButton");
        var menu = (ContextMenu)window.FindName("ThemeFlyout");
        IntPtr handle = new WindowInteropHelper(window).Handle;
        uint changed = RegisterWindowMessage("KillerShell_ThemeChanged");
        // Process 0 is never a KillerShell, so the window takes these as another one's.
        void FromAnotherWindow() => SendMessage(handle, changed, IntPtr.Zero, IntPtr.Zero);
        void OpenMenu()
        {
            themeButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            ShellWindowFixture.PumpUntil(() => menu.IsOpen && menu.ActualHeight > 0);
        }
        void CloseMenu()
        {
            menu.IsOpen = false;
            ShellWindowFixture.PumpUntil(() => !menu.IsOpen);
        }
        void Settle() => Assert.Throws<Xunit.Sdk.TrueException>(() =>
            ShellWindowFixture.PumpUntil(() => false, limitMilliseconds: 600));
        Theme start = ThemeManager.Current;
        Theme other = start == Theme.Sepulchre ? Theme.Decay : Theme.Sepulchre;

        // Off until it is ticked: a theme another window saved stays with that window, and opening
        // this one's menu does not write its own theme over it.
        ThemeManager.SetSetting("Theme", other.ToString());
        FromAnotherWindow();
        Settle();
        Assert.Equal(start, ThemeManager.Current);
        OpenMenu();
        Settle();
        Assert.False(box.IsChecked);
        Assert.Equal(other.ToString(), ThemeManager.GetSetting("Theme"));

        // Ticking it hands this window's look to the rest.
        box.IsChecked = true;
        box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal("1", ThemeManager.GetSetting("ThemeAllWindows"));
        Assert.Equal(start.ToString(), ThemeManager.GetSetting("Theme"));
        CloseMenu();

        // Now another window's theme, accent and film grain arrive, 98SE's odd saved name included.
        foreach (var (name, theme) in new[] { (other.ToString(), other), ("98SE", Theme.SE98), ("Light", Theme.Light) })
        {
            ThemeManager.SetSetting("Theme", name);
            ThemeManager.SetSetting("LightAccent", "Purple");
            ThemeManager.SetSetting("FilmGrain", theme == Theme.Light ? "0" : "1");
            FromAnotherWindow();
            ShellWindowFixture.PumpUntil(() => ThemeManager.Current == theme);
            Settle();
            Assert.Equal(name, ThemeManager.GetSetting("Theme"));
        }
        Assert.Equal(Accent.Purple, ThemeManager.AccentChoiceFor(Theme.Light));
        Assert.False(FilmGrain.Enabled);

        // The menu shows what arrived, ticked, without saving anything else.
        OpenMenu();
        Settle();
        Assert.True(box.IsChecked);
        Assert.True(((RadioButton)window.FindName("ThemeLightRadio")).IsChecked);
        Assert.Equal("Light", ThemeManager.GetSetting("Theme"));
        CloseMenu();

        // The name an older version saved arrives as a color of Bruised, and sharing that look leaves the name alone.
        ThemeManager.SetSetting("Theme", "Greed");
        FromAnotherWindow();
        ShellWindowFixture.PumpUntil(() => ThemeManager.Current == Theme.Bruised);
        Settle();
        void Share() => box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Share();
        Assert.Equal((Accent.Green, "Greed", (string?)null),
            (ThemeManager.AccentChoiceFor(Theme.Bruised), ThemeManager.GetSetting("Theme"), ThemeManager.GetSetting("BruisedAccent")));
        // Another look goes over the name, and the color it stood for is kept for Bruised.
        ThemeManager.SetSetting("Theme", "Light");
        FromAnotherWindow();
        ShellWindowFixture.PumpUntil(() => ThemeManager.Current == Theme.Light);
        Settle();
        ThemeManager.SetSetting("Theme", "Cyanotic");
        Share();
        Assert.Equal(("Light", "Blue"), (ThemeManager.GetSetting("Theme"), ThemeManager.GetSetting("BruisedAccent")));

        // The same with Malaise and Ectoplasm, which are colors of Delirium.
        ThemeManager.SetSetting("Theme", "Malaise");
        FromAnotherWindow();
        ShellWindowFixture.PumpUntil(() => ThemeManager.Current == Theme.Delirium);
        Settle();
        Share();
        Assert.Equal((Accent.Teal, "Malaise", (string?)null),
            (ThemeManager.AccentChoiceFor(Theme.Delirium), ThemeManager.GetSetting("Theme"), ThemeManager.GetSetting("DeliriumAccent")));
        ThemeManager.SetSetting("Theme", "Light");
        FromAnotherWindow();
        ShellWindowFixture.PumpUntil(() => ThemeManager.Current == Theme.Light);
        Settle();
        ThemeManager.SetSetting("Theme", "Ectoplasm");
        Share();
        Assert.Equal(("Light", "Purple", "Blue"), (ThemeManager.GetSetting("Theme"), ThemeManager.GetSetting("DeliriumAccent"), ThemeManager.GetSetting("BruisedAccent")));

        // An administrator window keeps its own theme and has no box to tick.
        ThemeManager.Elevated = true;
        ThemeManager.SetSetting("Theme", "Dark");
        FromAnotherWindow();
        Settle();
        Assert.Equal(Theme.Light, ThemeManager.Current);
        OpenMenu();
        Assert.Equal(Visibility.Collapsed, box.Visibility);
        CloseMenu();
        ThemeManager.Elevated = false;
        FilmGrain.Set(true);

        foreach (Theme theme in Enum.GetValues(typeof(Theme)))
        {
            ThemeManager.Apply(theme);
            OpenMenu();
            Settle();
            Assert.Equal(Visibility.Visible, box.Visibility);
            Capture(menu, "shared-theme-" + theme);
            CloseMenu();
        }
        foreach (var locale in new[] { Locale.De, Locale.HuHU, Locale.Ar })
        {
            LocaleManager.Apply(locale);
            ThemeManager.Apply(Theme.Dark);
            OpenMenu();
            Settle();
            Capture(menu, "shared-theme-" + locale);
            CloseMenu();
        }
    }

    private static void Capture(FrameworkElement menu, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth), (int)Math.Ceiling(menu.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(menu);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }
}
