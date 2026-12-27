using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;

namespace KillerShell.Controls
{
    // The Settings window's side: a tab for each entry of Tools/SettingsMap.cs. The search is in AppSettingsDialog.Search.cs.
    public partial class AppSettingsDialog
    {
        internal PcSettingsControl Settings { get; } = new();

        /// <summary>What the status line says about the last change to Windows.</summary>
        internal string Message => Status.Text;

        /// <summary>A tab's height, which is the main window's tab's. In a low window the tabs give up two pixels of it, and from there they scroll.</summary>
        internal const double TabHeight = 26, LowTabHeight = 24;

        private readonly Dictionary<SettingsEntry, RadioButton> _tabs = [];

        /// <summary>Whether the left mouse button is down. A test says so itself.</summary>
        internal Func<bool> MouseHeld = () => Mouse.LeftButton == MouseButtonState.Pressed;

        private void BuildSidebar()
        {
            foreach (var (id, page) in new (string, FrameworkElement)[] { ("general", GeneralPage), ("taskbar", TaskbarPage), ("taskbarlook", BarLookPage), ("clock", ClockPage),
                ("animations", MotionPage), ("associations", AssociationsPage) })
            {
                SettingsPages.Children.Remove(page);
                page.Margin = PcSettingsControl.Around;
                System.Windows.Documents.TextElement.SetFontSize(page, 13);   // the Windows pages' size
                Settings.Take(id, page);
            }

            FrameworkElement? above = null;
            foreach (var group in SettingsMap.Groups)
            {
                if (group.NameKey != null)
                {
                    var heading = new TextBlock { Style = (Style)FindResource("SettingsGroup") };
                    heading.SetResourceReference(TextBlock.TextProperty, group.NameKey);
                    SettingsTabs.Children.Add(heading);
                    above = heading;
                }
                foreach (var entry in group.Entries)
                {
                    var tab = new RadioButton { GroupName = "SettingsTabs", Style = (Style)FindResource("SettingsSideTab"), Tag = above };
                    tab.SetResourceReference(ContentControl.ContentProperty, entry.NameKey);
                    tab.SetResourceReference(AutomationProperties.NameProperty, entry.NameKey);
                    AutomationProperties.SetAutomationId(tab, "Settings:" + entry.Parts[0]);
                    SetTabGlyph(tab, ((char)entry.Glyph).ToString());
                    tab.Checked += (_, _) => { if (Settings.Entry != entry) Settings.Open(entry.Parts[0], unfold: false); };
                    SettingsTabs.Children.Add(tab);
                    _tabs[entry] = tab;
                    above = tab;
                }
            }
            // The open tab stays in view, which also puts it there when the window opens straight on its page.
            TabsScroll.SizeChanged += (_, _) =>
            {
                FitTabs();
                if (Settings.Entry is { } open) Dispatcher.BeginInvoke(new Action(_tabs[open].BringIntoView), DispatcherPriority.Loaded);
            };
            SettingsTabs.SizeChanged += (_, _) => FitTabs();
            // The scroll bar would stand between the tabs and their page, so the fade alone says that there is more, in 98SE too,
            // whose other lists end at a hard edge beside their bar.
            TabsScroll.Resources["EdgeFadeOpacity"] = 1.0;
            SidebarEdgeFade.Attach(TabsScroll);
            // A tab comes into view clear of the fade, opened or reached with the keyboard. A mouse button going down on one asks
            // for it too, and waits until the tab opens, or it would slide out from under the pointer and the click be lost.
            SettingsTabs.RequestBringIntoView += (_, e) =>
            {
                if (e.TargetObject is not RadioButton tab) return;
                if (MouseHeld()) { e.Handled = true; return; }
                if (!e.TargetRect.IsEmpty) return;
                e.Handled = true;
                tab.BringIntoView(new Rect(0, -SidebarEdgeFade.Reach, tab.ActualWidth, tab.ActualHeight + 2 * SidebarEdgeFade.Reach));
            };

            TabsScroll.ScrollChanged += (_, _) => JoinTop();
            Settings.PageChanged += ShowOpen;
            Settings.ReportStatus = key => Status.SetResourceReference(TextBlock.TextProperty, key);
            Closed += (_, _) => Settings.Shutdown();
            Body.Child = Settings;
            BuildSearch();
        }

        /// <summary>What stands in the column besides the tabs: the names over their groups, and the room at both ends.</summary>
        private double AroundTabs => SettingsTabs.Children.OfType<TextBlock>().Sum(heading => heading.DesiredSize.Height)
            + SettingsTabs.Margin.Top + SettingsTabs.Margin.Bottom;

        private void FitTabs()
        {
            double each = Math.Max(LowTabHeight, Math.Min(TabHeight, Math.Floor((TabsScroll.ActualHeight - AroundTabs) / _tabs.Count)));
            foreach (var tab in _tabs.Values) tab.Height = each;
            TopTabShade.Height = each;
        }

        // The height it opens with leaves no margin on its screen, so none is taken off it again.
        private bool _tight;

        /// <summary>Makes the window high enough to show every tab, before it opens on a screen with this much room.</summary>
        internal void OpenTall(double room)
        {
            var content = (FrameworkElement)Content;
            var size = new Size(Width, Height);
            content.Measure(size);
            content.Arrange(new Rect(size));
            content.UpdateLayout();
            double full = Math.Ceiling(Height - TabsScroll.ActualHeight + AroundTabs + _tabs.Count * TabHeight);
            (Height, _tight) = OpeningHeight(full, full - _tabs.Count * (TabHeight - LowTabHeight), room, Height);
        }

        /// <summary>How high the window opens. <paramref name="full"/> shows every tab, and so does <paramref name="low"/> when each
        /// gives up its two pixels, which a screen with little room gets even if no margin is left. When not even that fits, it
        /// opens with its usual height and the tabs scroll.</summary>
        internal static (double Height, bool Tight) OpeningHeight(double full, double low, double room, double usual)
        {
            double easy = Math.Floor(room * KillerFamily.Windowing.WorkAreaFit.MarginFill);
            return easy >= low ? (Math.Min(full, easy), false) : room >= low ? (low, true) : (usual, false);
        }

        /// <summary>Goes to a page by the name of one of its parts, such as "power" or "clock" (SettingsMap.cs). Without a name
        /// it stays where it is, or opens on <paramref name="first"/>.</summary>
        internal void Open(string id, string first = "general")
        {
            Settings.Open(id);
            if (Settings.Entry == null) Settings.Open(first, unfold: false);
        }

        // The first tab stands at the page's top edge. While it is open there, the page has no corner beside it, and the window
        // draws the tab's shadow, which reaches out above the list.
        private void JoinTop()
        {
            bool joined = SettingsTabs.Children[0] is RadioButton { IsChecked: true } && TabsScroll.VerticalOffset < 0.5;
            SettingsPane.Tag = joined ? "joined" : null;
            TopTabShade.Visibility = joined ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowOpen()
        {
            var tab = _tabs[Settings.Entry!];
            tab.IsChecked = true;
            JoinTop();
            tab.BringIntoView();
            bool windows = Settings.WindowsPart != null;
            WindowsButton.Visibility = windows ? Visibility.Visible : Visibility.Hidden;
            Status.Visibility = windows ? Visibility.Visible : Visibility.Collapsed;
            ClearDataButton.Visibility = Settings.Part == "general" ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Windows_Click(object sender, RoutedEventArgs e) { if (Settings.WindowsPart is { } page) PcPage.OpenWindows(page.WindowsPage); }
    }
}
