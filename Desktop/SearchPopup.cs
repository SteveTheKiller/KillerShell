using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using KillerFamily.Controls;
using KillerShell.Controls;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>A row of a popup's list.</summary>
    internal interface IPopupRow
    {
        string Name { get; }
        bool Heading { get; }

        /// <summary>A heading with a word in it, which stands on a marker stroke. The single letters of the app list don't.</summary>
        bool Worded { get; }
    }

    /// <summary>
    /// A window of the taskbar that comes and goes like a menu, with one box that searches its list: the KillerShell menu and
    /// the clipboard history. The keyboard stays in the box while the arrows move through the list. It is made once, and out
    /// of sight between two times.
    /// </summary>
    internal abstract class SearchPopup : Window
    {
        protected const double Gap = 8;
        private static readonly IntPtr AlwaysOnTop = new(-1);

        private readonly TextBlock _announcer = new() { Width = 0, Height = 0, Opacity = 0, IsHitTestVisible = false };
        private bool _leaving;
        private ContextMenu? _card;   // the one that is open over it
        private ToolTip? _hint;

        // It is only out of sight when it is put away, which WPF doesn't see, so a hint would stay on the desktop. One can
        // also come up just after that.
        static SearchPopup() => EventManager.RegisterClassHandler(typeof(ToolTip), System.Windows.Controls.ToolTip.OpenedEvent, new RoutedEventHandler((sender, _) =>
        {
            var hint = (ToolTip)sender;
            if (hint.PlacementTarget == null || GetWindow(hint.PlacementTarget) is not SearchPopup popup) return;
            if (!popup.IsUp) { hint.IsOpen = false; return; }
            popup.CloseHint();
            popup._hint = hint;
        }));

        /// <param name="id">What a screen reader's script finds it by. The box and the list are named after it.</param>
        protected SearchPopup(string id)
        {
            Title = "KillerShell";
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Desktop/LauncherStyles.xaml") });
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            AutomationProperties.SetAutomationId(this, id);

            // The family dialog's look, as App Settings: the wordmark over the window's background, and panes on it.
            SetResourceReference(BackgroundProperty, "BackgroundBrush");
            Root.SetResourceReference(Border.BackgroundProperty, "BackgroundBrush");
            Root.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
            ThemeMotif.SetBaseBrush(Root, "BackgroundBrush");
            ThemeMotif.SetPart(Root, MotifPart.Popup);

            Box.FontSize = 13;
            Box.Height = 32;
            Box.SetResourceReference(Control.FontFamilyProperty, "UiFont");
            AutomationProperties.SetAutomationId(Box, id + "Search");
            AutomationProperties.SetLiveSetting(_announcer, AutomationLiveSetting.Polite);
            SearchBar.Children.Add(_announcer);
            SearchBar.Children.Add(Box);
            KeyboardNavigation.SetTabIndex(Box, 0);

            List.SetResourceReference(StyleProperty, "LauncherList");
            AutomationProperties.SetAutomationId(List, id + "List");
            List.PreviewMouseMove += (_, e) => { if (RowUnder(e.OriginalSource) is { } row) List.SelectedItem = row; };

            PreviewKeyDown += (_, e) =>
            {
                // The keyboard isn't always in the open card: the pointer leaving it can take it back here.
                if (e.Key == Key.Escape && _card != null) { CloseCard(); e.Handled = true; }
                else e.Handled = Press(e);
            };
            PreviewTextInput += (_, e) =>
            {
                // Typing on anything else searches, as it does everywhere here.
                if (Box.IsKeyboardFocused || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0])) return;
                Box.Focus();
                Box.Text += e.Text;
                Box.CaretIndex = Box.Text.Length;
                e.Handled = true;
            };
            Deactivated += (_, _) => Dismiss(giveBack: false);
            // Alt+F4 puts it away. It is made once and opened again and again.
            Closing += (_, e) => { if (!_leaving) { e.Cancel = true; Dismiss(giveBack: true); } };
        }

        protected Border Root { get; } = new() { BorderThickness = new Thickness(1) };
        protected TextBox Box { get; } = new();

        /// <summary>The box, and what tells a screen reader which row the arrows are on.</summary>
        protected Grid SearchBar { get; } = new() { Margin = new Thickness(Gap, Gap, Gap, 0) };
        protected ListBox List { get; } = new();

        protected IntPtr Handle { get; private set; }

        /// <summary>The scaling of the screen it is on.</summary>
        protected double Scale { get; private set; } = 1;

        /// <summary>The window that was in front before, which gets the keyboard back.</summary>
        protected IntPtr Before { get; private set; }

        internal bool IsUp { get; private set; }

        /// <summary>A key, before what has the keyboard gets it. True when it is dealt with.</summary>
        protected abstract bool Press(KeyEventArgs e);

        /// <summary>It is out of sight now.</summary>
        protected virtual void Emptied() { }

        // ── The window ──────────────────────────────────────────────────────────────────────────

        /// <summary>Puts the content in its frame and makes the window, unseen.</summary>
        protected void Build(UIElement body)
        {
            var grain = new Border { IsHitTestVisible = false };
            grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            grain.SetResourceReference(OpacityProperty, "GrainOpacity");
            KeyboardNavigation.SetTabNavigation(body, KeyboardNavigationMode.Cycle);
            var layers = new Grid();
            layers.Children.Add(grain);
            layers.Children.Add(body);
            Root.Child = layers;
            Content = Root;
            if (_ownFrame)
            {
                // Windows won't shade this window here, so it draws the shadow itself: a see-through
                // window with the menu inset by the shadow's room.
                AllowsTransparency = true;
                Background = Brushes.Transparent;
                Root.Margin = new Thickness(Shade);
                Root.Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = 0.55, Color = Colors.Black };
            }
            layers.ClipToBounds = true;

            Handle = new WindowInteropHelper(this).EnsureHandle();
            DesktopNative.AddExtendedStyle(Handle, 0x80);   // no button of its own, and not in Alt+Tab
            DesktopNative.Cloak(Handle, true);
        }

        /// <summary>The room the drawn shadow takes around the menu, in device-independent pixels.</summary>
        private const double Shade = 12;

        private readonly bool _ownFrame = DrawsOwnFrame(GraphicsHardware.Present, DesktopNative.IsWindows11);

        /// <summary>Windows rounds a window and shades it only on Windows 11 with graphics hardware. In a
        /// virtual machine or on Windows 10 the menu would be a flat square box, so it draws its own.</summary>
        internal static bool DrawsOwnFrame(bool graphicsHardware, bool windows11) => !graphicsHardware || !windows11;

        /// <summary>The window around a menu that draws its own shadow: the shadow's room on each side, cut back at the
        /// edges of the free area (the screen beside the bar) so the window never runs off the screen or over the bar.
        /// Room gives what is left on each side, in pixels.</summary>
        internal static (DesktopNative.Rect Window, DesktopNative.Rect Room) ShadowRoom(DesktopNative.Rect menu, int shade, DesktopNative.Rect free)
        {
            var window = new DesktopNative.Rect
            {
                Left = Math.Max(free.Left, menu.Left - shade), Top = Math.Max(free.Top, menu.Top - shade),
                Right = Math.Min(free.Right, menu.Right + shade), Bottom = Math.Min(free.Bottom, menu.Bottom + shade),
            };
            var room = new DesktopNative.Rect
            {
                Left = menu.Left - window.Left, Top = menu.Top - window.Top,
                Right = window.Right - menu.Right, Bottom = window.Bottom - menu.Bottom,
            };
            return (window, room);
        }

        /// <summary>One of the dialog's panes: its face, edge and shadow, with the grain and ink on it.</summary>
        protected static Border Pane(UIElement content)
        {
            var grain = new Border { IsHitTestVisible = false };
            grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            grain.SetResourceReference(OpacityProperty, "GrainOpacity");
            var face = new Grid();
            face.SetResourceReference(Panel.BackgroundProperty, "ContentPaneBrush");
            ThemeMotif.SetPart(face, MotifPart.Window);
            ThemeMotif.SetBaseBrush(face, "ContentPaneBrush");
            face.Children.Add(grain);
            face.Children.Add(content);
            var pane = new Border { BorderThickness = new Thickness(1), Child = face };
            pane.SetResourceReference(Border.CornerRadiusProperty, "PopupPaneCornerRadius");
            pane.SetResourceReference(Border.BorderBrushProperty, "PaneEdgeBrush");
            pane.SetResourceReference(EffectProperty, "PaneShadowEffect");
            return pane;
        }

        /// <summary>Closes it for good.</summary>
        internal void Leave()
        {
            _leaving = true;
            Close();
        }

        /// <summary>Puts it on a screen, unseen, so it has that screen's scaling before it is measured.</summary>
        /// <param name="before">The window to go back to, when it isn't the one in front.</param>
        protected void Bring(DesktopNative.Rect screen, IntPtr before = default)
        {
            Before = Behind(before != IntPtr.Zero ? before : DesktopNative.GetForegroundWindow(),
                [.. Application.Current.Windows.OfType<SearchPopup>().Where(popup => popup != this).Select(popup => (popup.Handle, popup.Before))]);
            if (!IsVisible) Show();
            DesktopNative.SetWindowPos(Handle, AlwaysOnTop, screen.Left, screen.Top, 0, 0, 0x11);
            Scale = DesktopNative.ScaleOf(Handle);
            DwmChrome.SetRoundedCorners(this, false);
        }

        /// <summary>The window to go back to when another popup is in front, which is about to go away: the one behind that.</summary>
        internal static IntPtr Behind(IntPtr front, IReadOnlyList<(IntPtr Popup, IntPtr Before)> popups)
        {
            for (int looks = 0; looks < popups.Count; looks++)
                foreach (var (popup, before) in popups)
                    if (popup == front) { front = before; break; }
            return front;
        }

        /// <summary>Shows it in its place with the keyboard in the search box, sliding in from an edge.</summary>
        protected void Appear(DesktopNative.Rect place, DesktopNative.Rect free, BarEdge from)
        {
            Settle(place, free);
            IsUp = true;
            DesktopNative.GiveKeyboardTo(Handle);
            Box.Focus();
            Root.Opacity = 0;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>   // once it is drawn
            {
                if (!IsUp) return;
                DesktopNative.Cloak(Handle, false);
                const double rise = 16;
                switch (from)
                {
                    case BarEdge.Left: Anim.SlideInX(Root, -rise); break;
                    case BarEdge.Right: Anim.SlideInX(Root, rise); break;
                    case BarEdge.Top: Anim.SlideInY(Root, -rise); break;
                    default: Anim.SlideInY(Root, rise); break;
                }
            }));
        }

        /// <summary>How high it wants to be at a width, both in pixels.</summary>
        protected int HeightAt(int wide)
        {
            Root.Margin = new Thickness(0);
            Root.Measure(new Size(wide / Scale, double.PositiveInfinity));
            (VisualTreeHelper.GetParent(Root) as UIElement)?.InvalidateMeasure();   // so it is measured again for the height it gets
            return (int)Math.Ceiling(Root.DesiredSize.Height * Scale);
        }

        /// <summary>Gives it its place and size, with the shadow's room around it when it draws its own.</summary>
        protected void Settle(DesktopNative.Rect place, DesktopNative.Rect free)
        {
            if (_ownFrame)
            {
                DesktopNative.Rect room;
                (place, room) = ShadowRoom(place, (int)Math.Round(Shade * Scale), free);
                Root.Margin = new Thickness(room.Left / Scale, room.Top / Scale, room.Right / Scale, room.Bottom / Scale);
            }
            DesktopNative.SetWindowPos(Handle, AlwaysOnTop, place.Left, place.Top, place.Width, place.Height, 0x10);
            UpdateLayout();
        }

        /// <summary>Out of sight. The window is kept, as the previews are (TaskPreviews.cs).</summary>
        internal void Dismiss(bool giveBack)
        {
            if (!IsUp) return;
            IsUp = false;
            DesktopNative.Cloak(Handle, true);
            CloseCard();
            CloseHint();
            List.ItemsSource = null;
            Emptied();
            if (giveBack) DesktopNative.SetForegroundWindow(Before);
        }

        // ── Cards ───────────────────────────────────────────────────────────────────────────────

        /// <summary>Opens a card over it, which goes when it does.</summary>
        protected void ShowCard(ContextMenu card, FrameworkElement over, bool keyboard, Rect place)
        {
            _card = card;
            card.Closed += (_, _) => { if (_card == card) _card = null; };
            CardBuilder.Open(card, over, keyboard, place);
        }

        private void CloseCard()
        {
            if (_card != null) _card.IsOpen = false;
        }

        private void CloseHint()
        {
            if (_hint != null) _hint.IsOpen = false;
            _hint = null;
        }

        // ── The list ────────────────────────────────────────────────────────────────────────────

        /// <summary>The next row that isn't a heading, counted from here in the way the step goes.</summary>
        protected void Select(int index, int step = 1)
        {
            int last = List.Items.Count - 1;
            if (last < 0) return;
            index = Math.Max(0, Math.Min(last, index));
            while (index >= 0 && index <= last && ((IPopupRow)List.Items[index]).Heading) index += step;
            if (index < 0 || index > last) return;
            List.SelectedIndex = index;
            List.ScrollIntoView(index == 1 && ((IPopupRow)List.Items[0]).Heading ? List.Items[0] : List.SelectedItem);
            Announce(((IPopupRow)List.SelectedItem).Name);
        }

        /// <summary>Has a screen reader say something, while the keyboard stays where it is.</summary>
        protected void Announce(string text)
        {
            AutomationProperties.SetName(_announcer, text);
            (UIElementAutomationPeer.FromElement(_announcer) ?? UIElementAutomationPeer.CreatePeerForElement(_announcer))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        /// <summary>The keys that move through the list.</summary>
        protected bool Step(Key key, double rowHeight)
        {
            int page = Math.Max(1, (int)(List.ActualHeight / rowHeight) - 1);
            switch (key)
            {
                case Key.Down: Select(List.SelectedIndex + 1); return true;
                case Key.Up: Select(List.SelectedIndex - 1, -1); return true;
                case Key.PageDown: Select(List.SelectedIndex + page); return true;
                case Key.PageUp: Select(List.SelectedIndex - page, -1); return true;
                default: return false;
            }
        }

        /// <summary>The row under the pointer, unless it is a heading.</summary>
        protected static IPopupRow? RowUnder(object source)
        {
            for (var part = source as DependencyObject; part != null; part = part is Visual ? VisualTreeHelper.GetParent(part) : LogicalTreeHelper.GetParent(part))
                if (part is ListBoxItem item) return item.DataContext is IPopupRow { Heading: false } row ? row : null;
            return null;
        }

        /// <summary>Where a card for the chosen row opens when the keyboard asks for it.</summary>
        protected Rect AtSelected()
            => new((List.ItemContainerGenerator.ContainerFromItem(List.SelectedItem) as FrameworkElement)?.TranslatePoint(new Point(40, 24), List) ?? new Point(), new Size(0, 0));

        // ── Pieces ──────────────────────────────────────────────────────────────────────────────

        /// <summary>The icon and the name in one piece, with what the window is for in its Tag. 98SE has the piece here too, where its
        /// own windows have a caption. Its accents are too dark for the black letters on the stroke, so that has the light end
        /// of the accent's caption.</summary>
        protected sealed class Head : ContentControl
        {
            private static readonly DependencyProperty CaptionProperty = DependencyProperty.Register("Caption", typeof(Brush), typeof(Head), new PropertyMetadata(null, (d, _) => ((Head)d).Follow()));

            internal Head(ResourceDictionary styles)
            {
                Focusable = false;
                HorizontalAlignment = HorizontalAlignment.Left;
                VerticalAlignment = VerticalAlignment.Center;
                ContentTemplate = (DataTemplate)styles["LauncherTitle"];
                Content = BarMenu.Artwork();
                SetResourceReference(CaptionProperty, "DialogTitleBarBrush");   // another one in every theme and accent, and in a contrast theme
                Follow();
            }

            private void Follow()
            {
                bool classic = Application.Current?.TryFindResource("UseDialogCaption") is true && !SystemParameters.HighContrast;
                if (classic && GetValue(CaptionProperty) is LinearGradientBrush { GradientStops: { Count: > 0 } stops })
                {
                    Resources["HeadingMarkerBrush"] = new SolidColorBrush(stops.OrderBy(stop => stop.Offset).Last().Color);
                    Resources["CutPaper"] = true;
                    return;
                }
                Resources.Remove("CutPaper");
                Resources.Remove("HeadingMarkerBrush");
            }
        }

        /// <param name="size">How large 98SE shows the code.</param>
        /// <param name="iconSize">How large the Killer icon is.</param>
        protected static CutIcon Symbol(Controls.IconCode glyph, double size, double iconSize = 20)
        {
            var symbol = new TextBlock { Text = glyph.Text, FontSize = size };
            symbol.SetResourceReference(StyleProperty, "LauncherGlyph");
            return new CutIcon { Size = iconSize, Icon = glyph.Name, Child = symbol, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        protected static Button TopButton(string id, Controls.IconCode glyph, string key, Action<Button> run)
        {
            var button = new Button { Content = Symbol(glyph, 16), ToolTip = Text(key), Width = 36, Height = 32, Padding = new Thickness(0), Margin = new Thickness(Gap / 2, 0, 0, 0), VerticalContentAlignment = VerticalAlignment.Center };
            button.SetResourceReference(StyleProperty, "LauncherTile");
            AutomationProperties.SetName(button, Text(key));
            AutomationProperties.SetAutomationId(button, id);
            button.Click += (_, _) => run(button);
            return button;
        }

        protected static string Text(string key) => Shell.MainWindow.LocStatic(key);
    }
}
