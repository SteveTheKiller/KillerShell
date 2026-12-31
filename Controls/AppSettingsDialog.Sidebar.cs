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

        private readonly Dictionary<SettingsEntry, RadioButton> _tabs = [];
        private readonly Dictionary<SettingsEntry, SideSection> _sides = [];

        /// <summary>Every tab from the top down, the folded ones too.</summary>
        internal IEnumerable<RadioButton> Tabs => _tabs.Values;

        internal IEnumerable<SideSection> Sides => SettingsTabs.Children.OfType<SideSection>();

        /// <summary>Whether the left mouse button is down. A test says so itself.</summary>
        internal Func<bool> MouseHeld = () => Mouse.LeftButton == MouseButtonState.Pressed;

        private void BuildSidebar()
        {
            foreach (var (id, page) in new (string, FrameworkElement)[] { ("general", GeneralPage), ("taskbar", TaskbarPage), ("taskbarlook", BarLookPage), ("clock", ClockPage),
                ("animations", MotionPage), ("associations", AssociationsPage) })
            {
                SettingsPages.Children.Remove(page);
                page.Margin = PcSettingsControl.Around;
                Settings.Take(id, page);
            }

            FrameworkElement? above = null;
            foreach (var group in SettingsMap.Groups)
            {
                SideSection? side = null;
                if (group.NameKey != null)
                {
                    side = new SideSection(group.NameKey, (Style)FindResource("SettingsGroup"), Sides.Count());
                    SettingsTabs.Children.Add(side);
                    above = side.Heading.Words;   // not the heading, whose own IsChecked would pass for an open tab's
                }
                foreach (var entry in group.Entries)
                {
                    var tab = new RadioButton { GroupName = "SettingsTabs", Style = (Style)FindResource("SettingsSideTab"), Tag = above };
                    tab.SetResourceReference(ContentControl.ContentProperty, entry.NameKey);
                    tab.SetResourceReference(AutomationProperties.NameProperty, entry.NameKey);
                    AutomationProperties.SetAutomationId(tab, "Settings:" + entry.Parts[0]);
                    SetTabGlyph(tab, entry.Glyph.Text);
                    KillerFamily.Controls.CutIcon.SetNamed(tab, entry.Glyph.Name);
                    tab.Checked += (_, _) => { if (Settings.Entry != entry) Settings.Open(entry.Parts[0], unfold: false); };
                    if (side == null) SettingsTabs.Children.Add(tab);
                    else
                    {
                        side.Add(tab);
                        _sides[entry] = side;
                    }
                    _tabs[entry] = tab;
                    above = tab;
                }
            }
            // The open tab stays in view, which also puts it there when the window opens straight on its page.
            TabsScroll.SizeChanged += (_, _) =>
            {
                if (Settings.Entry is { } open) Dispatcher.BeginInvoke(new Action(_tabs[open].BringIntoView), DispatcherPriority.Loaded);
            };
            // The scroll bar would stand between the tabs and their page, so the fade alone says that there is more, in 98SE too,
            // whose other lists end at a hard edge beside their bar.
            TabsScroll.Resources["EdgeFadeOpacity"] = 1.0;
            SidebarEdgeFade.Attach(TabsScroll);
            // A tab comes into view clear of the fade, opened or reached with the keyboard. A mouse button going down on one asks
            // for it too, and waits until the tab opens, or it would slide out from under the pointer and the click be lost.
            SettingsTabs.RequestBringIntoView += (_, e) =>
            {
                if (e.TargetObject is not Control tab || tab is not (RadioButton or FoldHeading)) return;
                if (MouseHeld()) { e.Handled = true; return; }
                if (!e.TargetRect.IsEmpty) return;
                e.Handled = true;
                tab.BringIntoView(new Rect(0, -SidebarEdgeFade.Reach, tab.ActualWidth, tab.ActualHeight + 2 * SidebarEdgeFade.Reach));
            };

            Settings.PageChanged += ShowOpen;
            Settings.ReportStatus = key => Status.SetResourceReference(TextBlock.TextProperty, key);
            Closed += (_, _) => Settings.Shutdown();
            Body.Child = Settings;
            BuildSearch();
        }

        // The height it opens with leaves no margin on its screen, so none is taken off it again.
        private bool _tight;

        /// <summary>Makes the window high enough to show every tab, those that are folded away too, before it opens on a screen with
        /// this much room.</summary>
        internal void OpenTall(double room)
        {
            var content = (FrameworkElement)Content;
            var size = new Size(Width, Height);
            content.Measure(size);
            content.Arrange(new Rect(size));
            content.UpdateLayout();
            // The first tab is in no section, so it is always there to be measured.
            double tabs = SettingsTabs.Margin.Top + SettingsTabs.Margin.Bottom + Sides.Sum(side => side.Heading.DesiredSize.Height) + _tabs.Count * _tabs.Values.First().ActualHeight;
            double full = Math.Ceiling(Height - TabsScroll.ActualHeight + tabs);
            (Height, _tight) = OpeningHeight(full, room, Height);
        }

        /// <summary>How high the window opens. <paramref name="full"/> shows every tab, which a screen with little room gets even if no
        /// margin is left. When that doesn't fit, it is as high as the screen easily holds, and the tabs scroll.</summary>
        internal static (double Height, bool Tight) OpeningHeight(double full, double room, double usual)
        {
            double easy = Math.Floor(room * KillerFamily.Windowing.WorkAreaFit.MarginFill);
            return full <= easy ? (full, false) : full <= room ? (full, true) : (easy > usual ? easy : usual, false);
        }

        /// <summary>Goes to a page by the name of one of its parts, such as "power" or "clock" (SettingsMap.cs). Without a name
        /// it stays where it is, or opens on <paramref name="first"/>.</summary>
        internal void Open(string id, string first = "general")
        {
            Settings.Open(id);
            if (Settings.Entry == null) Settings.Open(first, unfold: false);
        }

        private void ShowOpen()
        {
            var tab = _tabs[Settings.Entry!];
            tab.IsChecked = true;
            if (_sides.TryGetValue(Settings.Entry!, out var side)) side.Reveal();
            tab.BringIntoView();
            bool windows = Settings.WindowsPart != null;
            WindowsButton.Visibility = windows ? Visibility.Visible : Visibility.Hidden;
            Status.Visibility = windows ? Visibility.Visible : Visibility.Collapsed;
            ClearDataButton.Visibility = Settings.Part == "general" ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Windows_Click(object sender, RoutedEventArgs e) { if (Settings.WindowsPart is { } page) PcPage.OpenWindows(page.WindowsPage); }
    }
}
