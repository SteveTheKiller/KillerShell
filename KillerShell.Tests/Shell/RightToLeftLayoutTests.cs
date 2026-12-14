using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Shell;

// Arabic, Hebrew, Persian and Urdu turn the interface around, the way File Explorer does in those
// languages. What has its own direction keeps it: paths, commands, registry data, the terminal,
// the text editor and the picture of a keyboard read left to right in every language.
public sealed class RightToLeftLayoutTests
{
    [Theory]
    [InlineData("ar", true)]
    [InlineData("he-IL", true)]
    [InlineData("fa-IR", true)]
    [InlineData("ur-PK", true)]
    [InlineData("en-US", false)]
    [InlineData("de-DE", false)]
    [InlineData("ja-JP", false)]
    [InlineData("kk-KZ", false)]
    public void DirectionFollowsTheLanguage(string culture, bool rightToLeft)
    {
        Assert.Equal(rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            LayoutDirection.For(new CultureInfo(culture)));
    }

    [Theory]
    [InlineData("Ar")]
    [InlineData("HeIL")]
    [InlineData("FaIR")]
    [InlineData("UrPK")]
    public void TheFourNewLanguagesReadRightToLeft(string locale)
    {
        var parsed = (Locale)Enum.Parse(typeof(Locale), locale);
        Assert.Equal(FlowDirection.RightToLeft, LayoutDirection.For(LocaleManager.CultureFor(parsed)));
    }

    [Fact]
    public void EveryLanguageShipsInTheBuild()
    {
        // The language menu lists only what the app builds in (ShippedLanguages.cs), so a strings file
        // that never reached the build would quietly drop its row.
        var names = ShippedLanguages.ResourceNames(typeof(LocaleManager).Assembly);
        foreach (Locale locale in Enum.GetValues(typeof(Locale)))
            Assert.True(ShippedLanguages.Contains(names, LocaleManager.FileFor(locale)), locale + " is not in the build");
        Assert.Equal(28, Enum.GetValues(typeof(Locale)).Length);
    }

