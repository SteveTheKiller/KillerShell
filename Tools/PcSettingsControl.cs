using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace KillerShell.Tools
{
    /// <summary>
    /// PC Settings' pages: the Windows settings people change most. The Settings window has a tab for each group of
    /// them (PcCategories.cs, Controls/AppSettingsDialog.Windows.cs), and this shows the one that is picked.
    /// </summary>
    internal sealed class PcSettingsControl : Grid
    {
        private const double PageInset = 16;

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
        ];
        private readonly ScrollViewer _view;
        private readonly Grid _room = new(), _whole = new();
        private Window? _window;
        private int _index;

        internal PcSettingsControl()
        {
            _view = new ScrollViewer
            {
                Style = (Style)Application.Current.FindResource("ShadowScrollViewer"),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Content = _room,
            };
            // Every page fills the window's width, as Startup apps does.
            _room.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Children.Add(_view);
            Children.Add(_whole);
            foreach (var page in _pages) if (!page.Fills) page.Margin = new Thickness(PageInset, 4, PageInset, 16);

            ShowPage();
            IsVisibleChanged += (_, _) => { if (IsVisible) Page.Refresh(); };
            Loaded += (_, _) => Watch(Window.GetWindow(this));
            Unloaded += (_, _) => Watch(null);
        }

        internal IReadOnlyList<PcPage> Pages => _pages;
        internal PcPage Page => _pages[_index];

        /// <summary>Another page is showing.</summary>
        internal event Action? PageChanged;

        internal Action<string> ReportStatus
        {
            set { foreach (var page in _pages) page.Report = value; }
        }

        /// <summary>Opens a folder in a KillerShell tab.</summary>
        internal Action<string> OpenFolder
        {
            set { foreach (var page in _pages) page.OpenFolder = value; }
        }

        /// <summary>Goes to a page by its id. One that doesn't exist leaves the window where it is.</summary>
        internal void Open(string id)
        {
            id = PcCategories.Page(id) ?? "";
            int index = Array.FindIndex(_pages, page => page.Id == id);
            if (index < 0 || index == _index) return;
            _index = index;
            ShowPage();
            PageChanged?.Invoke();
        }

        /// <summary>Choices are built as text, so a page is filled again in the new language.</summary>
        internal void Relocalize() { if (IsVisible) Page.Refresh(); }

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

        private void CameBack(object? sender, EventArgs e) { if (IsVisible) Page.Refresh(); }

        private void ShowPage()
        {
            _room.Children.Clear();
            _whole.Children.Clear();
            (Page.Fills ? _whole : _room).Children.Add(Page);
            _view.Visibility = Page.Fills ? Visibility.Collapsed : Visibility.Visible;
            _view.ScrollToTop();
            if (IsVisible) Page.Refresh();
        }
    }
}
