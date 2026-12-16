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
using KillerShell.Services;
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
        Slideshow? Slides();
        bool SetSlides(Slideshow slides);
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
        public Slideshow? Slides() => Wallpaper.Slides();
        public bool SetSlides(Slideshow slides) => Wallpaper.SetSlides(slides);
    }

    /// <summary>The picture behind the desktop's icons, on every screen or one of them, how it fits, and the color around it.</summary>
    internal sealed class BackgroundPage : PcPage
    {
        internal static IWallpaperStore Store { get; set; } = new WindowsWallpaper();
        internal static IColorModeStore Modes { get; set; } = new WindowsColorMode();

        // Light, dark, and the mix Windows ships with: dark Windows around light apps. The mix is offered only while it is in use.
        private const int Light = 0, Dark = 1, Mixed = 2;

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

        private sealed record State(IReadOnlyList<DesktopNative.Screen> Screens, DesktopNative.Screen Screen, Wallpaper Paper, bool Differ, BitmapSource? Picture, Slideshow? Slides, ColorModes Modes);

        private const string Every = "";
        private const int FirstMinutes = 30;
        private static readonly int[] Turns = [1, 10, 30, 60, 360, 1440];

        private readonly ComboBox _screens, _fits, _mode;
        private readonly Grid _screenRow;
        private readonly Border _frame = new() { HorizontalAlignment = HorizontalAlignment.Left, BorderThickness = new Thickness(1), Margin = new Thickness(0, 4, 0, 8) };
        private readonly WallpaperView _preview = new();
        private readonly TextBlock _name = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _clear, _use;
        private readonly WrapPanel _colors = new();
        private readonly TextBox _code = Field("BackgroundCode");
        private Color? _color;
        private string _chosen = Every;
        private readonly TextBlock _folder = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        private readonly ComboBox _turns;
        private readonly CheckBox _shuffle;
        private readonly Button _stop;
        private Slideshow? _slides;
        private string _picture = "";

        internal BackgroundPage()
        {
            _screens = Box<string>("BackgroundScreen", screen => { _chosen = screen; Refresh(); });
            _fits = Box<WallpaperFit>("BackgroundFit", fit => Change(() => Store.SetFit(fit)));
            _screenRow = Row("Str_Taskbar_WhichMonitor", _screens);

            _frame.SetResourceReference(Border.BorderBrushProperty, "ChipEdgeBrush");
            _frame.Child = _preview;
            _name.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _clear = Action("BackgroundClear", "Str_Pc_NoPicture", () => Change(Store.ClearPicture));

            // Any color can be typed in as a web page writes it.
            _code.FlowDirection = FlowDirection.LeftToRight;
            _code.MaxLength = 7;
            _code.Width = 90;
            _use = Action("BackgroundUseColor", "Str_Card_Save", UseCode);
            _use.Margin = new Thickness(8, 0, 0, 0);
            _code.TextChanged += (_, _) => _use.IsEnabled = ColorOf(_code.Text) is { } typed && typed != _color;
            _code.KeyDown += (_, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Enter) return;
                e.Handled = true;
                UseCode();
            };
            var code = new StackPanel { Orientation = Orientation.Horizontal };
            code.Children.Add(_code);
            code.Children.Add(_use);
            var codeRow = Row("Str_Pc_ColorCode", code);
            _code.SetBinding(AutomationProperties.NameProperty, new System.Windows.Data.Binding { Path = new PropertyPath(AutomationProperties.NameProperty), Source = code });

            _folder.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _turns = Box<int>("BackgroundTurns", minutes => { if (_slides is { } now) Change(() => Store.SetSlides(now with { Minutes = minutes })); });
            _shuffle = Check("BackgroundShuffle", "Str_Pc_SlideShuffle", on => { if (_slides is { } now) Change(() => Store.SetSlides(now with { Shuffle = on })); });
            // A picture of its own is what ends a slideshow in Windows.
            // The picture on the chosen monitor stays, even when the monitors show different ones.
            _stop = Action("BackgroundSlidesOff", "Str_Pc_SlideOff", () => { string now = _picture; if (now.Length > 0) Change(() => Store.SetPicture(null, now)); });

            _mode = Box<int>("ColorMode", mode => { if (mode != Mixed) Change(() => Modes.Set(new ColorModes(mode == Dark, mode == Dark))); });
            var all = new StackPanel();
            all.Children.Add(Section(null, Row("Str_Pc_ColorMode", _mode)));
            all.Children.Add(Section(null, _screenRow, _frame, Row("Str_Pc_Picture", _name), Buttons(Action("BackgroundBrowse", "Str_Run_Browse", Browse), _clear), Row("Str_Pc_Fit", _fits)));
            all.Children.Add(Section("Str_Pc_Slideshow", Row("Str_Pc_SlideFolder", _folder), Buttons(Action("BackgroundSlidesBrowse", "Str_Run_Browse", BrowseFolder), _stop),
                Row("Str_Pc_SlideEvery", _turns), _shuffle));
            all.Children.Add(Section(null, Row("Str_Pc_BackColor", _colors), codeRow));
            Children.Add(all);
        }

        private void UseCode()
        {
            if (ColorOf(_code.Text) is { } color && color != _color) Change(() => Store.SetBackground(color));
        }

        /// <summary>The color a six digit code stands for, with or without its number sign.</summary>
        internal static Color? ColorOf(string code)
        {
            code = code.Trim().TrimStart('#');
            return code.Length == 6 && uint.TryParse(code, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out uint rgb)
                ? Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb) : null;
        }

        private static string CodeOf(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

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
            return new State(screens, screen, paper, differ, paper.Load(640), Store.Slides(), Modes.Read());
        }

        private void Show(State? state)
        {
            if (state == null) return;
            int mode = state.Modes.AppsDark == state.Modes.WindowsDark ? (state.Modes.AppsDark ? Dark : Light) : Mixed;
            var modes = new List<(string, object)> { (Loc("Str_Pc_Light"), Light), (Loc("Str_Pc_Dark"), Dark) };
            if (mode == Mixed) modes.Add((Loc("Str_Pc_Mixed"), Mixed));
            Fill(_mode, modes, mode);
            Fill(_screens, state.Screens.Select(screen => (MainWindow.NameOf(screen), (object)screen.Id)).Prepend((Loc("Str_Pc_EveryMonitor"), Every)),
                state.Screens.Any(screen => screen.Id == _chosen) ? _chosen : Every);
            _screenRow.Visibility = Shown(state.Screens.Count > 1);

            var here = Pixels(state.Screen);
            double scale = Math.Min(240 / here.Width, 160 / here.Height);
            (_preview.Width, _preview.Height) = (Math.Round(here.Width * scale), Math.Round(here.Height * scale));
            _preview.Show(state.Paper, state.Picture, here, state.Screens.Select(Pixels).Aggregate(Rect.Union));

            string picture = _picture = state.Paper.Picture;
            _name.Text = state.Differ ? Loc("Str_Pc_PicturesDiffer") : picture.Length == 0 ? Loc("Str_Pc_NoPicture") : Services.BidiText.Isolate(Path.GetFileName(picture));
            _name.ToolTip = state.Differ || picture.Length == 0 ? null : picture;
            _clear.IsEnabled = state.Differ || picture.Length > 0;
            Fill(_fits, Fits.Select(fit => (Loc(fit.Key), (object)fit.Fit)), state.Paper.Fit);
            _slides = state.Slides;
            _folder.Text = _slides == null ? Loc("Str_Pc_SlideNone") : Services.BidiText.Isolate(_slides.Folder);
            _folder.ToolTip = _slides?.Folder;
            int minutes = _slides?.Minutes ?? FirstMinutes;
            // Windows' own settings can leave a time that isn't one of these, which is then listed too.
            Fill(_turns, Turns.Append(minutes).Distinct().OrderBy(turn => turn).Select(turn => (Span(turn), (object)turn)), minutes);
            Quietly(() => _shuffle.IsChecked = _slides?.Shuffle == true);
            _turns.IsEnabled = _shuffle.IsEnabled = _slides != null;
            _stop.IsEnabled = _slides != null && _picture.Length > 0;   // with no picture to keep, there is nothing to stop on
            ShowColors(state.Paper.Background);
            if (_color == state.Paper.Background) return;   // so a code being typed stays
            _color = state.Paper.Background;
            _code.Text = CodeOf(state.Paper.Background);
            _use.IsEnabled = false;
        }

        private static Rect Pixels(DesktopNative.Screen screen) => new(screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Width, screen.Bounds.Height);

        private void ShowColors(Color current)
        {
            var colors = Swatches.Select(swatch => (Name: Loc(swatch.Key), Color: Color.FromRgb((byte)(swatch.Rgb >> 16), (byte)(swatch.Rgb >> 8), (byte)swatch.Rgb))).ToList();
            // Any other color in use is listed too, by its code.
            if (colors.All(swatch => swatch.Color != current)) colors.Add((CodeOf(current), current));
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

        private static string Span(int minutes) => minutes >= 60 && minutes % 60 == 0
            ? string.Format(Loc("Str_Pc_Hours"), minutes / 60) : string.Format(Loc("Str_Pc_Minutes"), minutes);

        private void BrowseFolder()
        {
            var picker = new FileDialog(FileDialogMode.Folder)
            {
                Title = Loc("Str_Pc_SlideFolder"),
                InitialDirectory = _slides?.Folder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            };
            if (picker.ShowDialog(Window.GetWindow(this)) == true) Slide(picker.FileName);
        }

        /// <summary>Lets a folder's pictures take turns, on every screen.</summary>
        internal void Slide(string folder)
        {
            var slides = new Slideshow(folder, _slides?.Minutes ?? FirstMinutes, _slides?.Shuffle == true);
            Change(() => Store.SetSlides(slides));
        }

        /// <summary>Puts a picture on the chosen screen, or on all of them.</summary>
        internal void Use(string picture)
        {
            string? screen = _chosen == Every ? null : _chosen;
            Change(() => Store.SetPicture(screen, picture));
        }
    }
}
