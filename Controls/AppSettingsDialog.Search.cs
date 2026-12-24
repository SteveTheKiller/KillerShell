using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KillerFamily.Layout;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;

namespace KillerShell.Controls
{
    // The Settings window's search, in its title bar. It is the main window's tool search (Shell/ToolSearch.cs): the magnifier
    // or Ctrl+F opens a box that grows out of it and takes its place, what is found hangs from the box as a list, and Escape,
    // Tab or a click elsewhere puts the box away. What there is to find comes from Tools/SettingsFinder.cs.
    public partial class AppSettingsDialog
    {
        private const double FindWidth = 280, FindNarrowest = 150;
        private const int FindPage = 5;

        private readonly List<(Button Row, TextBlock? Page, SettingsHit Hit)> _found = [];
        private int _chosen = -1;
        private bool _finding;
        private IInputElement? _findReturn;   // what had the keyboard before the box opened

        /// <summary>Whether the list hangs from the box. A window that isn't on the screen has no list of its own there.</summary>
        internal bool IsListing { get; private set; }

        private void BuildSearch()
        {
            FindButton.ToolTipOpening += (_, _) => FindButton.ToolTip = MainWindow.LocStatic("Str_Set_Find") + " (Ctrl+F)";
            FindButton.ToolTip = "";
            FindButton.Click += (_, _) => OpenFind();
            FindInput.TextChanged += (_, _) => Find();
            FindInput.PreviewKeyDown += (_, e) => e.Handled = FindKey(e.Key);
            // A press on the box's edge is for the box, and doesn't drag the window.
            FindBox.MouseLeftButtonDown += (_, e) => { FindInput.Focus(); e.Handled = true; };
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control) return;
                OpenFind();
                e.Handled = true;
            };