    [Theory]
    [InlineData("Ar")]
    [InlineData("HeIL")]
    [InlineData("FaIR")]
    [InlineData("UrPK")]
    public void EachNewLanguageWearsItsOwnFlag(string name)
    {
        // A locale the flag table does not know falls through to the US flag.
        OnSta(() =>
        {
            var draw = typeof(KillerShell.Controls.LanguageFlags).GetMethod("Draw",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            string Picture(Locale locale)
            {
                var drawings = new System.Windows.Media.DrawingCollection();
                draw.Invoke(null, new object[] { locale, drawings });
                return string.Join(";", drawings.Cast<System.Windows.Media.GeometryDrawing>()
                    .Select(g => g.Brush + "/" + g.Pen?.Brush + "/" + g.Geometry.Bounds));
            }
            Assert.NotEqual(Picture(Locale.EnUS), Picture((Locale)Enum.Parse(typeof(Locale), name)));
        });
    }

    [Fact]
    public void EveryWindowAndPopupTakesTheLanguagesDirection()
    {
        string app = Read("App.xaml.cs");
        int install = app.IndexOf("Services.LayoutDirection.Install();", StringComparison.Ordinal);
        Assert.True(install > 0, "App.OnStartup does not install the language direction");
        // Before the uninstall prompts, which open ahead of the main window. The silent install shows
        // no window and is dispatched earlier on purpose, ahead of every UI hook.
        int prompts = app.IndexOf("// Uninstall flags", StringComparison.Ordinal);
        Assert.True(prompts > 0, "App.OnStartup no longer marks the uninstall prompts");
        Assert.True(install < prompts);
        string wiring = Read("Services", "LayoutDirection.Wiring.cs");
        Assert.Contains("typeof(Window), FrameworkElement.LoadedEvent", wiring);
        Assert.Contains("typeof(ContextMenu), ContextMenu.OpenedEvent", wiring);
        Assert.Contains("typeof(ToolTip), ToolTip.OpenedEvent", wiring);
        Assert.Contains("LocaleManager.LocaleChanged += ApplyToOpenWindows;", wiring);
    }

    [Fact]
    public void TheLanguageMenuListsShippedLanguagesEachInItsOwnDirection()
    {
        string menu = Read("Shell", "Language.cs");
        Assert.Contains("ShippedLanguages.Ships(LocaleManager.FileFor(l.Loc))", menu);
        Assert.Contains("nameBlock.FlowDirection = LayoutDirection.For(new System.Globalization.CultureInfo(code));", menu);
    }

    [Fact]
    public void TheResizeGripDragsTheCornerItSitsIn()
    {
        Assert.Equal(16, LayoutDirection.GripHitTest(FlowDirection.RightToLeft));
        Assert.Equal(17, LayoutDirection.GripHitTest(FlowDirection.LeftToRight));
        Assert.Equal(Cursors.SizeNESW, LayoutDirection.GripCursor(FlowDirection.RightToLeft));
        Assert.Equal(Cursors.SizeNWSE, LayoutDirection.GripCursor(FlowDirection.LeftToRight));
    }

    // A dialog that sizes itself from its own edges measures the pointer in its mirrored layout,
    // where the left edge is on screen at the right, but Windows' hit-test codes name screen sides.
    [Theory]
    [InlineData(10, 11)] [InlineData(11, 10)]   // left, right
    [InlineData(13, 14)] [InlineData(14, 13)]   // top left, top right
    [InlineData(16, 17)] [InlineData(17, 16)]   // bottom left, bottom right
    [InlineData(12, 12)] [InlineData(15, 15)]   // top, bottom
    [InlineData(1, 1)]                          // client
    public void AnEdgeHitIsMirroredOnlyRightToLeft(int layout, int screen)
    {
        Assert.Equal(screen, LayoutDirection.MirrorHit(layout, FlowDirection.RightToLeft));
        Assert.Equal(layout, LayoutDirection.MirrorHit(layout, FlowDirection.LeftToRight));
    }

    [Fact]
    public void EveryHandMadeResizeDragsTheSideUnderThePointer()
    {
        // A position on the window itself isn't mirrored, so turning the edge around sized the far side
        // (RightToLeftWindowTests.cs and FileDialogWindowTests.cs measure it in a real window).
        foreach (string dialog in new[] { "FileDialog.xaml.cs", "EventDetailsDialog.xaml.cs" })
            Assert.DoesNotContain("MirrorHit(", Read("Controls", dialog));
        string picker = Read("Controls", "FolderPickerDialog.xaml.cs");
        Assert.Contains("LayoutDirection.GripHitTest(", picker);
        Assert.Contains("LayoutDirection.GripCursor(", picker);
        Assert.DoesNotContain("new IntPtr(17 /* HTBOTTOMRIGHT */)", picker);
        Assert.Contains("\"ResizeGripLines\"", Read("Shell", "Chrome.cs"));
    }

    [Fact]
    public void AFlyoutBesideARightToLeftTargetOpensOnTheWindow()
    {
        // WPF anchors a custom popup at a right-to-left target's visual top-right and still adds
        // the offset to the right, so every rail menu hung off the window's right edge.
        OnSta(() =>
        {
            var mirrored = new System.Windows.Controls.Border { FlowDirection = FlowDirection.RightToLeft };
            var plain = new System.Windows.Controls.Border();
            Assert.Equal(-48.0, KillerShell.Controls.FlyoutPlacement.ScreenX(8, 40, mirrored));
            Assert.Equal(8.0, KillerShell.Controls.FlyoutPlacement.ScreenX(8, 40, plain));
            Assert.Equal(8.0, KillerShell.Controls.FlyoutPlacement.ScreenX(8, 40, null));
        });
    }

    [Theory]
    // Paths read left to right in every language, as File Explorer's address bar does.
    [InlineData("Controls/FilePane.xaml", "ScopePathLabel")]
    [InlineData("Controls/FilePane.xaml", "RootPathBox")]
    [InlineData("Controls/FilePane.xaml", "AddressBox")]
    [InlineData("Controls/FilePane.xaml", "DetailsPathText")]
    [InlineData("Controls/FilePane.xaml", "EditorPathText")]
    [InlineData("Controls/FilePane.xaml", "EditorPathBox")]
    [InlineData("Controls/FolderPickerDialog.xaml", "PathBox")]
    [InlineData("Controls/TerminalProfilesDialog.xaml", "FolderBox")]
    // Commands and their arguments are code.
    [InlineData("Controls/RunDialog.xaml", "CommandRow")]
    [InlineData("Controls/TerminalProfilesDialog.xaml", "ExeBox")]
    [InlineData("Controls/TerminalProfilesDialog.xaml", "ArgsBox")]
    // Registry data: strings are often paths or commands, numbers and bytes are hex.
    [InlineData("Controls/RegistryValueEditDialog.xaml", "StringBox")]
    [InlineData("Controls/RegistryValueEditDialog.xaml", "MultiStringBox")]
    [InlineData("Controls/RegistryValueEditDialog.xaml", "NumberBox")]
    [InlineData("Controls/RegistryValueEditDialog.xaml", "BinaryBox")]
    // The English copyright line keeps its own order, so its sign stays in front.
    [InlineData("Shell/MainWindow.xaml", "FooterCopyright")]
    public void ThisFieldStaysLeftToRight(string file, string name)
    {
        string xaml = Read(file.Split('/'));
        Match tag = Regex.Match(xaml, "<[A-Za-z:]+\\s[^>]*x:Name=\"" + name + "\"[^>]*>");
        Assert.True(tag.Success, name + " not found in " + file);
        Assert.Contains("FlowDirection=\"LeftToRight\"", tag.Value);
    }

    [Theory]
    // The terminal draws its own glyph runs; mirrored, every character would read backwards.
    [InlineData("Terminal/TerminalControl.cs")]
    // Source code and text files read the way they were written.
    [InlineData("Editing/EditorControl.cs")]
    public void ThisControlPinsItselfLeftToRight(string file)
    {
        Assert.Matches(new Regex(@"\bFlowDirection = FlowDirection\.LeftToRight;"), Read(file.Split('/')));
    }

    [Fact]
    public void CodeBuiltFieldsStayLeftToRight()
    {
        // The event's raw XML.
        Assert.Contains("FlowDirection = FlowDirection.LeftToRight", Between(Read("Controls", "EventDetailsDialog.xaml.cs"), "var editor = new TextEditor", "};"));
        // The registry key path and the storage target are paths.
        Assert.Contains("pathHost.FlowDirection = FlowDirection.LeftToRight;", Read("Tools", "RegistryEditorControl.cs"));
        Assert.Contains("FlowDirection = FlowDirection.LeftToRight", Between(Read("Tools", "StorageAnalyzerControl.cs"), "_targetBox = new TextBox", "};"));
        // A keyboard's layout is physical, not reading order.
        Assert.Contains("board.FlowDirection = FlowDirection.LeftToRight;", Read("Shell", "KeyboardMapOverlay.cs"));
    }

    [Fact]
    public void TheFileDialogPathBoxAndChevronStayLeftToRight()
    {
        // A folder path reads left to right in every language, and the recent-locations chevron stays on its right.
        string dialog = Read("Controls", "FileDialog.xaml");
        int box = dialog.IndexOf("x:Name=\"PathBox\"", StringComparison.Ordinal);
        Assert.True(box > 0, "PathBox not found in FileDialog.xaml");
        int host = dialog.LastIndexOf("<Grid", box, StringComparison.Ordinal);
        int end = dialog.IndexOf('>', host);
        Assert.Contains("FlowDirection=\"LeftToRight\"", dialog.Substring(host, end - host));
    }

    private static string Between(string text, string start, string end)
    {
        int from = text.IndexOf(start, StringComparison.Ordinal);
        Assert.True(from >= 0, start + " not found");
        int to = text.IndexOf(end, from, StringComparison.Ordinal);
        return text.Substring(from, to - from);
    }

    private static void OnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new InvalidOperationException(failure.ToString());
    }

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine(RepoRoot(), Path.Combine(parts)));

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "KillerShell.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("KillerShell repository root not found.");
    }
}
