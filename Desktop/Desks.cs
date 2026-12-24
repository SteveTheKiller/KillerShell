using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>
    /// The desktop: one window behind everything on each screen, all showing one set of icons. It lives in the taskbar's
    /// process, so what brings a crashed taskbar back brings the desktop back with it. Everything here runs on that
    /// process's one window thread, except <see cref="Cover"/>.
    /// </summary>
    internal static class Desks
    {
        internal const string Setting = "DesktopShown", SortSetting = "DesktopSort", SizeSetting = "DesktopIconSize";
        internal static readonly int[] Sizes = [32, 48, 96];

        /// <summary>The folders shown. The tests put their own here.</summary>
        internal static Func<(string Mine, string Shared)> Folders = () => (DeskFiles.Mine, DeskFiles.Shared);

        /// <summary>The places shown beside the files.</summary>
        internal static Func<IReadOnlyList<DeskPlace>> Places = DeskFiles.ShownPlaces;

        /// <summary>True while ours is really on the screens, which is when Windows' own can go.</summary>
        internal static bool Cover => _cover;
        private static volatile bool _cover;

        /// <summary>Told when <see cref="Cover"/> changes.</summary>
        internal static Action CoverChanged = () => { };

        private static readonly List<DeskWindow> Open = [];
        private static readonly List<FileSystemWatcher> Watchers = [];
        private static DispatcherTimer? _settle;
        private static IReadOnlyList<DeskItem> _items = [];
        private static Dictionary<string, CloudState> _clouds = [];
        private static Dictionary<string, DeskSpot> _shown = [];
        private static (string Mine, string Shared) _watched;
        private static string? _pick;
        private static bool _complete;   // the folder could be read, so an icon that is gone is really gone
        private static bool _stale = true;   // the folder has changed since it was listed, so nothing is forgotten yet
        private static int _turn;

        internal static IReadOnlyList<DeskWindow> Windows => Open;

        /// <summary>The icons being dragged from here, and the one under the pointer. Null while nothing is.</summary>
        internal static (string[] Keys, string Held)? Dragging { get; set; }

        internal static DeskSort Sort => Enum.TryParse(App.GetSetting(SortSetting), out DeskSort by) && Enum.IsDefined(typeof(DeskSort), by) ? by : DeskSort.Name;
        internal static int IconSize => int.TryParse(App.GetSetting(SizeSetting), out int size) && Sizes.Contains(size) ? size : 48;

        /// <summary>Shows the desktop or takes it away, as the setting and the screens say.</summary>
        internal static void Follow()
        {
            if (App.GetSetting(Setting) != "1") { Leave(); return; }
            var screens = DesktopNative.Screens();
            foreach (var desk in Open.Where(desk => screens.All(s => s.Id != desk.ScreenId)).ToList())
            {
                Open.Remove(desk);
                desk.Leave();
            }
            foreach (var screen in screens)
            {
                if (Open.FirstOrDefault(desk => desk.ScreenId == screen.Id) is { } there) { there.Place(screen); continue; }
                var desk = new DeskWindow(screen);
                Open.Add(desk);
                desk.Show();
            }
            if (_settle == null)
            {
                _settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                _settle.Tick += (_, _) => { _settle.Stop(); Follow(); if (Open.Count > 0) Reload(); };
                var ui = Dispatcher.CurrentDispatcher;
                SettingsWatch.Start(@"Control Panel\Desktop", () => ui.BeginInvoke(new Action(Ask)));   // a slideshow's next picture
            }
            if (_watched == Folders()) { Arrange(); return; }
            Unwatch();   // new here, or OneDrive has moved the folder
            Watch();
            Reload();
        }

        /// <summary>A screen has its picture and its icons. Once they all do, Windows' own desktop can go.</summary>
        internal static void Ready()
        {
            if (Open.Count == 0 || !Open.All(desk => desk.IsReady)) return;
            SetCover(true);
            NewFiles.Refresh();   // the New menu's file types, ready for its first opening
        }

        private static void Leave()
        {
            if (Open.Count == 0) return;
            Unwatch();
            _turn++;
            foreach (var desk in Open) desk.Leave();
            Open.Clear();
            SetCover(false);
        }

        private static void SetCover(bool cover)
        {
            if (_cover == cover) return;
            _cover = cover;
            if (cover) Guard.Start();
            else Guard.Stop();
            CoverChanged();
        }

        /// <summary>Something about the files, the places or the picture may have changed. Changes come in bursts, and the last
        /// one is the one to act on.</summary>
        internal static void Ask()
        {
            _stale = true;
            _settle?.Stop();
            _settle?.Start();
        }

        // The files.

        private static void Watch()
        {
            var (mine, shared) = _watched = Folders();
            foreach (string folder in new[] { mine, shared }.Distinct(StringComparer.OrdinalIgnoreCase))
                try
                {
                    var watcher = new FileSystemWatcher(folder)
                    {
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes,
                    };
                    var ui = Dispatcher.CurrentDispatcher;
                    void Changed() => ui.BeginInvoke(new Action(Ask));
                    watcher.Created += (_, _) => Changed();
                    watcher.Deleted += (_, _) => Changed();
                    watcher.Changed += (_, _) => Changed();
                    watcher.Renamed += (_, e) => ui.BeginInvoke(new Action(() => { Renamed(e.OldFullPath, e.FullPath); Ask(); }));
                    watcher.Error += (_, _) => ui.BeginInvoke(new Action(() => { Unwatch(); Ask(); }));   // it has stopped, and Follow starts another
                    watcher.EnableRaisingEvents = true;
                    Watchers.Add(watcher);
                }
                catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException) { }   // F5 still lists it
        }

        private static void Unwatch()
        {
            foreach (var watcher in Watchers) watcher.Dispose();
            Watchers.Clear();
            _watched = default;
        }

        /// <summary>Lists the folders again, off this thread because one can be on a server.</summary>
        internal static async void Reload()
        {
            int turn = ++_turn;
            var (mine, shared) = Folders();
            var places = Places();
            var (items, clouds, complete) = await Task.Run(() => (DeskFiles.List(mine, shared, places), CloudFiles.Read(mine), Directory.Exists(mine)));
            if (turn != _turn || Open.Count == 0) return;
            (_items, _clouds, _complete, _stale) = (items, clouds, complete, _settle is { IsEnabled: true });
            Arrange();
            if (_pick is { } key && Open.Any(desk => desk.PickByKey(key))) _pick = null;
            foreach (var desk in Open) desk.ShowWallpaper();
        }

        /// <summary>An icon whose file got a new name stays where it is.</summary>
        internal static void Renamed(string from, string to)
        {
            var spots = Saved();
            if (KeyOf(from) is not { } old || KeyOf(to) is not { } fresh || !spots.TryGetValue(old, out var spot)) return;
            // The old name keeps its spot until the folder has been listed, because some programs save a file by renaming it
            // away and putting a new one in its place. For the same reason a name that has a spot keeps that one.
            if (spots.ContainsKey(fresh)) return;
            spots[fresh] = spot;
            _stale = true;
            Save(spots);
        }

        private static string? KeyOf(string path)
        {
            var (mine, shared) = Folders();
            return DeskFiles.KeyOf(path, mine, shared);
        }

        // What is selected, on all the screens together.

        internal static IReadOnlyList<DeskIcon> Picked => [.. Open.SelectMany(desk => desk.Picked)];
        internal static void PickAll() { foreach (var desk in Open) desk.PickAll(); }
        internal static void Unpick(DeskWindow? except = null) { foreach (var desk in Open) if (desk != except) desk.Unpick(); }

        /// <summary>Selects a file that is on its way here as soon as it is listed.</summary>
        internal static void Pick(string? path) => _pick = path == null ? null : KeyOf(path);

        /// <summary>Draws the icons again in a new theme or language.</summary>
        internal static void Redraw() { foreach (var desk in Open) desk.Redraw(); }

        /// <summary>Draws the Recycle Bin again, which was filled or emptied.</summary>
        internal static void RedrawBin() { foreach (var desk in Open) desk.RedrawBin(); }

        /// <summary>Before the process ends (BarOrder.Stop).</summary>
        internal static void StopListening() => Guard.Stop();

        /// <summary>Puts the desktop behind this window when it is in front of it.</summary>
        internal static void GoBehind(IntPtr window)
        {
            if (Open.Any(desk => desk.IsInFrontOf(window)))
                foreach (var desk in Open) desk.GoBack();
        }

        /// <summary>The nearest screen that way, or null when there is none.</summary>
        internal static DeskWindow? Beside(DeskWindow desk, int across, int down)
        {
            static (int X, int Y) Middle(DeskWindow of) => ((of.Bounds.Left + of.Bounds.Right) / 2, (of.Bounds.Top + of.Bounds.Bottom) / 2);
            var (x, y) = Middle(desk);
            return Open.Select(other => (Desk: other, At: Middle(other))).Select(o => (o.Desk, Ahead: (o.At.X - x) * across + (o.At.Y - y) * down, Aside: Math.Abs((o.At.X - x) * down) + Math.Abs((o.At.Y - y) * across)))
                .Where(o => o.Desk != desk && o.Ahead > o.Aside).OrderBy(o => o.Ahead).Select(o => o.Desk).FirstOrDefault();
        }

        // Where they go.

        private static Dictionary<string, DeskSpot> Saved() => DeskGrid.Load(App.GetSetting(DeskGrid.Setting));

        private static void Save(IReadOnlyDictionary<string, DeskSpot> spots)
        {
            string text = DeskGrid.Save(spots);
            if (text != (App.GetSetting(DeskGrid.Setting) ?? "")) App.SetSetting(DeskGrid.Setting, text);   // a write wakes the taskbar, which asks again
        }

        private static void Arrange()
        {
            if (Open.Count == 0) return;
            int size = IconSize;
            var saved = Saved();
            var areas = Open.OrderByDescending(desk => desk.IsMain).Select(desk => desk.Area(size)).ToList();
            var order = DeskFiles.Sort(_items, Sort);
            string[] keys = [.. order.Select(item => item.Key)];
            _shown = DeskGrid.Arrange(keys, saved, areas);
            if (_complete && !_stale) Save(DeskGrid.Keep(keys, saved, _shown, areas));
            foreach (var desk in Open)
                desk.ShowIcons([.. order.Where(item => _shown[item.Key].Screen == desk.ScreenId).Select(item => (item, _shown[item.Key], CloudOf(item)))], size);
        }

        private static CloudState CloudOf(DeskItem item)
            => item.Place == DeskPlace.None && _clouds.TryGetValue(Path.GetFileName(item.Path), out var state) && DeskFiles.SameFolder(Path.GetDirectoryName(item.Path) ?? "", Folders().Mine)
                ? state : CloudState.None;

        internal static IReadOnlyDictionary<string, DeskSpot> Spots => _shown;

        /// <summary>Drops icons that are already here somewhere else.</summary>
        internal static void Move(IReadOnlyCollection<string> keys, string held, DeskSpot target, DeskArea area)
        {
            var moved = DeskGrid.Move(_shown, keys, held, target, area);
            var all = Saved();
            foreach (string key in keys) all[key] = moved[key];
            Save(all);
            Arrange();
        }

        /// <summary>Puts files that have just arrived where they were dropped.</summary>
        internal static void Land(IEnumerable<string> paths, DeskSpot target, DeskArea area)
        {
            string[] keys = [.. paths.Select(KeyOf).OfType<string>()];
            _stale = true;
            if (keys.Length > 0) Move(keys, keys[0], target, area);
        }

        /// <summary>Puts every icon back in order. Choosing the same order again does it too.</summary>
        internal static void SortBy(DeskSort by)
        {
            App.SetSetting(SortSetting, by.ToString());
            Save(new Dictionary<string, DeskSpot>());
            Arrange();
        }

        internal static void Resize(int size)
        {
            App.SetSetting(SizeSetting, size.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Arrange();
        }

        /// <summary>
        /// Keeps ours the desktop. Explorer's is hidden and still the one Windows gives the keyboard to when Win+D shows the
        /// desktop, so ours takes it from there, and a new Explorer shows its own again. Windows also opens a program it won't
        /// bring to the front right behind the window in use, and behind the desktop nobody would find it.
        /// </summary>
        private static class Guard
        {
            private const int Foreground = 3, Shown = 0x8002, Uncloaked = 0x8018;

            private delegate void WinEvent(IntPtr hook, int what, IntPtr window, int item, int child, int thread, int time);

            private static readonly WinEvent Seen = OnEvent;   // Windows keeps only the address
            private static IntPtr[] _hooks = [];

            internal static void Start()
            {
                if (_hooks.Length == 0) _hooks = [.. new[] { Foreground, Shown, Uncloaked }.Select(what => SetWinEventHook(what, what, IntPtr.Zero, Seen, 0, 0, 0))];
            }

            internal static void Stop()
            {
                foreach (var hook in _hooks) UnhookWinEvent(hook);
                _hooks = [];
            }

            private static void OnEvent(IntPtr hook, int what, IntPtr window, int item, int child, int thread, int time)
            {
                if (!_cover || window == IntPtr.Zero || item != 0 || child != 0) return;   // a caret or a button, not a window
                // Every control shown in every program comes through here too. Only a top-level window can cover a desk,
                // and the walk down the window order below is too dear to make for the rest.
                if (GetAncestor(window, RootWindow) != window) return;
                // Done once Windows has let go: inside its message handling, an error ends the whole process.
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                {
                    if (what == Foreground)
                    {
                        if (WindowsDesktop.Is(window)) (Open.FirstOrDefault(desk => desk.IsMain) ?? Open.FirstOrDefault())?.TakeKeyboard();
                    }
                    else if (what == Shown && WindowsDesktop.Is(window)) CoverChanged();
                    else GoBehind(window);
                }));
            }

            [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(int first, int last, IntPtr module, WinEvent seen, int process, int thread, int flags);
            [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
            private const uint RootWindow = 2;   // GA_ROOT
            [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
        }
    }
}
