using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>
    /// The PC Settings tab: the Windows settings people change most, one page each, listed down the side. The button on
    /// the bar opens Windows' own page for what isn't here.
    /// </summary>
    internal sealed class PcSettingsControl : Grid
    {
        private const double ListWidth = 174, PageInset = 16;

        private readonly PcPage[] _pages = [new DisplayPage(), new SoundPage(), new PowerPage(), new NetworkPage(), new BackgroundPage(), new TimePage(), new StartupPage(), new DefaultAppsPage()];
        private readonly ListBox _list = new();
        private readonly TextBlock _name = new();
        private readonly ScrollViewer _view;
        private readonly Grid _room = new(), _whole = new();
        private Window? _window;

        internal PcSettingsControl()
        {
            SetResourceReference(BackgroundProperty, "PaneBrush");
            ToolTabChrome.Ink(this);
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            ToolTabChrome.SetBarRows(this, 1);

            var grain = ToolTabChrome.Grain();
            SetRowSpan(grain, 2);
            Children.Add(grain);

            var bar = ToolTabChrome.WrapBar(BuildBar());
            ToolTabChrome.SetBarFoot(bar, 4);
            Children.Add(bar);

            _view = new ScrollViewer
            {
                Style = (Style)Application.Current.FindResource("ShadowScrollViewer"),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Content = _room,
            };
            // A page stays beside the list however wide the window is. MaxWidth on the page alone would center it.
            _room.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 720 });
            var split = BuildSplit();
            SetRow(split, 1);
            Children.Add(split);

            _list.SelectionChanged += (_, _) => ShowPage();
            _list.SelectedIndex = 0;
            IsVisibleChanged += (_, _) => { if (IsVisible) Page.Refresh(); };
            Loaded += (_, _) => Watch(Window.GetWindow(this));
            Unloaded += (_, _) => Watch(null);
        }

        internal PcPage Page => _pages[Math.Max(0, _list.SelectedIndex)];

        internal Action<string> ReportStatus
        {
            set { foreach (var page in _pages) page.Report = value; }
        }

        /// <summary>Opens a folder in a KillerShell tab.</summary>
        internal Action<string> OpenFolder
        {
            set { foreach (var page in _pages) page.OpenFolder = value; }
        }

        /// <summary>Goes to a page by its id. One that doesn't exist leaves the tab where it is.</summary>
        internal void Open(string id)
        {
            int index = Array.FindIndex(_pages, page => string.Equals(page.Id, id, StringComparison.OrdinalIgnoreCase));
            if (index >= 0) _list.SelectedIndex = index;
        }

        internal void FocusList() => ((UIElement?)_list.ItemContainerGenerator.ContainerFromIndex(_list.SelectedIndex) ?? _list).Focus();

        /// <summary>Choices are built as text, so a page is filled again in the new language.</summary>
        internal void Relocalize() => Page.Refresh();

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
            _name.SetResourceReference(TextBlock.TextProperty, Page.NameKey);
            _room.Children.Clear();
            _whole.Children.Clear();
            (Page.Fills ? _whole : _room).Children.Add(Page);
            _view.Visibility = Page.Fills ? Visibility.Collapsed : Visibility.Visible;
            _view.ScrollToTop();
            if (IsVisible) Page.Refresh();
        }

        private DockPanel BuildBar()
        {
            var bar = new DockPanel { Height = 26 };
            var windows = new Button
            {
                Style = (Style)Application.Current.FindResource("BarButton"),
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = 12,
            };
            windows.SetResourceReference(ContentControl.ContentProperty, "Str_Pc_OpenWindows");
            windows.SetResourceReference(AutomationProperties.NameProperty, "Str_Pc_OpenWindows");
            windows.Click += (_, _) => ShellOpen.Open("ms-settings:" + Page.WindowsPage);
            DockPanel.SetDock(windows, Dock.Right);
            bar.Children.Add(windows);

            // The page's name is a heading, so it has the heading face and starts where the page under it does.
            _name.FontSize = 18;
            _name.SetResourceReference(TextBlock.FontFamilyProperty, "HeadingFont");
            _name.VerticalAlignment = VerticalAlignment.Center;
            _name.Margin = new Thickness(ListWidth + PageInset - 4, 0, 8, 0);   // the bar is 4 in from the side
            _name.TextTrimming = TextTrimming.CharacterEllipsis;
            _name.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            bar.Children.Add(_name);
            return bar;
        }

        private Grid BuildSplit()
        {
            var split = new Grid();
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ListWidth) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _list.Background = Brushes.Transparent;
            _list.BorderThickness = new Thickness(0);
            _list.Padding = new Thickness(0, 4, 0, 4);
            _list.ItemContainerStyle = (Style)Application.Current.FindResource("PickerPlaceRow");
            _list.SetResourceReference(AutomationProperties.NameProperty, "Str_TabTitle_PcSettings");
            ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
            KeyboardNavigation.SetTabNavigation(_list, KeyboardNavigationMode.Once);
            foreach (var page in _pages) _list.Items.Add(Item(page));
            split.Children.Add(ToolTabChrome.WrapContent(_list, "ToolTreeBrush"));

            foreach (var page in _pages) if (!page.Fills) page.Margin = new Thickness(PageInset, 12, PageInset, 16);
            SetColumn(_view, 1);
            split.Children.Add(_view);
            SetColumn(_whole, 1);
            split.Children.Add(_whole);
            return split;
        }

        private static ListBoxItem Item(PcPage page)
        {
            var row = new DockPanel { Height = 28 };
            row.Children.Add(new TextBlock
            {
                Text = ((char)page.Glyph).ToString(), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14,
                Width = 24, VerticalAlignment = VerticalAlignment.Center,
            });
            var name = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            name.SetResourceReference(TextBlock.TextProperty, page.NameKey);
            row.Children.Add(name);
            var item = new ListBoxItem { Content = row };
            item.SetResourceReference(AutomationProperties.NameProperty, page.NameKey);
            return item;
        }
    }
}
