using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>
    /// The page beside Settings' sidebar: an entry's parts (SettingsMap.cs) one under the other, KillerShell's own and
    /// Windows' alike. The Windows ones are the settings people change most.
    /// </summary>
    internal sealed class PcSettingsControl : Grid
    {
        /// <summary>What is around the groups of a page: 8, with what the window already has on top.</summary>
        internal static readonly Thickness Around = new(8, 4, 8, 4);

        private readonly PcPage[] _pages =
        [
            new DisplayPage(), new NightPage(), new SoundPage(), new PowerPage(), new NotificationsPage(), new StoragePage(), new AboutPage(),
            new BluetoothPage(), new MousePage(), new KeyboardPage(), new PrintersPage(),
            new WifiPage(), new NetworkPage(),
            new BackgroundPage(), new ColorsPage(),
            new InstalledAppsPage(), new DefaultAppsPage(), new StartupPage(),
            new TimePage(), new AccessPage(),
            new PrivacyPage(),
            new UpdatePage(),
            new ClipboardPage(),
        ];
        private readonly Dictionary<string, FrameworkElement> _parts;
        private readonly Dictionary<string, Controls.FoldSection> _sections = [];
        private readonly Dictionary<SettingsEntry, StackPanel> _built = [];
        private readonly Grid _room = new(), _whole = new();
        private Window? _window;
        private FrameworkElement? _anchor;

        internal PcSettingsControl()
        {
            _parts = _pages.ToDictionary(page => page.Id, page => (FrameworkElement)page);
            Page = _pages[0];
            View = new ScrollViewer
            {
                Style = (Style)Application.Current.FindResource("ShadowScrollViewer"),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Content = _room,
            };
            // Every page fills the window's width, as Startup apps does.
            _room.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Children.Add(View);
            Children.Add(_whole);
            foreach (var page in _pages)
            {
                if (!page.Fills) page.Margin = Around;
                page.Moved += () => Arrange(SettingsMap.EntryOf(page.Id));
            }

            // The parts fill themselves a moment after they show, which pushes the one asked for away from the top. It is
            // brought back there until someone moves the page.
            View.ScrollChanged += (_, e) => { if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0) ToAnchor(); };
            View.PreviewMouseWheel += (_, _) => _anchor = null;
            View.PreviewMouseDown += (_, _) => _anchor = null;
            View.PreviewKeyDown += (_, _) => _anchor = null;

            IsVisibleChanged += (_, _) => { if (IsVisible) Refresh(); };
            Loaded += (_, _) => { Watch(Window.GetWindow(this)); ThemeManager.ThemeChanged -= FitWhole; ThemeManager.ThemeChanged += FitWhole; };
            Unloaded += (_, _) => { Watch(null); ThemeManager.ThemeChanged -= FitWhole; };
        }

        // The lists of 98SE are white and the open tab is gray, so the gray goes around the list, or the tab would end at it.
        private void FitWhole() => _whole.Margin = ThemeManager.Current == Theme.SE98 ? new Thickness(8, 8, 8, 0) : default;

        /// <summary>Adds one of KillerShell's own parts, which come from the window's XAML.</summary>
        internal void Take(string id, FrameworkElement page) => _parts.Add(id, page);

        internal ScrollViewer View { get; }

        internal IReadOnlyList<PcPage> Pages => _pages;

        /// <summary>The Windows page asked for last.</summary>
        internal PcPage Page { get; private set; }

        /// <summary>The entry that is open, and the part of it that was asked for. There is none before the first Open.</summary>
        internal SettingsEntry? Entry { get; private set; }
        internal string Part { get; private set; } = "";

        /// <summary>The Windows page the open entry has the most to do with, or null when all of it is KillerShell's own.</summary>
        internal PcPage? WindowsPart => Entry?.Parts.OrderBy(part => part != Part).Select(part => _parts[part]).OfType<PcPage>().FirstOrDefault(page => page.WindowsPage.Length > 0);

        /// <summary>Another part was asked for, on this page or another.</summary>
        internal event Action? PageChanged;

        /// <summary>One of KillerShell's own parts came into view, by its id.</summary>
        internal event Action<string>? OwnShown;

        internal Action<string> ReportStatus
        {
            set { foreach (var page in _pages) page.Report = value; }
        }

        /// <summary>Opens a folder in a KillerShell tab.</summary>
        internal Action<string> OpenFolder
        {
            set { foreach (var page in _pages) page.OpenFolder = value; }
        }

        /// <summary>Goes to a part by its id. One that doesn't exist leaves the window where it is.</summary>
        /// <param name="unfold">Whether the part itself was asked for, and not only its page, which opens as it was left.</param>
        internal void Open(string id, bool unfold = true)
        {
            if (SettingsMap.Part(id) is not { } part) return;
            var entry = SettingsMap.EntryOf(part.Id);
            Part = part.Id;
            if (_parts[part.Id] is PcPage page) Page = page;
            if (entry != Entry)
            {
                Entry = entry;
                Show(entry);
            }
            View.ScrollToTop();
            _sections.TryGetValue(part.Id, out var section);
            if (unfold) section?.Reveal();
            KeepUp(section);
            PageChanged?.Invoke();
        }

        /// <summary>Scrolls to something on the open page, and keeps it in view while the page fills. Null is the page's own top.</summary>
        internal void KeepUp(FrameworkElement? spot)
        {
            _anchor = spot;
            if (spot is not Controls.FoldSection) Controls.FoldSection.Reveal(spot);
            UpdateLayout();
            ToAnchor();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(ToAnchor));
        }

        /// <summary>The title over a part of the open page, or null for a part that has the page to itself.</summary>
        internal FrameworkElement? TitleOf(string part) => _sections.TryGetValue(part, out var section) ? (FrameworkElement)section.Children[0] : null;

        private void ToAnchor()
        {
            if (_anchor == null || !_room.IsAncestorOf(_anchor)) return;
            if (_anchor is Controls.FoldSection section && _sections.ContainsValue(section))
            {
                bool first = ((Panel)section.Parent).Children.OfType<StackPanel>().First(one => one == section || one.Visibility == Visibility.Visible) == section;
                if (first || section.Visibility == Visibility.Visible) View.ScrollToVerticalOffset(first ? 0 : Top(section));
                return;
            }
            // A single setting that is in view already stays where it is; otherwise it comes with a little of what is over it.
            double top = Top(_anchor);
            if (_anchor.IsVisible is false && _anchor.ActualHeight == 0) return;
            if (top < View.VerticalOffset || top + _anchor.ActualHeight > View.VerticalOffset + View.ViewportHeight) View.ScrollToVerticalOffset(Math.Max(0, top - 60));
        }

        private double Top(FrameworkElement part) => part.TransformToAncestor(_room).Transform(new Point()).Y;

        /// <summary>The single settings the search can go to. A page that was never open yet names what it could have.</summary>
        internal IEnumerable<SettingsHit> Spots(Func<string, string> text, Func<string, string> english)
            => from entry in SettingsMap.Entries
               from id in entry.Parts
               let page = _parts[id] as PcPage
               where page?.Present != false
               from setting in SettingsFinder.On(_parts[id], hidden: page is { Answered: false })
               let name = text(setting.Key)
               where SettingsFinder.IsName(name)
               select new SettingsHit(SettingsMap.Part(id)!, name, text(entry.NameKey), setting.Spot, english(setting.Key));

        /// <summary>Choices are built as text, so a page is filled again in the new language.</summary>
        internal void Relocalize() { if (IsVisible) Refresh(); }

        internal void Shutdown()
        {
            Watch(null);
            foreach (var page in _pages) page.Shutdown();
        }

        // Someone who comes back from Windows' own settings may have changed what the page shows.
        private void Watch(Window? window)
        {
            if (_window != null) _window.Activated -= CameBack;
            _window = window;
            if (_window != null) _window.Activated += CameBack;
        }

        private void CameBack(object? sender, EventArgs e) { if (IsVisible) Refresh(); }

        /// <summary>Reads everything on the open page again.</summary>
        internal void Refresh()
        {
            foreach (string part in Entry?.Parts ?? [])
                if (_parts[part] is PcPage page) page.Refresh();
                else OwnShown?.Invoke(part);
        }

        private void Show(SettingsEntry entry)
        {
            _room.Children.Clear();
            _whole.Children.Clear();
            FitWhole();
            bool fills = _parts[entry.Parts[0]] is PcPage { Fills: true };
            if (fills) _whole.Children.Add(_parts[entry.Parts[0]]);
            else _room.Children.Add(Built(entry));
            View.Visibility = fills ? Visibility.Collapsed : Visibility.Visible;
            if (IsVisible) Refresh();
        }

        private StackPanel Built(SettingsEntry entry)
        {
            if (_built.TryGetValue(entry, out var built)) return built;
            _built[entry] = built = new StackPanel();
            if (entry.Parts.Length == 1)
            {
                built.Children.Add(_parts[entry.Parts[0]]);
                return built;
            }
            foreach (var part in entry.Parts.Select(id => SettingsMap.Part(id)!))
                _sections[part.Id] = new Controls.FoldSection(part.NameKey, _parts[part.Id], part.Glyph).Large();
            Arrange(entry);
            return built;
        }

        /// <summary>Puts what the PC uses right now on top, and leaves out what it doesn't have.</summary>
        private void Arrange(SettingsEntry entry)
        {
            if (entry.Parts.Length == 1 || !_built.TryGetValue(entry, out var built)) return;
            var order = entry.Parts.OrderByDescending(part => _parts[part] is PcPage { InUse: true }).Select(part => _sections[part]).ToList();
            if (!built.Children.Cast<StackPanel>().SequenceEqual(order))
            {
                built.Children.Clear();
                foreach (var section in order) built.Children.Add(section);
            }
            foreach (string part in entry.Parts)
                _sections[part].Visibility = _parts[part] is PcPage page && !(page.Present ?? page.AlwaysThere) ? Visibility.Collapsed : Visibility.Visible;
            // Whichever comes first is open, such as Wi-Fi on a PC that uses it and the addresses on one that doesn't.
            var first = order.FirstOrDefault(section => section.Visibility == Visibility.Visible);
            foreach (var section in order) section.StartOpen(section == first || !SettingsMap.StartFolded.Contains(section.Heading));
        }    }
}
