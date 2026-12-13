using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Shell;

namespace KillerShell.Tools
{
    /// <summary>Where the Background page reads and changes the wallpaper. No screen means all of them. Tests put their own here.</summary>
    internal interface IWallpaperStore
    {
        IReadOnlyList<DesktopNative.Screen> Screens();
        Wallpaper Of(string? screen);
        bool SetPicture(string? screen, string picture);
        bool ClearPicture();
        bool SetFit(WallpaperFit fit);
        bool SetBackground(Color color);
    }

    internal sealed class WindowsWallpaper : IWallpaperStore
    {
        public IReadOnlyList<DesktopNative.Screen> Screens() => [.. DesktopNative.Screens().OrderBy(screen => screen.Device, StringComparer.OrdinalIgnoreCase)];
        public Wallpaper Of(string? screen) => Wallpaper.Of(screen);

        public bool SetPicture(string? screen, string picture)
        {
            if (!Wallpaper.SetPicture(screen, picture)) return false;
            // The page reads the screens right after this. From a plain color, Windows took 400 ms on a test PC to say a
            // screen had the picture, though it said at once that all of them did.
            for (int i = 0; i < 30 && !Shows(); i++) Thread.Sleep(50);
            return true;

            bool Shows() => Screens().Where(one => screen == null || one.Id == screen)
                .All(one => string.Equals(Of(one.Id).Picture, picture, StringComparison.OrdinalIgnoreCase));
        }

        public bool ClearPicture() => Wallpaper.ClearPicture();
        public bool SetFit(WallpaperFit fit) => Wallpaper.SetFit(fit);
        public bool SetBackground(Color color) => Wallpaper.SetBackground(color);
    }

    /// <summary>The picture behind the desktop's icons, on every screen or one of them, how it fits, and the color around it.</summary>
    internal sealed class BackgroundPage : PcPage
    {
        internal static IWallpaperStore Store { get; set; } = new WindowsWallpaper();

        private static readonly (WallpaperFit Fit, string Key)[] Fits =
        [
            (WallpaperFit.Fill, "Str_Pc_FitFill"), (WallpaperFit.Fit, "Str_Pc_FitWhole"), (WallpaperFit.Stretch, "Str_Pc_FitStretch"),
            (WallpaperFit.Tile, "Str_Pc_FitTile"), (WallpaperFit.Center, "Str_Pc_FitCenter"), (WallpaperFit.Span, "Str_Pc_FitSpan"),
        ];

        private static readonly (string Key, uint Rgb)[] Swatches =
        [
            ("Str_Color_Black", 0x000000), ("Str_Color_Gray", 0x5D5A58), ("Str_Color_White", 0xFFFFFF), ("Str_Color_Red", 0xA4262C),
            ("Str_Color_Orange", 0xCA5010), ("Str_Color_Yellow", 0xE3C800), ("Str_Color_Green", 0x107C10), ("Str_Color_Teal", 0x038387),
            ("Str_Color_Blue", 0x004E8C), ("Str_Color_Purple", 0x5C2E91), ("Str_Color_Magenta", 0x9A0089),
        ];

        private sealed record State(IReadOnlyList<DesktopNative.Screen> Screens, DesktopNative.Screen Screen, Wallpaper Paper, bool Differ, BitmapSource? Picture);

        private const string Every = "";

        private readonly ComboBox _screens, _fits;
        private readonly Grid _screenRow;
        private readonly Border _frame = new() { HorizontalAlignment = HorizontalAlignment.Left, BorderThickness = new Thickness(1), Margin = new Thickness(0, 4, 0, 8) };
        private readonly WallpaperView _preview = new();
        private readonly TextBlock _name = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _clear;
        private readonly WrapPanel _colors = new();
        private string _chosen = Every;

        internal BackgroundPage()
        {
            _screens = Box<string>("BackgroundScreen", screen => { _chosen = screen; Refresh(); });
            _fits = Box<WallpaperFit>("BackgroundFit", fit => Change(() => Store.SetFit(fit)));
            _screenRow = Row("Str_Taskbar_WhichMonitor", _screens);

            _frame.SetResourceReference(Border.BorderBrushProperty, "ChipEdgeBrush");
            _frame.Child = _preview;
            _name.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 8) };
            buttons.Children.Add(Action("BackgroundBrowse", "Str_Run_Browse", Browse));
            _clear = Action("BackgroundClear", "Str_Pc_NoPicture", () => Change(Store.ClearPicture));
            _clear.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(_clear);

