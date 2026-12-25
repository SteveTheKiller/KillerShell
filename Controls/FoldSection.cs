using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Tools;

namespace KillerShell.Controls
{
    /// <summary>
    /// A heading in Settings that folds what is under it, as the sections of KillerPDF's Print and Transform windows do
    /// (SectionHeader in its PageWindowLayout.cs). Every section starts open, and one that was folded stays so.
    /// </summary>
    [ContentProperty(nameof(Body))]
    public sealed class FoldSection : StackPanel
    {
        /// <summary>The names of the folded ones.</summary>
        private const string Setting = "SettingsFolded";

        private readonly DockPanel _head = new() { Margin = new Thickness(9, 0, 9, 4) };
        private readonly FoldBody _room = new();
        private readonly FoldHeading _heading = new();
        private string _name = "";

        public FoldSection()
        {
            _head.Children.Add(_heading);
            Children.Add(_head);
            Children.Add(_room);
            _heading.Checked += (_, _) => Fold(false);
            _heading.Unchecked += (_, _) => Fold(true);
        }

        /// <param name="end">The button for all that is in it, at the far end of the heading.</param>
        internal FoldSection(string name, FrameworkElement body, int glyph = 0, Button? end = null) : this()
        {
            if (glyph != 0) _heading.Show(glyph);
            if (end != null)
            {
                DockPanel.SetDock(end, Dock.Right);
                _head.Children.Insert(0, end);
            }
            (Heading, Body) = (name, body);
        }

        /// <summary>The key of its heading's words, which it is also remembered by.</summary>
        public string Heading
        {
            get => _name;
            set
            {
                _name = value;
                _heading.Words.SetResourceReference(TextBlock.TextProperty, value);
                _heading.SetResourceReference(AutomationProperties.NameProperty, value);
                AutomationProperties.SetAutomationId(_heading, "Fold:" + value);
                _heading.IsChecked = !Folded().Contains(value);
            }
        }

        public UIElement? Body { get => _room.Child; set => _room.Child = value; }

        internal bool IsOpen { get => _heading.IsChecked == true; set => _heading.IsChecked = value; }

        /// <summary>The heading over a whole part of a page, which is larger and has room over it.</summary>
        internal FoldSection Large()
        {
            _heading.Size = 16;
            _head.Margin = new Thickness(17, 8, 16, 0);
            return this;
        }

        /// <summary>Opens the sections something is in, so that it can be gone to.</summary>
        internal static void Reveal(DependencyObject? spot)
        {
            for (; spot != null; spot = LogicalTreeHelper.GetParent(spot)) if (spot is FoldSection section) section.IsOpen = true;
        }

        private static List<string> Folded() => [.. (ThemeManager.GetSetting(Setting) ?? "").Split([','], StringSplitOptions.RemoveEmptyEntries)];

        private void Fold(bool folded)
        {
            _room.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
            var names = Folded();
            if (names.Contains(_name) == folded) return;
            if (folded) names.Add(_name); else names.Remove(_name);
            ThemeManager.SetSetting(Setting, string.Join(",", names));
        }
    }

    /// <summary>What a heading folds. The settings in it are still found by the search.</summary>
    internal sealed class FoldBody : Decorator { }

    /// <summary>The heading itself: a chevron and the words, which the mouse, Space and Enter fold and open.</summary>
    internal sealed class FoldHeading : ToggleButton
    {
        private readonly TextBlock _chevron = new() { Width = 16, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, PcRow.GlyphRoom - 16, 0) };
        private readonly DockPanel _row = new();

        internal TextBlock Words { get; } = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0) };

        /// <summary>The size of the words, and of the chevron with them.</summary>
        internal double Size { set => _chevron.FontSize = Words.FontSize = value; }

        internal FoldHeading()
        {
            Size = 14;
            _chevron.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            Words.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _row.Children.Add(_chevron);
            _row.Children.Add(Words);
            Content = _row;
            MinHeight = 22;
            Cursor = Cursors.Hand;
            IsChecked = true;

            var face = new FrameworkElementFactory(typeof(Border));
            face.SetValue(Border.BackgroundProperty, Brushes.Transparent);   // all of its line can be clicked
            var words = new FrameworkElementFactory(typeof(ContentPresenter));
            words.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            face.AppendChild(words);
            Template = new ControlTemplate(typeof(ToggleButton)) { VisualTree = face };
            Turn();
        }

        internal void Show(int glyph) => _row.Children.Insert(1, PcPage.Icon(glyph, brush: "PrimaryBrush"));

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property != IsCheckedProperty && e.Property != FlowDirectionProperty) return;
            Turn();
            if (e.Property == IsCheckedProperty && UIElementAutomationPeer.FromElement(this) is Peer peer) peer.Tell(e.NewValue is true);
        }

        // Closed, it points at the words, which are on its left in a language that is read from the right.
        private void Turn()
        {
            if (_chevron != null) _chevron.Text = IsChecked == true ? "\u25BE" : FlowDirection == FlowDirection.RightToLeft ? "\u25C2" : "\u25B8";
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(FoldHeading owner) : ToggleButtonAutomationPeer(owner), IExpandCollapseProvider
        {
            public override object GetPattern(PatternInterface pattern) => pattern == PatternInterface.ExpandCollapse ? this : base.GetPattern(pattern);

            public ExpandCollapseState ExpandCollapseState => Of(owner.IsChecked == true);

            public void Expand() => owner.IsChecked = true;

            public void Collapse() => owner.IsChecked = false;

            internal void Tell(bool open) => RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, Of(!open), Of(open));

            private static ExpandCollapseState Of(bool open) => open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
        }
    }
}
