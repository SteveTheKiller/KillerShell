using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using KillerShell.Services;
using KillerShell.Tools;

namespace KillerShell.Controls
{
    /// <summary>The window PC Settings opens in. It holds the pages and a status line.</summary>
    public partial class PcSettingsDialog : Window
    {
        internal PcSettingsControl Settings { get; } = new();

        /// <summary>What the status line says.</summary>
        internal string Message => Status.Text;

        public static readonly DependencyProperty FirstTabOpenProperty = DependencyProperty.Register(
            nameof(FirstTabOpen), typeof(bool), typeof(PcSettingsDialog), new PropertyMetadata(true));
        /// <summary>The pane's corner is square under the first tab, which runs down into its side.</summary>
        public bool FirstTabOpen => (bool)GetValue(FirstTabOpenProperty);

        private readonly Dictionary<PcCategory, (RadioButton Tab, WrapPanel Strip)> _categories = [];
        private readonly Dictionary<string, RadioButton> _pageTabs = [];

        /// <summary>A tab down the side for each category, and over the page a strip with that category's pages.</summary>
        private void BuildTabs()
        {
            RadioButton? before = null;
            foreach (var category in PcCategories.All)
            {
                var tab = Tab("SettingsSideTab", "PcSettingsTabs", category.NameKey, category.Glyph);
                string open = category.Pages[0];   // or the page last open in it
                var strip = new WrapPanel { Visibility = Visibility.Collapsed };
                System.Windows.Automation.AutomationProperties.SetAutomationId(strip, "PcPages");
                foreach (string id in category.Pages)
                {
                    var page = Settings.Pages.Single(one => one.Id == id);
                    var pageTab = Tab("PcPageTab", "PcPages:" + category.NameKey, page.NameKey, page.Glyph);
                    pageTab.Checked += (_, _) => { open = id; Settings.Open(id); };
                    strip.Children.Add(pageTab);
                    _pageTabs[id] = pageTab;
                }
                tab.Checked += (_, _) =>
                {
                    SetValue(FirstTabOpenProperty, category == PcCategories.All[0]);
                    if (!category.Pages.Contains(Settings.Page.Id)) Settings.Open(open);
                };
                SettingsTabs.Children.Add(tab);
                PageTabs.Children.Add(strip);
                _categories[category] = (tab, strip);
                // Each tab's Tag is the tab above it, which drops this one's divider while that one is open.
                tab.Tag = before;
                before = tab;
            }
            Settings.PageChanged += ShowTab;
            ShowTab();
        }

        private RadioButton Tab(string style, string group, string nameKey, int glyph)
        {
            var tab = new RadioButton { GroupName = group, Style = (Style)FindResource(style) };
            tab.SetResourceReference(ContentControl.ContentProperty, nameKey);
            tab.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, nameKey);
            AppSettingsDialog.SetTabGlyph(tab, ((char)glyph).ToString());
            return tab;
        }

        private void ShowTab()
        {
            var now = PcCategories.Of(Settings.Page.Id);
            // A category of one page needs no tabs of its own.
            foreach (var pair in _categories)
                pair.Value.Strip.Visibility = pair.Key == now && now.Pages.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            _pageTabs[Settings.Page.Id].IsChecked = true;
            _categories[now].Tab.IsChecked = true;
        }

        private void Windows_Click(object sender, RoutedEventArgs e) => PcPage.OpenWindows(Settings.Page.WindowsPage);

        internal PcSettingsDialog()
        {
            InitializeComponent();
            if (!DialogChrome.SetTitleIcon(TitleIcon)) TitleIcon.Visibility = Visibility.Collapsed;
            BuildTabs();
            Body.Child = Settings;
            Settings.ReportStatus = key => Status.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, key);
            SourceInitialized += (_, _) =>
            {
                Shell.MainWindow.ApplyThemeBorder(this);
                KillerFamily.Windowing.WorkAreaFit.Fit(this);
            };
            Closed += (_, _) => Settings.Shutdown();
        }

        internal void Relocalize()
        {
            Settings.Relocalize();
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (HitTestEdge(e.GetPosition(this)) != 0) return;
            e.Handled = true;
            DialogChrome.Drag(this, e);
        }

        // Edge resize by hand, as FileDialog does it: a layered window has no frame of its own to drag.
        private const double ResizeGrabInside = 4;

        private int HitTestEdge(Point p)
        {
            Thickness halo = RootBorder.Margin;
            bool left = p.X <= halo.Left + ResizeGrabInside, right = p.X >= ActualWidth - halo.Right - ResizeGrabInside;
            bool top = p.Y <= halo.Top + ResizeGrabInside, bottom = p.Y >= ActualHeight - halo.Bottom - ResizeGrabInside;
            // WM_NCLBUTTONDOWN's hit codes.
            if (top) return left ? 13 : right ? 14 : 12;
            if (bottom) return left ? 16 : right ? 17 : 15;
            return left ? 10 : right ? 11 : 0;
        }

        private void Resize_MouseMove(object sender, MouseEventArgs e) => Cursor = HitTestEdge(e.GetPosition(this)) switch
        {
            10 or 11 => Cursors.SizeWE,
            12 or 15 => Cursors.SizeNS,
            13 or 17 => Cursors.SizeNWSE,
            14 or 16 => Cursors.SizeNESW,
            _ => Cursors.Arrow,
        };

        private void Resize_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState != MouseButtonState.Pressed || Mouse.LeftButton != MouseButtonState.Pressed) return;
            int edge = HitTestEdge(e.GetPosition(this));
            if (edge == 0) return;
            e.Handled = true;
            SendMessage(new WindowInteropHelper(this).Handle, 0x00A1, new IntPtr(edge), IntPtr.Zero);
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }
}