            Children.Add(_screenRow);
            Children.Add(_frame);
            Children.Add(Row("Str_Pc_Picture", _name));
            Children.Add(buttons);
            Children.Add(Row("Str_Pc_Fit", _fits));
            Children.Add(Row("Str_Pc_BackColor", _colors));
        }

        internal override string Id => "background";
        internal override string NameKey => "Str_Pc_Background";
        internal override int Glyph => 0xEB9F;
        internal override string WindowsPage => "personalization-background";

        internal override void Refresh() => Change(() => true);

        private void Change(Func<bool> change)
        {
            string chosen = _chosen;
            Run(change, () => Read(chosen), Show);
        }

        private static State? Read(string chosen)
        {
            var screens = Store.Screens();
            if (screens.Count == 0) return null;   // a session with no screen, as over a closed remote connection
            var one = screens.FirstOrDefault(screen => screen.Id == chosen);
            var screen = one ?? screens.FirstOrDefault(found => found.IsMain) ?? screens[0];
            var paper = Store.Of(screen.Id);
            bool differ = one == null && screens.Any(other => Store.Of(other.Id).Picture != paper.Picture);
            return new State(screens, screen, paper, differ, paper.Load(640));
        }

        private void Show(State? state)
        {
            if (state == null) return;
            Fill(_screens, state.Screens.Select(screen => (MainWindow.NameOf(screen), (object)screen.Id)).Prepend((Loc("Str_Pc_EveryMonitor"), Every)),
                state.Screens.Any(screen => screen.Id == _chosen) ? _chosen : Every);
            _screenRow.Visibility = Shown(state.Screens.Count > 1);

            var here = Pixels(state.Screen);
            double scale = Math.Min(240 / here.Width, 160 / here.Height);
            (_preview.Width, _preview.Height) = (Math.Round(here.Width * scale), Math.Round(here.Height * scale));
            _preview.Show(state.Paper, state.Picture, here, state.Screens.Select(Pixels).Aggregate(Rect.Union));

            string picture = state.Paper.Picture;
            _name.Text = state.Differ ? Loc("Str_Pc_PicturesDiffer") : picture.Length == 0 ? Loc("Str_Pc_NoPicture") : Services.BidiText.Isolate(Path.GetFileName(picture));
            _name.ToolTip = state.Differ || picture.Length == 0 ? null : picture;
            _clear.IsEnabled = state.Differ || picture.Length > 0;
            Fill(_fits, Fits.Select(fit => (Loc(fit.Key), (object)fit.Fit)), state.Paper.Fit);
            ShowColors(state.Paper.Background);
        }

        private static Rect Pixels(DesktopNative.Screen screen) => new(screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Width, screen.Bounds.Height);

        private void ShowColors(Color current)
        {
            var colors = Swatches.Select(swatch => (Name: Loc(swatch.Key), Color: Color.FromRgb((byte)(swatch.Rgb >> 16), (byte)(swatch.Rgb >> 8), (byte)swatch.Rgb))).ToList();
            // A color picked in Windows' own settings is listed too, by its number.
            if (colors.All(swatch => swatch.Color != current)) colors.Add(($"#{current.R:X2}{current.G:X2}{current.B:X2}", current));
            while (_colors.Children.Count > colors.Count) _colors.Children.RemoveAt(_colors.Children.Count - 1);
            for (int i = 0; i < colors.Count; i++)
            {
                if (i == _colors.Children.Count) _colors.Children.Add(Swatch());
                var dot = (MainWindow.AccentDot)_colors.Children[i];
                dot.Background = new SolidColorBrush(colors[i].Color);
                dot.Tag = colors[i].Color == current ? "on" : null;
                dot.ToolTip = colors[i].Name;
                AutomationProperties.SetName(dot, colors[i].Name);
            }
        }

        private MainWindow.AccentDot Swatch()
        {
            var dot = new MainWindow.AccentDot { Style = (Style)Application.Current.FindResource("CardSwatch") };
            dot.Click += (_, _) => { var color = ((SolidColorBrush)dot.Background).Color; Change(() => Store.SetBackground(color)); };
            return dot;
        }

        private void Browse()
        {
            string current = _name.ToolTip as string ?? "";
            var picker = new FileDialog(FileDialogMode.Open)
            {
                Title = Loc("Str_Pc_PictureTitle"),
                Filter = Loc("Str_QA_Pictures") + "|*.jpg;*.jpeg;*.jpe;*.jfif;*.png;*.bmp;*.dib;*.gif;*.tif;*.tiff;*.wdp",
                InitialDirectory = current.Length > 0 && File.Exists(current) ? Path.GetDirectoryName(current) : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            };
            if (picker.ShowDialog(Window.GetWindow(this)) == true) Use(picker.FileName);
        }

        /// <summary>Puts a picture on the chosen screen, or on all of them.</summary>
        internal void Use(string picture)
        {
            string? screen = _chosen == Every ? null : _chosen;
            Change(() => Store.SetPicture(screen, picture));
        }
    }
}
