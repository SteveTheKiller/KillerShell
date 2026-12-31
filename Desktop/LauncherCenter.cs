using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>Where the menu gets what only the middle of the screen shows. Each is left out where it isn't given.
    /// The files are asked for on a thread of their own.</summary>
    /// <param name="Clipboard">What opens the clipboard history on a screen, to paste into a window, or null while it is off.</param>
    internal sealed record LauncherSources(Func<IReadOnlyList<OpenWindow>>? Windows = null, Func<IReadOnlyList<string>>? RecentFiles = null,
        Func<string, IReadOnlyList<string>>? Files = null, Func<Action<DesktopNative.Rect, IntPtr>?>? Clipboard = null)
    {
        /// <summary>Says that something of this name couldn't be opened, once the menu is gone.</summary>
        internal Action<string> NotOpened { get; init; } = _ => { };
    }

    /// <summary>The same menu in the middle of the screen: open windows, pins and recent files until something is typed,
    /// and then one list of everything that matches (KillerSearch.cs).</summary>
    internal sealed partial class Launcher
    {
        private const double TileWidth = 100, WidestTile = 150, TileEdges = 28, Lowest = 420;   // the edges are all there is beside the tiles
        private const int TypingPause = 120, HintTiles = 2;

        private readonly LauncherSources _sources;
        private readonly DispatcherTimer _seek = new() { Interval = TimeSpan.FromMilliseconds(TypingPause) };
        private readonly ColumnDefinition _listColumn = new(), _tileColumn = new();
        private readonly Border _listPane, _tilePane;
        private DesktopNative.Rect _screen, _home;   // where the tiles have the menu
        private Grid _groups = new();
        private int[] _shares = [];
        private double _most;
        private IReadOnlyList<LauncherRow> _rows = [];
        private IReadOnlyList<string> _recentFiles = [];
        private bool _center, _allApps;
        private int _columns = 3, _asked;

        private Button? _allAppsButton;

        private bool Centers => _saved(KillerSearch.PlaceSetting) == KillerSearch.Center;

        /// <summary>The tiles are showing and the list isn't.</summary>
        private bool AtHome => _center && _tilePane.Visibility == Visibility.Visible;

        /// <summary>The Windows key, on the screen in use. False when the menu belongs beside a bar.</summary>
        internal bool ToggleCenter(DesktopNative.Rect screen)
        {
            if (!Centers) return false;
            if (IsUp) Dismiss(giveBack: true);
            else OpenCenter(screen);
            return true;
        }

        private void OpenCenter(DesktopNative.Rect screen)
        {
            Prepare(screen, center: true);
            Appear(_home = AroundTiles(), screen, BarEdge.Bottom);
            LookForRecentFiles();
        }

        /// <summary>The place in the middle of the screen that just holds the tiles.</summary>
        internal DesktopNative.Rect AroundTiles() => KillerSearch.Place(_screen, Scale, HeightAt(KillerSearch.Place(_screen, Scale, 0, _most).Width), _most);

        /// <summary>Keeps the open menu the size of what it shows. A list is no use at the height of a row of tiles, so it
        /// grows down from there, and the box being typed in stays where it is.</summary>
        private void Refit()
        {
            if (!_center || !IsUp) return;
            if (AtHome) _home = AroundTiles();
            var place = _home;
            if (!AtHome)
            {
                int high = KillerSearch.Place(_screen, Scale, Math.Max(_home.Height, (int)Math.Round(Lowest * Scale))).Height;
                place.Top = Math.Min(_home.Top, _screen.Bottom - high);
                place.Bottom = place.Top + high;
            }
            Settle(place, _screen);
        }

        /// <summary>Beside the bar the list and the tiles share the menu. In the middle of the screen one of them has it all.</summary>
        private void ShowPanes()
        {
            bool list = !_center || _allApps || !string.IsNullOrWhiteSpace(Box.Text);
            _listPane.Visibility = list ? Visibility.Visible : Visibility.Collapsed;
            _tilePane.Visibility = !_center || !list ? Visibility.Visible : Visibility.Collapsed;
            _listPane.Width = _center ? double.NaN : ListWidth + 10;   // the margin and edges around the list
            _listPane.Margin = new Thickness(Gap, Gap, _center ? Gap : 0, Gap);
            _listColumn.Width = _center && list ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            _tileColumn.Width = _center && list ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        }

        private void ShowAllApps(bool shown)
        {
            _allApps = shown;
            if (_allAppsButton != null) OpenSign.SetLook(_allAppsButton, shown ? OpenSign.On : null);
            if (Box.Text.Length > 0) Box.Text = "";   // which shows them
            else ShowRows();
            Box.Focus();
        }

        private void ShowCenterRows(string typed, IReadOnlyList<string> recent, bool searching)
        {
            _rows = searching ? [.. KillerSearch.Find(typed, Findable, [.. _tools, .. KillerSearch.Pages(Text, Shell.MainWindow.EnglishText)], Commands(), recent, Text("Str_Run_Tile"), CultureInfo.CurrentCulture).Select(Explained)]
                : _allApps ? LauncherList.All(_apps.Now, recent, Text("Str_Launcher_Recent")) : [];
            List.ItemsSource = _rows.Select(row => new Line(this, row)).ToList();
            if (_rows.Count > 0) List.ScrollIntoView(List.Items[0]);
            if (!searching) return;
            Select(0);
            if (_sources.Files != null) _seek.Start();
        }

        /// <summary>A sum's row says what Enter does with it, a settings page where it is, and a connection where it goes.</summary>
        private static LauncherRow Explained(LauncherRow row)
            => row.App?.Connection is { } to ? to.ShortPlace == row.Name ? row : row with { Detail = to.ShortPlace }
                : row.Tool?.Id == KillerSearch.Sum ? row with { Detail = Text("Str_Ctx_Copy") }
                : row.Tool?.Id.StartsWith(KillerSearch.PagePrefix, StringComparison.Ordinal) == true ? row with { Detail = Text("Str_Sys_Settings") } : row;

        private static LauncherTool[] Commands()
        {
            static LauncherTool Command(PowerAction action, Controls.IconCode glyph, string other)
                => new(KillerSearch.Power + action, Text("Str_Launcher_" + action), Shell.MainWindow.EnglishText("Str_Launcher_" + action), other, glyph, "");
            return
            [
                Command(PowerAction.Lock, 0xE72E, ""), Command(PowerAction.SignOut, 0xF3B1, "log off"), Command(PowerAction.Sleep, 0xE708, ""),
                Command(PowerAction.Restart, (0xE777, "restart"), "reboot"), Command(PowerAction.ShutDown, 0xE7E8, "power off"),
            ];
        }

        // ── Files ───────────────────────────────────────────────────────────────────────────────

        private void StopSeeking()
        {
            _seek.Stop();
            _asked++;   // an answer still on its way is for something else now
        }

        private void SeekFiles()
        {
            _seek.Stop();
            string typed = Box.Text;
            int asked = _asked;
            Task.Run(() => _sources.Files!(typed)).ContinueWith(found => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsUp && asked == _asked && found.Result.Count > 0) AddFiles(found.Result);
            })), TaskContinuationOptions.OnlyOnRanToCompletion);
        }

        private void AddFiles(IReadOnlyList<string> files)
        {
            // The rows already there keep their icons and the one that is chosen, unless all there was is the Run box.
            var known = List.Items.Cast<Line>().ToList();
            var chosen = List.SelectedItem;
            bool nothing = _rows.Count == 1 && _rows[0].Tool?.Id == "run";
            _rows = KillerSearch.WithFiles(_rows, files, Text("Str_FD_Files"));
            List.ItemsSource = _rows.Select(row => known.FirstOrDefault(line => ReferenceEquals(line.Row, row)) ?? new Line(this, row)).ToList();
            if (nothing) Select(0);
            else List.SelectedItem = chosen;
        }

        private void FindFileIcon(string file, int size, Action<ImageSource?> show)
            => _icons.AskFile(file, (int)Math.Round(size * Scale), icon => Dispatcher.BeginInvoke(new Action(() => show(icon))));

        /// <summary>Looked for ahead of time, so the menu opens with them in it.</summary>
        private void LookForRecentFiles()
        {
            if (_sources.RecentFiles is not { } look || !Centers) return;
            Task.Run(look).ContinueWith(found => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (found.Result.SequenceEqual(_recentFiles)) return;
                _recentFiles = found.Result;
                if (IsUp && AtHome && !_tilePane.IsKeyboardFocusWithin) ShowTiles();
            })), TaskContinuationOptions.OnlyOnRanToCompletion);
        }

        // ── The tiles ───────────────────────────────────────────────────────────────────────────

        /// <summary>Shares the width among the groups with something in them, side by side, and then shows the first one.</summary>
        private void ShowWindowTiles(int pins, int family)
        {
            var windows = _sources.Windows?.Invoke() ?? [];
            // The words that stand in for pins take the room of two tiles.
            (string Heading, int Tiles, int Least)[] groups =
            [
                ("Str_Launcher_Windows", windows.Count, 1), ("Str_Launcher_Pinned", pins > 0 ? pins : HintTiles, pins > 0 ? 1 : HintTiles),
                ("Str_Launcher_RecentFiles", _recentFiles.Count, 1),
            ];
            groups = [.. groups.Where(group => group.Tiles > 0)];
            double room = KillerSearch.Place(_screen, Scale, 0).Width / Scale - TileEdges;
            _shares = KillerSearch.Share([.. groups.Select(group => group.Tiles)], [.. groups.Select(group => Math.Max(group.Least, HeadingTiles(group.Heading)))], (int)(room / TileWidth));
            _most = Math.Max(_shares.Sum() * WidestTile, family * TileWidth) + TileEdges;
            _groups = new Grid();
            foreach (int share in _shares) _groups.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
            _right.Children.Add(_groups);
            if (windows.Count == 0) return;
            var group = Group("Str_Launcher_Windows");
            group.Children.Add(Grid(windows.Select(window => PictureTile("LauncherWindow", window.Title,
                picture => _icons.Ask(window.Handle, window.App, (int)Math.Round(TileIcon * Scale), icon => Dispatcher.BeginInvoke(new Action(() => picture.Source = icon))),
                () => { Dismiss(giveBack: false); WindowControl.Show(window.Handle); }))));
        }

        /// <summary>A heading with its tiles to go under it: the next group across in the middle of the screen, and the
        /// next one down beside the bar.</summary>
        private StackPanel Group(string key)
        {
            var group = new StackPanel();
            group.Children.Add(Heading(key));
            if (!_center) _right.Children.Add(group);
            else
            {
                _columns = _shares[_groups.Children.Count];
                System.Windows.Controls.Grid.SetColumn(group, _groups.Children.Count);
                _groups.Children.Add(group);
            }
            return group;
        }

        /// <summary>How many tiles wide a heading is. Some languages need more than one.</summary>
        private static int HeadingTiles(string key)
        {
            var heading = Heading(key);
            heading.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return (int)Math.Ceiling(heading.DesiredSize.Width / TileWidth);
        }

        private void ShowFileTiles()
        {
            if (_recentFiles.Count == 0) return;
            Group("Str_Launcher_RecentFiles").Children.Add(Grid(_recentFiles.Select(file =>
            {
                var tile = PictureTile("LauncherFile", Path.GetFileName(file), picture => FindFileIcon(file, TileIcon, icon => picture.Source = icon),
                    () => Open(new LauncherRow(Path.GetFileName(file)) { File = file }));
                tile.ToolTip = file;
                return tile;
            })));
        }

        private static Button PictureTile(string id, string name, Action<Image> find, Action run)
        {
            var picture = new Controls.PixelImage { Width = TileIcon, Height = TileIcon };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            find(picture);
            return Tile(id, picture, name, run);
        }

        /// <summary>Down goes from the search box to the tiles, and Up from the first row of them back.</summary>
        private bool MoveToTiles(Key key)
        {
            if (Box.IsKeyboardFocused) return key == Key.Down && _right.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            if (key != Key.Up || Keyboard.FocusedElement is not FrameworkElement tile || !_right.IsAncestorOf(tile)) return false;
            if (tile.PredictFocus(FocusNavigationDirection.Up) is { } above && above != tile) return false;
            return Box.Focus();
        }

        /// <summary>Enter on a sum copies what it makes and goes back to the window before, to paste it there.</summary>
        private void CopyAnswer(string answer)
        {
            try { Clipboard.SetText(answer); }
            catch (ExternalException) { return; }   // another program has the clipboard; the menu stays, to try again
            Dismiss(giveBack: true);
        }
    }
}
