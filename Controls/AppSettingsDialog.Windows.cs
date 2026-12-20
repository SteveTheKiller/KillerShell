using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerShell.Tools;

namespace KillerShell.Controls
{
    // The Windows half of the Settings window: a side tab for each category, and over the page a strip with that
    // category's pages.
    public partial class AppSettingsDialog
    {
        internal PcSettingsControl Settings { get; } = new();

        /// <summary>What the status line says about the last change to Windows.</summary>
        internal string Message => Status.Text;

        private readonly Dictionary<PcCategory, (RadioButton Tab, WrapPanel Strip)> _categories = [];
        private readonly Dictionary<string, RadioButton> _pageTabs = [];
        private RadioButton _lastKillerShellTab = null!;

        private void BuildWindowsTabs()
        {
            _lastKillerShellTab = GeneralTab;
            foreach (var tab in SettingsTabs.Children.OfType<RadioButton>())
                tab.Checked += (_, _) =>
                {
                    _lastKillerShellTab = tab;
                    ShowHalf(windows: false);
                    KillerShellPages.ScrollToTop();
                };

            FrameworkElement above = WindowsHeading;
            foreach (var category in PcCategories.All)
            {
                var tab = Tab("SettingsSideTab", "SettingsTabs", category.NameKey, category.Glyph);
                string open = category.Pages[0];   // or the page last open in it
                var strip = new WrapPanel { Visibility = Visibility.Collapsed };
                AutomationProperties.SetAutomationId(strip, "PcPages");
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
                    if (!category.Pages.Contains(Settings.Page.Id)) Settings.Open(open);
                    ShowPageTabs();
                    ShowHalf(windows: true);
                };
                SettingsTabs.Children.Add(tab);
                PageTabs.Children.Add(strip);
                _categories[category] = (tab, strip);
                tab.Tag = above;
                above = tab;
            }
            Settings.PageChanged += ShowWindowsPage;
            Settings.ReportStatus = key => Status.SetResourceReference(TextBlock.TextProperty, key);
            Closed += (_, _) => Settings.Shutdown();
            Body.Child = Settings;
        }

        private RadioButton Tab(string style, string group, string nameKey, int glyph)
        {
            var tab = new RadioButton { GroupName = group, Style = (Style)FindResource(style) };
            tab.SetResourceReference(ContentControl.ContentProperty, nameKey);
            tab.SetResourceReference(AutomationProperties.NameProperty, nameKey);
            SetTabGlyph(tab, ((char)glyph).ToString());
            return tab;
        }

        private void ShowHalf(bool windows)
        {
            static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
            WindowsPages.Visibility = WindowsButton.Visibility = Status.Visibility = Shown(windows);
            KillerShellPages.Visibility = ClearDataButton.Visibility = Shown(!windows);
        }

        private void ShowPageTabs()
        {
            var now = PcCategories.Of(Settings.Page.Id);
            // A category of one page needs no tabs of its own.
            foreach (var pair in _categories)
                pair.Value.Strip.Visibility = pair.Key == now && now.Pages.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            _pageTabs[Settings.Page.Id].IsChecked = true;
        }

        private void ShowWindowsPage()
        {
            ShowPageTabs();
            var tab = _categories[PcCategories.Of(Settings.Page.Id)].Tab;
            tab.IsChecked = true;
            tab.BringIntoView();
        }

        /// <summary>Goes to a Windows page by its id. Without one, to the Windows page that was open last.</summary>
        internal void OpenWindowsPage(string page)
        {
            Settings.Open(page);
            ShowWindowsPage();
        }

        /// <summary>Goes to one of KillerShell's own tabs. Without one, to the one that was open last.</summary>
        internal void OpenKillerShellTab(RadioButton? tab = null)
        {
            tab ??= _lastKillerShellTab;
            tab.IsChecked = true;
            tab.BringIntoView();
        }

        private void Windows_Click(object sender, RoutedEventArgs e) => PcPage.OpenWindows(Settings.Page.WindowsPage);
    }
}
