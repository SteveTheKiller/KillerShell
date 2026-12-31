using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using KillerShell.Services;
using KillerShell.Tools;

namespace KillerShell.Controls
{
    /// <summary>
    /// A heading in Settings that folds what is under it, as the sections of KillerPDF's Print and Transform windows do
    /// (SectionHeader in its PageWindowLayout.cs). SettingsMap.cs has the ones that start folded. A section someone folded
    /// or opened stays so.
    /// </summary>
    [ContentProperty(nameof(Body))]
    public sealed class FoldSection : StackPanel
    {
        /// <summary>The names of those someone opened, each after a +, and folded, after a -.</summary>
        internal const string Setting = "SettingsFolds";

        private bool _revealed;
        private readonly DockPanel _head = new() { Margin = new Thickness(9, 0, 9, 4) };
        private readonly FoldBody _room = new();
        private readonly FoldHeading _heading = new();
        private string _name = "";

        public FoldSection()
        {
            _head.Children.Add(_heading);
            Children.Add(_head);
            Children.Add(_room);
            _heading.Checked += (_, _) => _room.Show(true, slide: _heading.ByHand && IsVisible);
            _heading.Unchecked += (_, _) => _room.Show(false, slide: _heading.ByHand && IsVisible);
            _heading.Chosen += Remember;
        }

        /// <param name="end">The button for all that is in it, at the far end of the heading.</param>
        internal FoldSection(string name, FrameworkElement body, IconCode glyph = default, Button? end = null) : this()
        {
            if (glyph.Code != 0) _heading.Show(glyph);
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
                StartOpen(!SettingsMap.StartFolded.Contains(value));
            }
        }

        public UIElement? Body { get => _room.Child; set => _room.Child = value; }

        /// <summary>How it is until someone folds or opens it, or something in it was gone to.</summary>
        internal void StartOpen(bool open)
        {
            if (!_revealed) _heading.IsChecked = Chosen().Contains("+" + _name) || (open && !Chosen().Contains("-" + _name));
        }

        /// <summary>Opens it for now, because something in it was asked for. It isn't remembered.</summary>
        internal void Reveal()
        {
            _revealed = true;
            _heading.IsChecked = true;
            _room.Show(true, slide: false);   // at once, as where it is gets scrolled to
        }

        /// <summary>The heading over a whole part of a page, which is larger and has room over it.</summary>
        internal FoldSection Large()
        {
            _heading.Size = 14;
            _head.Margin = new Thickness(17, 8, 16, 0);
            return this;
        }

        /// <summary>Opens the sections something is in, so that it can be gone to.</summary>
        internal static void Reveal(DependencyObject? spot)
        {
            for (; spot != null; spot = LogicalTreeHelper.GetParent(spot)) if (spot is FoldSection section) section.Reveal();
        }

        internal static List<string> Chosen() => [.. (ThemeManager.GetSetting(Setting) ?? "").Split([','], StringSplitOptions.RemoveEmptyEntries)];

        private void Remember() => Remember(_name, _heading.IsChecked == true);

