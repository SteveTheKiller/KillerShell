using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;

namespace KillerShell.Controls
{
    // The Settings window's side: a search, and under it a tab for each entry of Tools/SettingsMap.cs.
    public partial class AppSettingsDialog
    {
        internal PcSettingsControl Settings { get; } = new();

        /// <summary>What the status line says about the last change to Windows.</summary>
        internal string Message => Status.Text;

        /// <summary>A tab's height, which is the main window's tab's. In a low window the tabs give up two pixels of it, and from there they scroll.</summary>
        internal const double TabHeight = 26, LowTabHeight = 24;

        private readonly Dictionary<SettingsEntry, RadioButton> _tabs = [];
        private readonly List<(Button Row, SettingsHit Hit)> _found = [];
        private int _chosen = -1;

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
                    tab.Checked += (_, _) => { if (Settings.Entry != entry) Settings.Open(entry.Parts[0]); };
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

        /// <summary>Goes to a page by the name of one of its parts,such as "power" or "clock" (SettingsMap.cs). Without a name
        /// it stays where it is, or opens on <paramref name="first"/>.</summary>
        internal void Open(string id, string first = "general")
        {
            Settings.Open(id);
            if (Settings.Entry == null) Settings.Open(first);
        }

        private void ShowOpen()
        {
            var tab = _tabs[Settings.Entry!];
            tab.IsChecked = true;
            tab.BringIntoView();
            bool windows = Settings.WindowsPart != null;
            WindowsButton.Visibility = windows ? Visibility.Visible : Visibility.Hidden;
            Status.Visibility = windows ? Visibility.Visible : Visibility.Collapsed;
            ClearDataButton.Visibility = Settings.Part == "general" ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Windows_Click(object sender, RoutedEventArgs e) { if (Settings.WindowsPart is { } page) PcPage.OpenWindows(page.WindowsPage); }

        private void BuildSearch()
        {
            FindBox.ToolTipOpening += (_, _) => FindBox.ToolTip = MainWindow.LocStatic("Str_Set_Find") + " (Ctrl+F)";
            FindBox.ToolTip = "";
            FindInput.TextChanged += (_, _) => Find();
            FindInput.PreviewKeyDown += (_, e) => e.Handled = FindKey(e.Key);
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control) return;
                FindInput.Focus();
                FindInput.SelectAll();
                e.Handled = true;
            };
        }

        /// <summary>What a key does in the search box, or false to leave it to the box and the window. Enter and Escape belong to
        /// the box while there is something in it, and to the window's Close button otherwise.</summary>
        internal bool FindKey(Key key)
        {
            bool typed = FindInput.Text.Length > 0;
            if (key == Key.Down) Choose(_chosen + 1, say: true);
            else if (key == Key.Up) Choose(_chosen - 1, say: true);
            else if (key == Key.Enter && typed) { if (_chosen >= 0) GoTo(_found[_chosen].Hit, focus: true); }
            else if (key == Key.Escape && typed) FindInput.Clear();
            else return false;
            return true;
        }

        private void Find()
        {
            string typed = FindInput.Text;
            FindHint.Visibility = typed.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            bool finding = CommandSearch.Normalize(typed).Length > 0;
            if (finding) FoundScroll.Width = Math.Max(0, TabsScroll.ActualWidth > 0 ? TabsScroll.ActualWidth - 8 : FoundScroll.Width);
            FoundList.Children.Clear();
            _found.Clear();
            _chosen = -1;
            // Hidden and not collapsed, so the column stays as wide as the tabs' names need.
            TabsScroll.Visibility = finding ? Visibility.Hidden : Visibility.Visible;
            FoundScroll.Visibility = finding ? Visibility.Visible : Visibility.Collapsed;
            if (!finding) return;
            foreach (var hit in SettingsFinder.Find(typed, Settings.Spots(MainWindow.LocStatic, MainWindow.EnglishText), MainWindow.LocStatic, MainWindow.EnglishText))
            {
                int index = _found.Count;
                var row = Row(hit);
                row.Click += (_, _) => { Choose(index, say: false); GoTo(hit, focus: false); };
                _found.Add((row, hit));
                FoundList.Children.Add(row);
            }
            if (_found.Count > 0) { Choose(0, say: true); return; }
            var none = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 4, 8, 4) };
            none.SetResourceReference(TextBlock.TextProperty, "Str_Set_FindNone");
            none.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            FoundList.Children.Add(none);
            Say(none.Text);
        }

        /// <summary>A result: what it is, and in smaller words the page it is on.</summary>
        private Button Row(SettingsHit hit)
        {
            var name = new TextBlock { Text = hit.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name } };
            if (hit.Under.Length > 0) words.Children.Add(new TextBlock { Text = hit.Under, FontSize = 11, Opacity = 0.75, TextTrimming = TextTrimming.CharacterEllipsis });
            var line = new DockPanel { Margin = new Thickness(8, 3, 8, 3), Children = { PcPage.Icon(hit.Part.Glyph, 14, null), words } };
            var row = new Button { Content = line, Style = (Style)FindResource("FoundRow"), ToolTip = hit.Under.Length > 0 ? hit.Name + "\n" + hit.Under : null, Focusable = false };
            AutomationProperties.SetName(row, Spoken(hit));
            return row;
        }

        private static string Spoken(SettingsHit hit) => hit.Under.Length > 0 ? hit.Name + ", " + hit.Under : hit.Name;

        private void Choose(int index, bool say)
        {
            if (_found.Count == 0) return;
            _chosen = Math.Max(0, Math.Min(index, _found.Count - 1));
            for (int i = 0; i < _found.Count; i++) _found[i].Row.Tag = i == _chosen;
            _found[_chosen].Row.BringIntoView();
            if (say) Say(Spoken(_found[_chosen].Hit));
        }

        // The keyboard stays in the box, so what it chose is read out from here.
        private void Say(string words)
        {
            AutomationProperties.SetName(FindSaid, words);
            (UIElementAutomationPeer.FromElement(FindSaid) ?? UIElementAutomationPeer.CreatePeerForElement(FindSaid))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        /// <summary>Opens what was found, marks it for a moment and, from the keyboard, goes on to its control.</summary>
        private void GoTo(SettingsHit hit, bool focus)
        {
            Settings.Open(hit.Part.Id);
            var spot = hit.Spot is { } setting ? SpotMark.RowOf(setting) : Settings.TitleOf(hit.Part.Id);
            if (hit.Spot != null) Settings.KeepUp(spot);
            if (spot != null) SpotMark.Show(spot);
            if (!focus || (hit.Spot != null ? spot : Settings) is not { } to || (to.Focusable && to.Focus())) return;
            to.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }
}
