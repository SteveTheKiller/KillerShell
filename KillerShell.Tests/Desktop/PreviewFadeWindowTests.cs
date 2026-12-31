using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Tests.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// The previews on their real surfaces, with live pictures of pretend programs' windows: they fade in and out, from one button to
/// the next, and leave nothing however a fade is cut short. Moves no pointer, so it runs on a hidden desktop too. With
/// KILLERSHELL_UI_EVIDENCE set, each form and the fades are saved as Windows puts them together.
/// </summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class PreviewFadeWindowTests
{
    [Fact]
    public Task ThePreviewsFadeAndLeaveNothingBehind() => RuntimeComponentProcess.Run(nameof(PreviewFadeScenario), 240000);
}

public static class PreviewFadeScenario
{
    private static readonly BarShape Shape = new(BarEdge.Bottom, 40);

    public static void Run()
    {
        RuntimeComponentProcess.StartApplication();
        ThemeManager.Apply(Theme.Dark);
        LayoutDirection.Install();
        ThemeMotif.EnableForAllWindows();
        // Drawn by WPF itself, since a hidden desktop has nothing to show from the graphics card.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        Anim.Enabled = true;
        Anim.Speed = 1;

        var programs = PreviewBoxScenario.Windows.Concat([("Paint", 1200, 750, Colors.Teal)]).Select(look =>
        {
            var window = new Window { Title = look.Item1, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Left = 40, Top = 20, Width = look.Item2, Height = look.Item3, Content = new Drawn(look) };
            window.Show();
            return window;
        }).ToList();
        OpenWindow Of(Window window) => new(new WindowInteropHelper(window).Handle, window.Title, IntPtr.Zero, false, new TaskApp("", window.Title, ""));

        var screen = DesktopNative.Screens().First(one => one.IsMain).Bounds;
        Button one = new() { Width = 160, Content = "one" }, two = new() { Width = 160, Content = "two" };
        var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(500, 0, 0, 0) };
        strip.Children.Add(one);
        strip.Children.Add(two);
        var bar = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Background = Brushes.DimGray, Left = 0, Top = screen.Height - 40, Width = screen.Width, Height = 40, Content = strip };
        bar.Show();
        Views.Pump(500);

        var settings = new Dictionary<string, string?>();
        using var icons = new WindowIcons();
        var previews = new TaskPreviews(bar, icons, name => settings.TryGetValue(name, out var value) ? value : null);
        List<PreviewSurface> Surfaces() => [.. Application.Current.Windows.OfType<PreviewSurface>()];
        PreviewSurface Up() => Surfaces().Single(surface => surface.IsUp);
        void Click(Button button, params Window[] windows) => previews.Toggle(button, new TaskGroup("", new TaskApp("", "", ""), [.. windows.Select(Of)]), Shape, keyboard: false);
        void NothingLeft(string when)
        {
            foreach (var surface in Surfaces())
            {
                Assert.True(DesktopNative.IsCloaked(surface.Handle), "A surface is still in sight " + when);
                Assert.True(!surface.IsUp && !surface.IsFading, "A surface is still open " + when);
                Assert.Empty(surface.Box.Cells);
                Assert.Equal(0, surface.Box.Opacity);
                // Even in sight it would be empty.
                Assert.Equal(0, PreviewBoxScenario.Alpha(Views.Picture((FrameworkElement)surface.Content)).Cast<int>().Max());
            }
        }

        // Each form, as Windows puts it together.
        foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98, Theme.TrashPolka })
        {
            ThemeManager.Apply(theme);
            foreach (var (form, look) in PreviewBoxScenario.Forms)
                foreach (int count in new[] { 1, 2, 3 })
                {
                    settings[PreviewLook.FrameSetting] = look.Frame ? "1" : "0";
                    settings[PreviewLook.TitleSetting] = look.Title ? "1" : "0";
                    Click(one, [.. programs.Take(count)]);
                    Views.Pump(350);
                    var up = Up();
                    Assert.False(DesktopNative.IsCloaked(up.Handle), "The previews never came into sight.");
                    Assert.Equal(1, up.Box.Opacity);
                    Assert.Equal(screen.Height - 40 - 8, up.Area.Bottom);
                    Assert.True(DesktopNative.BoundsOf(up.Handle).Bottom <= screen.Height - 40, "The shadow lies on the bar.");
                    Pictures(up, programs, count);
                    Views.Write(Together([up], up), $"real-{theme}-{form}-{count}".ToLowerInvariant());
                    previews.Dismiss();
                    Views.Pump(350);
                    NothingLeft("after closing");
                }
        }
        settings.Clear();
        ThemeManager.Apply(Theme.Dark);

        // In, on to the next button, and out. Never both at full strength. At a quarter of the speed: a copy of the screen takes
        // longer than a frame.
        Anim.Speed = 0.25;
        Click(one, programs[0]);
        Film("in", 900,() => [.. Surfaces().Where(s => !DesktopNative.IsCloaked(s.Handle))]);
        var first = Up();
        Click(two, programs[1], programs[3]);
        Assert.Equal(2, Surfaces().Count);
        Assert.NotSame(first, Up());
        Assert.True((ExtendedStyle(first.Handle) & 0x20) != 0, "The pictures that go are still in the pointer's way.");
        var both = Film("next", 900,() => [.. Surfaces().Where(s => !DesktopNative.IsCloaked(s.Handle))]);
        Assert.True(both.Any(frame => frame.Count(o => o is > 0.05 and < 0.95) == 2), "They didn't fade over each other: " + Say(both));
        Assert.DoesNotContain(both, frame => frame.Count(o => o > 0.95) == 2);
        Assert.True(DesktopNative.IsCloaked(first.Handle));
        previews.Dismiss();
        var going = Film("out", 900,() => [.. Surfaces().Where(s => !DesktopNative.IsCloaked(s.Handle))]);
        Assert.True(going.Count(frame => frame.Count == 1 && frame[0] is > 0.05 and < 0.95) >= 2, "They didn't fade out: " + Say(going));
        Assert.Empty(going.Last());
        NothingLeft("after the fades");
        Anim.Speed = 1;

        // With the keyboard in them, the picture it is on has its close button on the corner, and the picture makes room for it.
        previews.Toggle(one, new TaskGroup("", new TaskApp("", "", ""), [Of(programs[0]), Of(programs[1])]), Shape, keyboard: true);
        Views.Pump(500);
        var keyed = Up();
        Assert.True(keyed.IsActive, "The keyboard isn't in the previews.");
        Assert.True(keyed.Box.Cells.First().IsKeyboardFocused, "The keyboard isn't on the first picture.");
        var corners = PreviewBoxScenario.Inside<Border>(keyed.Box).Where(border => border.Child is Button).ToList();
        Assert.Equal([Visibility.Visible, Visibility.Hidden], corners.Select(corner => corner.Visibility));
        Views.Write(Together([keyed], keyed), "real-dark-keyboard");
        var spot = LivePictures.PixelsOf(corners[0], (FrameworkElement)keyed.Content, 1);
        int under = ((spot.Top + 3) * DesktopNative.BoundsOf(keyed.Handle).Width + spot.Left + 3) * 4;
        Assert.True(Print(keyed)[under] < 0x60, "The picture lies over its close button.");
        previews.Dismiss();
        Views.Pump(350);
        NothingLeft("after the keyboard");

        // Minimized ones, alone and beside others, and one whose picture Windows doesn't have.
        programs[1].WindowState = WindowState.Minimized;
        Views.Pump(500);
        previews.Toggle(one, new TaskGroup("", new TaskApp("", "", ""), [Of(programs[1])]), Shape, keyboard: false);
        Views.Pump(350);
        var small = Up();
        Assert.Equal("90x150", Sizes(small));   // as it was before
        Views.Write(Together([small], small), "real-dark-minimized-1");
        previews.Dismiss();
        Views.Pump(350);
        previews.Toggle(one, new TaskGroup("", new TaskApp("", "", ""), [Of(programs[0]), Of(programs[1]), new OpenWindow(new IntPtr(1), "No picture", IntPtr.Zero, false, new TaskApp("", "No picture", ""))]), Shape, keyboard: false);
        Views.Pump(350);
        Assert.Equal("240x135 90x150 0x0", Sizes(Up()));
        Assert.Equal(["No picture"], PreviewBoxScenario.Inside<TextBlock>(Up().Box).Select(text => text.Text).Where(text => text.Contains("No picture")).Select(_ => "No picture"));
        Views.Write(Together([Up()], Up()), "real-dark-mixed");
        previews.Dismiss();
        Views.Pump(350);
        NothingLeft("after minimized ones");
        programs[1].WindowState = WindowState.Normal;
        Views.Pump(300);

        // One that changes its size while its picture is open: the picture takes the new shape, whole.
        double usual = programs[0].Width;
        Click(one, programs[0]);
        Views.Pump(350);
        Assert.Equal("240x135", Sizes(Up()));
        programs[0].Width = programs[0].Height / 2;
        Views.Pump(900);
        Assert.Equal("75x150", Sizes(Up()));
        Pictures(Up(), programs, 1);
        Views.Write(Together([Up()], Up()), "real-dark-reshaped");
        previews.Dismiss();
        programs[0].Width = usual;
        Views.Pump(350);
        NothingLeft("after one changed its size");

        // One that started minimized, so nobody has ever seen it.
        var never = new Window { Title = "Never seen", ShowInTaskbar = false, ShowActivated = false, Width = 900, Height = 600, WindowState = WindowState.Minimized };
        never.Show();
        Views.Pump(500);
        previews.Toggle(one, new TaskGroup("", new TaskApp("", "", ""), [Of(programs[0]), Of(never)]), Shape, keyboard: false);
        Views.Pump(350);
        Views.Write(Together([Up()], Up()), "real-dark-never-seen");
        Assert.Equal("240x135 0x0", Sizes(Up()));
        Assert.Contains(PreviewBoxScenario.Inside<TextBlock>(Up().Box), text => text.Text.Contains("Never seen"));
        previews.Dismiss();
        never.Close();
        Views.Pump(350);

        // A fade that is cut short, over and over.
        for (int i = 0; i < 12; i++)
        {
            Click(i % 2 == 0 ? one : two, programs[i % 3], programs[3]);
            Views.Pump(20 + i * 13);
            if (i % 3 == 0) { previews.Dismiss(); Views.Pump(30); }
        }
        previews.Dismiss();
        Views.Pump(450);
        NothingLeft("after many cut short");
        Assert.True(Surfaces().Count <= 2);

        // One whose end never comes, as while the screen is locked.
        Click(one, programs[0]);
        Views.Pump(350);
        var stuck = Up();
        previews.Dismiss();
        Views.Pump(40);
        stuck.Box.BeginAnimation(UIElement.OpacityProperty, null);
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }   // its clock goes, and the end with it
        Assert.False(DesktopNative.IsCloaked(stuck.Handle));
        Views.Pump(400);
        NothingLeft("after a fade that never ended");

        // The old fault: something brings a closed one back. It is empty, and goes again.
        DesktopNative.Cloak(stuck.Handle, false);
        Views.Pump(200);
        Assert.Equal(0, Print(stuck).Max(value => (int)value));
        previews.KeepAway();
        NothingLeft("after coming back");

        // Its window closes: no picture, nothing on the screen.
        Click(one, programs[3]);
        Views.Pump(350);
        Assert.True(previews.IsUp);
        programs[3].Close();
        Views.Pump(800);
        Assert.False(previews.IsUp, "The previews stay without a picture.");
        NothingLeft("after its window closed");

        // No picture to begin with: resting shows nothing, and a click offers the names.
        var blank = new OpenWindow(new IntPtr(1), "Gone", IntPtr.Zero, false, new TaskApp("", "Gone", ""));
        var surface = Surfaces()[0];
        Assert.False(surface.Fill([blank, blank], one, Shape, new WindowInteropHelper(bar).Handle, 240, new PreviewLook(false, false), asked: false));
        NothingLeft("without any picture");
        previews.Toggle(one, new TaskGroup("", new TaskApp("", "", ""), [blank, blank]), Shape, keyboard: false);
        Views.Pump(350);
        Assert.Equal(2, PreviewBoxScenario.Inside<TextBlock>(Up().Box).Count(text => text.Text.Contains("Gone")));
        previews.Dismiss();
        Views.Pump(350);

        // Turned off, sizes and animations: names at once, and gone at once.
        Anim.Enabled = false;
        settings[PreviewSize.Setting] = PreviewSize.Off;
        Click(one, programs[0], programs[1]);
        Views.Pump(60);
        Assert.Equal(1, Up().Box.Opacity);
        Assert.False(DesktopNative.IsCloaked(Up().Handle));
        Assert.Equal(2, Up().Box.Cells.Count());
        previews.Dismiss();
        NothingLeft("at once with animations off");

        previews.Leave();
        Assert.Empty(Application.Current.Windows.OfType<PreviewSurface>());
    }

    private static string Sizes(PreviewSurface surface) => string.Join(" ", PreviewBoxScenario.Inside<Border>(surface.Box)
        .Where(border => border.Background is SolidColorBrush { Color: { A: 1 } }).Select(place => $"{place.ActualWidth}x{place.ActualHeight}"));

    private static string Say(List<List<double>> frames) => string.Join(" ", frames.Select(frame => "[" + string.Join(", ", frame.Select(o => o.ToString("0.00"))) + "]"));

    /// <summary>The middle of each picture has the color of its window, so Windows did draw it.</summary>
    private static void Pictures(PreviewSurface surface, List<Window> programs, int count)
    {
        var sheet = (FrameworkElement)surface.Content;
        var pixels = Print(surface);
        int wide = DesktopNative.BoundsOf(surface.Handle).Width;
        var places = PreviewBoxScenario.Inside<Border>(surface.Box).Where(border => border.Background is SolidColorBrush { Color: { A: 1 } }).ToList();
        Assert.Equal(count, places.Count);
        for (int i = 0; i < count; i++)
        {
            var at = LivePictures.PixelsOf(places[i], sheet, DesktopNative.ScaleOf(surface.Handle));
            var color = ((Drawn)programs[i].Content).Look.Color;
            int pixel = ((at.Top + 2) * wide + at.Left + at.Width * 9 / 10) * 4;
            Assert.True(Math.Abs(pixels[pixel] - color.B) < 40 && Math.Abs(pixels[pixel + 2] - color.R) < 40, $"Picture {i} isn't drawn: {pixels[pixel + 2]},{pixels[pixel + 1]},{pixels[pixel]}");
        }
    }

    /// <summary>What is seen, and how solid each is, until the time is up.</summary>
    private static List<List<double>> Film(string name, int milliseconds, Func<List<PreviewSurface>> seen)
    {
        var frames = new List<List<double>>();
        var pictures = new List<(long At, BitmapSource Picture)>();
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < milliseconds)
        {
            Views.Pump(12);
            var surfaces = seen();
            frames.Add([.. surfaces.Select(surface => surface.Box.Opacity)]);
            pictures.Add((clock.ElapsedMilliseconds, Together(surfaces, null)));
        }
        for (int i = 0; i < pictures.Count; i++) Views.Write(pictures[i].Picture, $"film-{name}-{i:00}-{pictures[i].At:000}ms");
        return frames;
    }

    /// <summary>The surfaces over a pretend desktop. The colors are what Windows itself put together, live pictures included;
    /// how much shows through comes from the drawing and each fade's opacity, which such a copy leaves out.</summary>
    private static BitmapSource Together(List<PreviewSurface> surfaces, PreviewSurface? around)
    {
        var screen = DesktopNative.Screens().First(one => one.IsMain).Bounds;
        var frame = around != null ? DesktopNative.BoundsOf(around.Handle) : new DesktopNative.Rect { Left = 330, Top = screen.Height - 230, Right = 960, Bottom = screen.Height - 20 };
        int wide = frame.Width, high = frame.Height;
        var all = new byte[wide * high * 4];
        for (int y = 0; y < high; y++) for (int x = 0; x < wide; x++)
        {
            int at = (y * wide + x) * 4;
            bool onBar = frame.Top + y >= screen.Height - 40;
            double way = (double)(x + y) / (wide + high);
            all[at] = (byte)(onBar ? 0x30 : 0xD8 - way * 0x1C); all[at + 1] = (byte)(onBar ? 0x2C : 0xB8 + way * 0x21); all[at + 2] = (byte)(onBar ? 0x2A : 0x8F + way * 0x5A); all[at + 3] = 255;
        }
        foreach (var surface in surfaces)
        {
            var at = DesktopNative.BoundsOf(surface.Handle);
            var sheet = (FrameworkElement)surface.Content;
            var colors = Print(surface);
            var drawn = PreviewBoxScenario.Alpha(Views.Picture(sheet));
            var places = PreviewBoxScenario.Inside<Border>(surface.Box).Where(border => border.Background is SolidColorBrush { Color: { A: 1 } })
                .Select(place => LivePictures.PixelsOf(place, sheet, 1)).ToList();
            for (int y = 0; y < at.Height; y++) for (int x = 0; x < at.Width; x++)
            {
                int toX = at.Left + x - frame.Left, toY = at.Top + y - frame.Top;
                if (toX < 0 || toY < 0 || toX >= wide || toY >= high) continue;
                bool picture = places.Any(place => x >= place.Left && x < place.Right && y >= place.Top && y < place.Bottom);
                double solid = Math.Max(y < drawn.GetLength(0) && x < drawn.GetLength(1) ? drawn[y, x] / 255.0 : 0, picture ? surface.Box.Opacity : 0);
                int from = (y * at.Width + x) * 4, to = (toY * wide + toX) * 4;
                for (int c = 0; c < 3; c++) all[to + c] = (byte)Math.Min(255, colors[from + c] + all[to + c] * (1 - solid));
            }
        }
        return BitmapSource.Create(wide, high, 96, 96, PixelFormats.Bgr32, null, all, wide * 4);
    }

    /// <summary>A copy of a window from Windows' own drawing of it, over black.</summary>
    private static byte[] Print(PreviewSurface surface)
    {
        var at = DesktopNative.BoundsOf(surface.Handle);
        var about = new BitmapHead { Size = 40, Width = at.Width, Height = -at.Height, Planes = 1, Bits = 32 };
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero), bitmap = CreateDIBSection(dc, ref about, 0, out IntPtr bits, IntPtr.Zero, 0), before = SelectObject(dc, bitmap);
        try
        {
            Assert.True(PrintWindow(surface.Handle, dc, 2));   // PW_RENDERFULLCONTENT
            var pixels = new byte[at.Width * at.Height * 4];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 0;
            return pixels;
        }
        finally { SelectObject(dc, before); DeleteObject(bitmap); DeleteDC(dc); }
    }

    private static long ExtendedStyle(IntPtr window) => DesktopNative.ExtendedStyle(window);

    private sealed class Drawn((string, int, int, Color) look) : FrameworkElement
    {
        internal (string Title, int Width, int Height, Color Color) Look { get; } = look;
        protected override void OnRender(DrawingContext context) => PreviewBoxScenario.Draw(context, Look);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHead { internal int Size, Width, Height; internal short Planes, Bits; internal int Compression, ImageSize, X, Y, Used, Important; }

    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr dc, int flags);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapHead about, int usage, out IntPtr bits, IntPtr section, int offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
}