        internal static void Remember(string name, bool open)
        {
            var chosen = Chosen();
            chosen.RemoveAll(one => one.Substring(1) == name);
            chosen.Add((open ? "+" : "-") + name);
            ThemeManager.SetSetting(Setting, string.Join(",", chosen));
        }
    }

    /// <summary>
    /// A group of tabs down the side of Settings under its heading, which folds them. All are open until someone folds one,
    /// and that is remembered. The open page's tab stays under the folded heading, joined to its page, until another page opens.
    /// </summary>
    internal sealed class SideSection : StackPanel
    {
        private readonly string _name;
        private readonly List<(RadioButton Tab, FoldBody Room)> _tabs = [];

        /// <param name="look">The heading's style.</param>
        /// <param name="place">Which one it is, from the top down.</param>
        internal SideSection(string name, Style look, int place)
        {
            _name = "Side." + name;
            Heading.TakeLook(look, place);
            Heading.Words.SetResourceReference(TextBlock.TextProperty, name);
            Heading.SetResourceReference(AutomationProperties.NameProperty, name);
            AutomationProperties.SetAutomationId(Heading, "Side:" + name);
            Children.Add(Heading);
            Heading.Checked += (_, _) => Show(slide: Heading.ByHand && IsVisible);
            Heading.Unchecked += (_, _) => Show(slide: Heading.ByHand && IsVisible);
            Heading.Chosen += () => FoldSection.Remember(_name, Heading.IsChecked == true);
            // Left folds and Right opens, the other way around in a language that is read from the right.
            Heading.KeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Left or Key.Right)) return;
                e.Handled = true;
                bool open = e.Key == Key.Right == (FlowDirection == FlowDirection.LeftToRight);
                if (open != (Heading.IsChecked == true)) Heading.Choose(open);
            };
            Heading.IsChecked = !FoldSection.Chosen().Contains("-" + _name);
        }

        internal FoldHeading Heading { get; } = new();

        internal void Add(RadioButton tab)
        {
            var room = new FoldBody { Child = tab };
            // The open tab lies over the ones beside it, which are beside its room now (SideTabFace).
            room.SetBinding(Panel.ZIndexProperty, new Binding { Source = tab, Path = new PropertyPath(Panel.ZIndexProperty) });
            _tabs.Add((tab, room));
            Children.Add(room);
            tab.Checked += (_, _) => Show(slide: false);
            tab.Unchecked += (_, _) => Show(slide: false);
            Show(slide: false);
        }

        /// <summary>Opens it because a page in it was asked for. It isn't remembered.</summary>
        internal void Reveal()
        {
            Heading.IsChecked = true;
            Show(slide: false);   // at once, as the tab gets scrolled to
        }

        private void Show(bool slide)
        {
            foreach (var (tab, room) in _tabs) room.Show(Heading.IsChecked == true || tab.IsChecked == true, slide);
        }
    }

    /// <summary>What a heading folds. The settings in it are still found by the search.</summary>
    internal sealed class FoldBody : Decorator
    {
        // How much of its height it takes: all of it, but for the moment it slides.
        private static readonly DependencyProperty ShareProperty = DependencyProperty.Register(
            "Share", typeof(double), typeof(FoldBody), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        private DoubleAnimation? _slide;

        private double Share => (double)GetValue(ShareProperty);

        internal void Show(bool open, bool slide)
        {
            double from = Visibility == Visibility.Visible ? Share : 0;
            if (_slide == null && from == (open ? 1 : 0)) return;
            if (!slide || !Anim.Enabled || Anim.Travel <= 0) { End(open); return; }

            Visibility = Visibility.Visible;
            ClipToBounds = true;
            var move = _slide = new DoubleAnimation(from, open ? 1 : 0, Anim.Length()) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            move.Completed += (_, _) => { if (_slide == move) End(open); };   // one that was replaced is told that it ended too
            BeginAnimation(ShareProperty, move);
        }

        private void End(bool open)
        {
            _slide = null;
            Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            BeginAnimation(ShareProperty, null);
            ClipToBounds = false;
        }

        protected override Size MeasureOverride(Size room)
        {
            var whole = base.MeasureOverride(room);
            return new Size(whole.Width, whole.Height * Share);
        }

        protected override Size ArrangeOverride(Size room)
        {
            if (Child == null || Share >= 1) return base.ArrangeOverride(room);
            Child.Arrange(new Rect(0, 0, room.Width, Math.Max(room.Height, Child.DesiredSize.Height)));
            return room;
        }
    }

    /// <summary>The triangle of a heading. It points down while the heading is open and at the words while it is folded, which are on its left in a
    /// language that is read from the right: WPF mirrors it there. It is cut from paper by hand, and plain in 98SE and a contrast theme.</summary>
    internal sealed class FoldMark : FrameworkElement
    {
        private const double Long = 14, Deep = 8;

        // How far each corner is moved: along the long side and across it, for both of its ends and the tip.
        private static readonly double[][] Cuts = [[0, 0.9, 0.8, 0, -0.9, 0], [0.7, 0, 0, 0.8, 0.8, -0.6], [0.2, 0, 0.5, 0.6, 1, -0.2], [0.5, 0.6, 0.6, 0, -1, -0.5]];

        internal static readonly DependencyProperty IsOpenProperty = Drawn("IsOpen"), FillProperty = Drawn("Fill"), PaperProperty = Drawn("Paper");

        private static DependencyProperty Drawn(string name)
            => DependencyProperty.Register(name, typeof(object), typeof(FoldMark), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        internal FoldMark()
        {
            Width = Height = Long;
            VerticalAlignment = VerticalAlignment.Center;
            SetResourceReference(PaperProperty, "CutPaper");
        }

        /// <summary>Which of the cuts it has.</summary>
        internal int Cut { get; set; }

        protected override void OnRender(DrawingContext dc)
        {
            if (GetValue(FillProperty) is not Brush fill) return;
            double middle = Long / 2;
            var by = GetValue(PaperProperty) is true ? Cuts[Cut % Cuts.Length] : new double[6];
            Point At(double along, double across) => GetValue(IsOpenProperty) is true ? new Point(middle + along, middle + across) : new Point(middle + across, middle + along);
            dc.DrawGeometry(fill, null, CutTab.Shape(At(by[0] - Long / 2, by[1] - Deep / 2), At(by[4], Deep / 2 + by[5] * 0.4), At(Long / 2 - by[2], by[3] - Deep / 2)));
        }
    }

    /// <summary>The heading itself: a triangle and the words, which the mouse, Space and Enter fold and open.</summary>
    internal sealed class FoldHeading : ToggleButton
    {
        private readonly DockPanel _row = new();

        internal FoldMark Mark { get; } = new() { Margin = new Thickness(1, 0, PcRow.GlyphRoom - 15, 0) };

        internal TextBlock Words { get; } = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0) };

        /// <summary>The size of the words.</summary>
        internal double Size { set => FontSize = value; }

        internal FoldHeading()
        {
            Size = 13;
            SetResourceReference(ForegroundProperty, "TextBrush");
            Mark.SetResourceReference(FoldMark.FillProperty, "MutedTextBrush");
            Mark.SetBinding(FoldMark.IsOpenProperty, new Binding(nameof(IsChecked)) { Source = this });
            Words.SetBinding(TextBlock.FontSizeProperty, new Binding(nameof(FontSize)) { Source = this });
            Words.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Foreground)) { Source = this });
            Words.SizeChanged += (_, _) => Level();
            _row.Children.Add(Mark);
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
        }

        // The letters stand below the middle of their line, and the triangle stands at the middle of the letters.
        private void Level()
        {
            var font = Words.FontFamily;
            double capital = new Typeface(font, Words.FontStyle, Words.FontWeight, Words.FontStretch).CapsHeight * Words.FontSize;
            double line = Words.ActualHeight / Math.Max(1, Math.Round(Words.ActualHeight / (font.LineSpacing * Words.FontSize)));   // the words can wrap
            Mark.RenderTransform = new TranslateTransform(0, Words.BaselineOffset - capital / 2 - line / 2);
        }

        /// <summary>Leaves its size, color and face to a style. The words are on one line, and in a tooltip where they don't fit.</summary>
        internal void TakeLook(Style look, int place)
        {
            foreach (var property in new[] { FontSizeProperty, ForegroundProperty, MinHeightProperty, TemplateProperty }) ClearValue(property);
            Mark.Cut = place;
            Mark.Margin = new Thickness(0, 0, 6, 0);
            Mark.SetBinding(FoldMark.FillProperty, new Binding(nameof(Foreground)) { Source = this });
            Words.Margin = new Thickness(0);
            Words.TextWrapping = TextWrapping.NoWrap;
            Words.TextTrimming = TextTrimming.CharacterEllipsis;
            Words.MaxWidth = 240;
            Words.SizeChanged += (_, _) =>
            {
                var whole = new TextBlock { Text = Words.Text, FontFamily = Words.FontFamily, FontSize = Words.FontSize, FontWeight = Words.FontWeight };
                whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (whole.DesiredSize.Width > Words.MaxWidth) Words.SetBinding(ToolTipProperty, new Binding(nameof(TextBlock.Text)) { Source = Words });
                else Words.ClearValue(ToolTipProperty);
            };
            Style = look;
        }

        /// <summary>Someone folded or opened it.</summary>
        internal event Action? Chosen;

        /// <summary>True while it changes because someone folds or opens it.</summary>
        internal bool ByHand { get; private set; }

        // The mouse, the keyboard and a screen reader's Toggle all come through here.
        protected override void OnToggle() => Choose(IsChecked != true);

        internal void Choose(bool open)
        {
            ByHand = true;
            try { IsChecked = open; }
            finally { ByHand = false; }
            Chosen?.Invoke();
        }

        internal void Show(IconCode glyph) => _row.Children.Insert(1, PcPage.Icon(glyph, brush: "PrimaryBrush"));

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == IsCheckedProperty && UIElementAutomationPeer.FromElement(this) is Peer peer) peer.Tell(e.NewValue is true);
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(FoldHeading owner) : ToggleButtonAutomationPeer(owner), IExpandCollapseProvider
        {
            public override object GetPattern(PatternInterface pattern) => pattern == PatternInterface.ExpandCollapse ? this : base.GetPattern(pattern);

            public ExpandCollapseState ExpandCollapseState => Of(owner.IsChecked == true);

            public void Expand() => owner.Choose(true);

            public void Collapse() => owner.Choose(false);

            internal void Tell(bool open) => RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, Of(!open), Of(open));

            private static ExpandCollapseState Of(bool open) => open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
        }
    }
}