            FindPopup.Opened += (_, _) =>
            {
                // WPF reuses the size from last time when the window's width or reading direction changed while the list was away.
                for (DependencyObject? part = FindCard; part != null; part = VisualTreeHelper.GetParent(part)) (part as UIElement)?.InvalidateMeasure();
            };
            Deactivated += (_, _) => CloseFind(goBack: false);
            LocationChanged += (_, _) => CloseFind(goBack: false);
            SizeChanged += (_, _) => CloseFind(goBack: false);
            PreviewMouseDown += (_, _) => { if (!FindBox.IsMouseOver && !FindCard.IsMouseOver) CloseFind(goBack: false); };
            FindInput.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (!FindInput.IsKeyboardFocusWithin) CloseFind(goBack: false);
            }));
        }

        /// <summary>Opens the box, empty. One that is open keeps its words, all of them selected.</summary>
        internal void OpenFind()
        {
            if (_finding)
            {
                FindInput.Focus();
                FindInput.SelectAll();
                return;
            }
            _finding = true;
            _findReturn = Keyboard.FocusedElement;
            FindBox.Height = Math.Min(24, TryFindResource("CaptionButtonHeight") is double caption ? caption : 24);
            FindInput.Text = "";

            // The box leaves the window's name alone, and the list is as wide as the box.
            double button = FindButton.ActualWidth + FindButton.Margin.Left + FindButton.Margin.Right;
            double end = FindClose.TranslatePoint(new Point(), RootBorder).X - FindBox.Margin.Right;
            double start = TitleParts.TranslatePoint(new Point(TitleParts.ActualWidth, 0), RootBorder).X + 12;
            double width = Math.Max(FindNarrowest, Math.Min(FindWidth, Math.Floor(end - start)));
            FindCard.Width = width;
            FoundScroll.MaxHeight = Math.Max(80, RootBorder.ActualHeight - 80);
            FindButton.Visibility = Visibility.Collapsed;
            FindBox.Visibility = Visibility.Visible;

            if (IsVisible && Motion.Slides)
            {
                var grow = new DoubleAnimation(button, width, Anim.Length(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                grow.Completed += (_, _) =>
                {
                    if (!_finding) return;
                    FindBox.BeginAnimation(WidthProperty, null);
                    FindBox.Width = width;
                    List(IsListing);
                };
                FindBox.BeginAnimation(WidthProperty, grow);
            }
            else FindBox.Width = width;
            FindBox.UpdateLayout();
            Keyboard.Focus(FindInput);
        }

        /// <param name="goBack">Gives the keyboard back to what had it before.</param>
        internal void CloseFind(bool goBack)
        {
            if (!_finding) return;
            _finding = false;
            bool typing = FindInput.IsKeyboardFocusWithin;
            List(false);
            FindBox.BeginAnimation(WidthProperty, null);
            FindBox.Width = 0;
            FindBox.Visibility = Visibility.Collapsed;
            FindButton.Visibility = Visibility.Visible;
            if (goBack && typing && (_findReturn is not UIElement { IsVisible: true } before || !ReferenceEquals(Keyboard.Focus(before), before))) Keyboard.Focus(this);
            _findReturn = null;
        }

        // The list hangs straight off the box: the corners where they meet are square meanwhile.
        private void List(bool shown)
        {
            IsListing = shown;
            FindBox.SetResourceReference(Border.CornerRadiusProperty, "SmallCornerRadius");
            FindCard.SetResourceReference(Border.CornerRadiusProperty, "SmallCornerRadius");
            if (shown)
            {
                FindBox.CornerRadius = Squared(ComboDrop.SquareBottom, FindBox.CornerRadius);
                FindCard.CornerRadius = Squared(ComboDrop.SquareTop, FindCard.CornerRadius);
                FindBox.SetResourceReference(EffectProperty, "ComboPopupShadow");
            }
            else FindBox.ClearValue(EffectProperty);
            FindPopup.IsOpen = shown && IsVisible && !FindBox.HasAnimatedProperties;   // it drops once the box has grown

            static CornerRadius Squared(IValueConverter square, CornerRadius corners)
                => square.Convert(corners, typeof(CornerRadius), "", CultureInfo.InvariantCulture) is CornerRadius squared ? squared : corners;
        }

        /// <summary>What a key does in the search box, or false to leave it to the box and the window.</summary>
        internal bool FindKey(Key key)
        {
            if (!_finding) return false;
            switch (key)
            {
                case Key.Down: Choose(_chosen + 1, say: true); break;
                case Key.Up: Choose(_chosen - 1, say: true); break;
                case Key.PageDown: Choose(_chosen + FindPage, say: true); break;
                case Key.PageUp: Choose(_chosen - FindPage, say: true); break;
                case Key.Enter: if (_chosen >= 0) GoTo(_found[_chosen].Hit, focus: true); break;
                case Key.Escape or Key.Tab: CloseFind(goBack: true); break;
                default: return false;
            }
            return true;
        }

        private void Find()
        {
            string typed = FindInput.Text;
            FindHint.Visibility = typed.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            FoundList.Children.Clear();
            _found.Clear();
            _chosen = -1;
            bool words = CommandSearch.Normalize(typed).Length > 0;
            if (words)
                foreach (var hit in SettingsFinder.Find(typed, Settings.Spots(MainWindow.LocStatic, MainWindow.EnglishText), MainWindow.LocStatic, MainWindow.EnglishText))
                {
                    int index = _found.Count;
                    var (row, page) = Row(hit);
                    row.MouseEnter += (_, _) => Choose(index, say: false);
                    row.Click += (_, _) => GoTo(hit, focus: false);
                    _found.Add((row, page, hit));
                    FoundList.Children.Add(row);
                }
            if (words != IsListing) List(words);
            if (!words) return;
            if (_found.Count > 0) { Choose(0, say: true); return; }
            var none = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 6, 8, 6) };
            none.SetResourceReference(TextBlock.TextProperty, "Str_Set_FindNone");
            none.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            FoundList.Children.Add(none);
            Say(none.Text);
        }

        /// <summary>A result: what it is, and in smaller words the page it is on.</summary>
        private (Button Row, TextBlock? Page) Row(SettingsHit hit)
        {
            var name = new TextBlock { Text = hit.Name, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name } };
            var page = hit.Under.Length > 0 ? new TextBlock { Text = hit.Under, FontSize = 11, TextWrapping = TextWrapping.Wrap } : null;
            if (page != null) words.Children.Add(page);
            var line = new DockPanel { Margin = new Thickness(8, 3, 8, 3), Children = { PcPage.Icon(hit.Part.Glyph, 14, null), words } };
            var row = new Button { Content = line, Style = (Style)FindResource("FoundRow"), Focusable = false };
            AutomationProperties.SetName(row, Spoken(hit));
            return (row, page);
        }

        private static string Spoken(SettingsHit hit) => hit.Under.Length > 0 ? hit.Name + ", " + hit.Under : hit.Name;

        private void Choose(int index, bool say)
        {
            if (_found.Count == 0) return;
            _chosen = Math.Max(0, Math.Min(index, _found.Count - 1));
            for (int i = 0; i < _found.Count; i++)
            {
                _found[i].Row.Tag = i == _chosen;
                if (_found[i].Page is { } page) page.Opacity = i == _chosen ? 1 : 0.75;   // the chosen row's color is only just readable on it
            }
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
            CloseFind(goBack: !focus);
            Settings.Open(hit.Part.Id);
            var spot = hit.Spot is { } setting ? SpotMark.RowOf(setting) : Settings.TitleOf(hit.Part.Id);
            if (hit.Spot != null) Settings.KeepUp(spot);
            if (spot != null) SpotMark.Show(spot);
            if (!focus || (hit.Spot != null ? spot : Settings) is not { } to || (to.Focusable && to.Focus())) return;
            to.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }
}
