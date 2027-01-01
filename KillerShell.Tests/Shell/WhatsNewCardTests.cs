using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// The What's new card's header is the title bar, as in KillerPDF: one row of the title bar's height
/// with the title bar's icon and wordmark at the same size and in the same place, the box and Got it
/// small on the right, and the notes pane dropped so the gap under the icon matches the gap over it.
/// 98SE's title bar is lower than the logo, so there the row is as high as that. Runs the real main window
/// off screen and opens the card with this version's notes. KSH_WHATSNEW_SHOTS names a folder for
/// PNG renders of the card on each theme and the measurements.
/// </summary>
[Trait("Category", "Window")]
public sealed class WhatsNewCardTests
{
    [Fact]
    public Task TheHeaderIsTheTitleBarOnEveryTheme()
        => RuntimeComponentProcess.Run(nameof(WhatsNewCardScenario), 120000);
}

public static class WhatsNewCardScenario
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly List<string> Failures = new();
    private static readonly StringBuilder Log = new();

    public static void Run()
    {
        string? shots = Environment.GetEnvironmentVariable("KSH_WHATSNEW_SHOTS");
        if (shots is { Length: > 0 }) Directory.CreateDirectory(shots); else shots = null;
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string root = Path.Combine(Path.GetTempPath(), "shell-whatsnew-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var app = RuntimeComponentProcess.StartApplication();
        var settings = new Dictionary<string, string>
        {
            ["HomeFolder"] = root, ["EscQuit"] = "quit", ["RememberTabs"] = "0",
            ["CheckForUpdatesOnStartup"] = "0", ["CloseToTray"] = "0", ["ShowWhatsNew"] = "0"
        };
        ThemeManager.GetSetting = key => settings.TryGetValue(key, out var value) ? value : null;
        ThemeManager.SetSetting = (key, value) => settings[key] = value;
        ThemeManager.Initialize();
        ThemeManager.Apply(Theme.Dark);
        var window = new MainWindow
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000,
            Width = 1100, Height = 800, ShowActivated = false, ShowInTaskbar = false
        };
        try
        {
            window.Show();
            Pump(900);
            string version = ReleaseNotes.Normalize(AppInfo.Version);
            var notes = ReleaseNotes.LoadEmbedded(typeof(MainWindow).Assembly, version)
                ?? throw new InvalidOperationException("No embedded notes for " + version + ".");
            typeof(MainWindow).GetMethod("ShowWhatsNew", Any)!.Invoke(window, new object[] { notes });
            Pump(900);

            // The theme picker's own step (ThemeFlyout.cs): ThemeManager.Apply inside its crossfade. Every
            // 98SE difference is a theme resource, so no chrome call follows it.
            foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.TrashPolka, Theme.SE98 })
            {
                KillerShell.Controls.AppMark.Art = theme == Theme.SE98 ? KillerFamily.Controls.WordmarkArt.Own : null;
                ThemeManager.Apply(theme);
                Pump(700);
                Check(window, theme);
                Save(window, shots, "whatsnew-" + theme.ToString().ToLowerInvariant());
            }
            ThemeManager.Apply(Theme.Dark);
        }
        finally
        {
            window.Close();
            Pump(300);
            app.Shutdown();
            SynchronizationContext.SetSynchronizationContext(context);
            try { Directory.Delete(root, true); } catch (IOException) { }
            if (shots != null) File.WriteAllText(Path.Combine(shots, "whatsnew-measurements.txt"), Log.ToString());
        }
        Console.Write(Log.ToString());
        if (Failures.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, Failures) + Environment.NewLine + Log);
    }

    private static void Check(MainWindow window, Theme theme)
    {
        var header = (FrameworkElement)window.FindName("WhatsNewHeader");
        var logo = (FrameworkElement)window.FindName("WhatsNewLogo");
        var actions = (FrameworkElement)window.FindName("WhatsNewActions");
        var notes = (FrameworkElement)window.FindName("WhatsNewNotes");
        var gotIt = (FrameworkElement)window.FindName("WhatsNewGotIt");
        var check = (FrameworkElement)window.FindName("WhatsNewShowCheck");
        var caption = (FrameworkElement)window.FindName("WhatsNewCaption");
        double bar = window.TryFindResource("TitleBarHeight") is double b ? b : 29;
        string when = theme.ToString();
        if (theme != Theme.SE98 && Math.Abs(header.ActualHeight - bar) > 0.5) Failures.Add($"{when}: the header is {header.ActualHeight:0.#} tall, want the title bar's {bar:0.#}.");
        if (gotIt.ActualHeight > 24.5) Failures.Add($"{when}: Got it is {gotIt.ActualHeight:0.#} tall, want KillerPDF's small button.");
        Rect h = Bounds(header, window), n = Bounds(notes, window), a = Bounds(actions, window), g = Bounds(gotIt, window);
        if (a.Right > h.Right + 0.5) Failures.Add($"{when}: the buttons run past the header.");
        Log.AppendLine($"{when}: header {h.Height:0.#} (bar {bar:0.#}), Got it {g.Width:0.#}x{g.Height:0.#}, box {check.ActualHeight:0.#}, notes start {n.Top - h.Bottom:0.#} under the header, logo {(logo.IsVisible ? "shown" : "hidden")}, caption {caption.ActualHeight:0.#}.");
        if (theme == Theme.SE98)
        {
            if (!caption.IsVisible || caption.ActualHeight < 1) Failures.Add("98SE: the card has no caption band.");
            var mark = (KillerShell.Controls.AppMark)window.FindName("WhatsNewMark");
            if (!mark.HasPiece || logo.IsVisible) Failures.Add("98SE: the header doesn't have the icon and name in one piece.");
            if (mark.ActualHeight > h.Height + 0.5 || mark.DesiredSize.Height > h.Height + 0.5) Failures.Add($"98SE: the logo needs {mark.DesiredSize.Height:0.#}, and the header is {h.Height:0.#} tall.");
            if (Math.Abs(n.Top - h.Bottom) > 0.5) Failures.Add($"98SE: the notes sit {n.Top - h.Bottom:0.#} under the header, want 0.");
            return;
        }
        if (caption.ActualHeight > 0.5) Failures.Add($"{when}: a caption band shows outside 98SE.");
        if (!logo.IsVisible) { Failures.Add($"{when}: the header has no logo."); return; }
        // The card's icon and wordmark sit where the title bar's do, measured from each row's top-left.
        var titleIcon = (FrameworkElement)window.FindName("TitleIcon");
        var titleWord = (FrameworkElement)window.FindName("LogoBar");
        var title = (FrameworkElement)VisualTreeHelper.GetParent((DependencyObject)window.FindName("TitleMark"));
        var cardIcon = (FrameworkElement)window.FindName("WhatsNewIcon");
        var cardWord = (FrameworkElement)((Panel)logo).Children[2];
        Rect t = Bounds(title, window);
        foreach (var (mine, theirs, name) in new[] { (cardIcon, titleIcon, "icon"), (cardWord, titleWord, "wordmark") })
        {
            Rect mr = Bounds(mine, window), tr = Bounds(theirs, window);
            Vector d = (mr.TopLeft - h.TopLeft) - (tr.TopLeft - t.TopLeft);
            Log.AppendLine($"  {name}: card {mr.Left - h.Left:0.##},{mr.Top - h.Top:0.##} {mr.Width:0.##}x{mr.Height:0.##}; title bar {tr.Left - t.Left:0.##},{tr.Top - t.Top:0.##} {tr.Width:0.##}x{tr.Height:0.##}");
            // The wordmark drops below the title bar's height, so only its X is the title bar's.
            if (Math.Abs(d.X) > 0.5 || (name == "icon" && Math.Abs(d.Y) > 0.5)) Failures.Add($"{when}: the card's {name} sits {d.X:0.#},{d.Y:0.#} off the title bar's.");
            if (Math.Abs(mr.Width - tr.Width) > 0.5 || Math.Abs(mr.Height - tr.Height) > 0.5)
                Failures.Add($"{when}: the card's {name} is {mr.Width:0.#}x{mr.Height:0.#}, the title bar's {tr.Width:0.#}x{tr.Height:0.#}.");
        }
        // The gap under the icon down to the notes matches the gap over it.
        Rect icon = Bounds(cardIcon, window);
        double over = icon.Top - h.Top, under = n.Top - icon.Bottom;
        Log.AppendLine($"  gap over icon {over:0.##}, under icon to notes {under:0.##}");
        if (Math.Abs(over - under) > 1) Failures.Add($"{when}: {over:0.#} over the icon and {under:0.#} under it to the notes.");

        // The foot of "Killer" sits on the line of the box's label, measured in drawn pixels.
        var root = (FrameworkElement)window.Content;
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var word = (TextBlock)((Panel)cardWord).Children[1];
        var killer = (Run)word.Inlines.FirstInline;
        Rect k0 = killer.ContentStart.GetCharacterRect(LogicalDirection.Forward), k1 = killer.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
        Rect killerBox = word.TransformToAncestor(root).TransformBounds(new Rect(k0.Left, k0.Top, k1.Right - k0.Left, k1.Bottom - k0.Top));
        var label = (TextBlock)((ContentControl)check).Content;
        Rect labelBox = Bounds(label, root);
        // "Show" has no descender; its first 24px are the word. On Light the next word's marker stroke reaches under "er".
        double killerFoot = InkFoot(bitmap, killerBox.Left, killerBox.Left + killerBox.Width / 2, h.Top, h.Bottom + 12, ((SolidColorBrush)killer.Foreground).Color);
        double labelFoot = InkFoot(bitmap, labelBox.Left, labelBox.Left + 24, labelBox.Top, labelBox.Bottom, ((SolidColorBrush)label.Foreground).Color);
        Log.AppendLine($"  ink foot: Killer {killerFoot - h.Top:0}, box label {labelFoot - h.Top:0} (from the header top)");
        if (Math.Abs(killerFoot - labelFoot) > 1) Failures.Add($"{when}: the foot of Killer is {killerFoot - labelFoot:0} px off the box label's.");
    }

    // Lowest pixel row in the box holding at least two pixels near the text color.
    private static double InkFoot(BitmapSource bitmap, double left, double right, double top, double bottom, Color ink)
    {
        int x0 = (int)Math.Floor(left), x1 = (int)Math.Ceiling(right), y0 = (int)Math.Floor(top), y1 = (int)Math.Ceiling(bottom);
        int w = x1 - x0, hgt = y1 - y0;
        var px = new byte[w * hgt * 4];
        bitmap.CopyPixels(new Int32Rect(x0, y0, w, hgt), px, w * 4, 0);
        for (int y = hgt - 1; y >= 0; y--)
        {
            int hits = 0;
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                int db = px[i] - ink.B, dg = px[i + 1] - ink.G, dr = px[i + 2] - ink.R;
                if (db * db + dg * dg + dr * dr < 60 * 60) hits++;
            }
            if (hits >= 2) return y0 + y + 1;
        }
        return double.NaN;
    }

    private static Rect Bounds(FrameworkElement element, Visual root) =>
        element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));

    private static void Save(MainWindow window, string? folder, string name)
    {
        if (folder == null) return;
        var overlay = (Panel)window.FindName("WhatsNewOverlay");
        var card = (FrameworkElement)overlay.Children[0];
        var root = (FrameworkElement)window.Content;
        Rect r = Bounds(card, root);
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        int x = (int)Math.Max(0, r.Left - 12), y = (int)Math.Max(0, r.Top - 12);
        int w = (int)Math.Min(r.Width + 24, root.ActualWidth - x), hgt = (int)Math.Min(r.Height + 24, root.ActualHeight - y);
        var crop = new CroppedBitmap(bitmap, new Int32Rect(x, y, w, hgt));
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(crop));
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        png.Save(file);
    }

    private static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
