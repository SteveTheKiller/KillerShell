using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KillerFamily.Controls;
using KillerShell.Controls;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>One bar's window buttons and pinned programs. The buttons shorten together as windows open, so every
    /// one stays on the bar, and a full bar grows another row (BarRows.cs). An upright bar shows icons alone.</summary>
    internal sealed class TaskStrip : Panel
    {
        private readonly WindowIcons _icons;
        private readonly Dictionary<string, TaskButton> _buttons = [];
        private BarShape _shape = null!;
        private TaskPreviews? _previews;
        private IntPtr _inFront;
        private int _rows = 1;

        private readonly Action<TaskGroup, TaskGroup, bool> _move;
        private readonly DispatcherTimer _dragRest = new() { Interval = TimeSpan.FromMilliseconds(600) };
        private TaskButton? _pressed, _dragged, _dragOver;
        private Point _pressedAt, _at;   // where the pointer is now
        private Vector _grab;            // how far into the button it took hold

        /// <summary>The buttons need this many rows now. The bar answers by setting <see cref="Rows"/>.</summary>
        internal event Action<int>? NeedsRows;

        internal int Rows
        {
            set
            {
                _rows = value;
                MeasureAgain();
            }
        }

        /// <summary>The longest the strip could get. A dock has more than its strip shows, and fills that before it grows a row.</summary>
        internal double Room
        {
            set
            {
                if (Math.Abs(value - _room) < 0.01) return;
                _room = value;
                InvalidateArrange();
            }
        }

        private double _room;

        /// <summary>The length with no button shortened, which is endless once they need more than one row.</summary>
        internal double Natural => _rows > 1 ? double.PositiveInfinity : BarRows.Length(IconsAlone(), _shape);

        /// <summary>The row around it too, which a dock's length comes from.</summary>
        private void MeasureAgain()
        {
            InvalidateMeasure();
            (VisualTreeHelper.GetParent(this) as UIElement)?.InvalidateMeasure();
        }

        /// <param name="move">Puts the first button's windows or pin before the second's, or after them.</param>
        internal TaskStrip(WindowIcons icons, Action<TaskGroup, TaskGroup, bool> move)
        {
            _icons = icons;
            _move = move;
            ClipToBounds = true;
            _dragRest.Tick += (_, _) =>
            {
                _dragRest.Stop();
                if (_dragOver == null) return;
                var group = _dragOver.Group;
                if (group.Windows.Count == 1) WindowControl.Show(group.Windows[0].Handle);
                else if (group.Windows.Count > 1) Previews().Toggle(_dragOver, group, _shape, keyboard: false);
            };
            _iconRest.Tick += (_, _) =>
            {
                if (_iconWaits.Count == 0) { _iconRest.Stop(); return; }
                foreach (var button in _iconWaits.Where(_buttons.ContainsValue)) AskForIcon(button);
                _iconWaits.Clear();
            };
        }

        /// <summary>Something here needs the bar to stay out.</summary>
        internal bool Busy => _dragged != null || _dragOver != null || _previews?.IsUp == true || _buttons.Values.Any(b => b.Group.Flashing);

        internal BarShape Shape
        {
            set
            {
                _shape = value;
                _previews?.Dismiss();
                foreach (var button in _buttons.Values) button.Fit(_shape);
                RefreshIcons();
                MeasureAgain();
            }
        }

        internal void Show(IReadOnlyList<TaskGroup> groups, IntPtr inFront)
        {
            _inFront = inFront;
            foreach (var gone in _buttons.Keys.Except(groups.Select(g => g.Key)).ToList())
            {
                if (_previews?.IsFor(_buttons[gone]) == true) _previews.Dismiss();
                Children.Remove(_buttons[gone]);
                _buttons.Remove(gone);
            }
            for (int i = 0; i < groups.Count; i++)
            {
                if (!_buttons.TryGetValue(groups[i].Key, out var button)) _buttons[groups[i].Key] = button = NewButton();
                int at = Children.IndexOf(button);
                if (at != i)
                {
                    if (at >= 0) Children.RemoveAt(at);
                    Children.Insert(i, button);
                }
                var before = button.Group?.Windows.FirstOrDefault();
                if (button.Take(groups[i], inFront)) AskForIcon(button);
                else if (before != null && groups[i].Windows[0] is var now && (before.Title != now.Title || before.Redraws != now.Redraws)) AskForIconAgain(button);
                _previews?.Follow(button, groups[i]);
            }
            ShowStarts();
            MeasureAgain();   // a pinned program's button changes length when it opens
        }

        /// <summary>The icons again, at the size a new scaling needs.</summary>
        internal void RefreshIcons()
        {
            foreach (var button in _buttons.Values) AskForIcon(button);
        }

        private TaskButton NewButton()
        {
            var button = new TaskButton();
            button.Fit(_shape);
            button.Click += (_, _) =>
            {
                var group = button.Group;
                var does = TaskCard.Clicked(TaskCard.AnotherWindow(group.App) != null, Keyboard.Modifiers == ModifierKeys.Shift, group.Windows.Count);
                if (does == TaskPress.Previews) { Previews().Toggle(button, group, _shape, keyboard: button.IsKeyboardFocused); return; }
                _previews?.Dismiss();
                if (does == TaskPress.Another) TaskCard.StartAnother(group.App);
                else if (does == TaskPress.Start) Start(button, again: Keyboard.Modifiers == ModifierKeys.Shift);
                else WindowControl.Click(group.Windows[0].Handle, _inFront);
            };
            button.MouseUp += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.Middle) return;
                var group = button.Group;
                var does = TaskCard.MiddleClicked(TaskCard.AnotherWindow(group.App) != null, group.Windows.Count);
                if (does == TaskPress.Nothing) return;
                if (does == TaskPress.Another) { _previews?.Dismiss(); TaskCard.StartAnother(group.App); }
                else WindowControl.Close(group.Windows[0].Handle);
                e.Handled = true;
            };
            BarCard.OnRightClick(button, () => OpenCard(button));
            button.MouseEnter += (_, _) => Previews().Rest(button, button.Group, _shape);
            button.MouseLeave += (_, _) => _previews?.PointerLeft();
            button.ToolTipOpening += (_, e) => e.Handled = !button.NeedsItsName(_previews?.IsFor(button) == true);
            button.PreviewMouseLeftButtonDown += (_, e) => Press(button, e.GetPosition(this));

            // A file dragged from another program can't be dropped here. Resting on a button brings its window
            // forward, to drop it there.
            button.AllowDrop = true;
            button.DragEnter += (_, _) => { _dragOver = button; _dragRest.Stop(); _dragRest.Start(); };
            button.DragLeave += (_, _) => { _dragOver = null; _dragRest.Stop(); };
            button.DragOver += (_, e) => { e.Effects = DragDropEffects.None; e.Handled = true; };
            button.Drop += (_, e) => { _dragOver = null; _dragRest.Stop(); e.Handled = true; };
            return button;
        }

        /// <summary>A press that moves along the bar drags the button. The strip holds the mouse from there, so the
        /// button's own click never comes.</summary>
        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e);
            if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(); return; }
            DragTo(e.GetPosition(this));
        }

        internal void Press(TaskButton button, Point at)
        {
            _pressed = button;
            _pressedAt = at;
            _grab = at - (BoxOf(button).TopLeft + DragShift.Offset(button));
        }

        /// <summary>The button stays where the pointer holds it, and the ones it passes make room, as a pane's tabs do
        /// (Controls/DragShift.cs).</summary>
        internal void DragTo(Point at)
        {
            if (_dragged != null && !Children.Contains(_dragged)) { EndDrag(); return; }   // its window closed
            if (_dragged == null)
            {
                if (_pressed == null || !Children.Contains(_pressed)
                    || Math.Abs(at.X - _pressedAt.X) < 2 * SystemParameters.MinimumHorizontalDragDistance && Math.Abs(at.Y - _pressedAt.Y) < 2 * SystemParameters.MinimumVerticalDragDistance) return;
                _dragged = _pressed;
                _previews?.Dismiss();
                TaskButton.SetIsLifted(_dragged, true);
                SetZIndex(_dragged, 3);
                CaptureMouse();
            }
            _at = at;
            if (Reached(_dragged) is { } reached)
            {
                bool after = InternalChildren.IndexOf(reached) > InternalChildren.IndexOf(_dragged);
                var were = InternalChildren.Cast<TaskButton>().Where(b => b != _dragged).ToDictionary(b => b, b => (Slot: BoxOf(b).TopLeft, Off: DragShift.Offset(b)));
                _move(_dragged.Group, reached.Group, after);
                UpdateLayout();
                foreach (var other in InternalChildren.Cast<TaskButton>())
                    if (were.TryGetValue(other, out var was) && was.Slot - BoxOf(other).TopLeft is { Length: > 0.5 } moved) DragShift.MakeRoom(other, moved + was.Off);
            }
            Follow(RenderSize);
        }

        /// <summary>The furthest button the dragged one has passed in its row, or the one under the pointer in another.</summary>
        private TaskButton? Reached(TaskButton dragged)
        {
            var buttons = InternalChildren.Cast<TaskButton>().ToList();
            var own = BoxOf(dragged);
            // Beside the bar is still on it, as beside a row of tabs is.
            var at = new Point(Math.Max(0, Math.Min(RenderSize.Width - 1, _at.X)), Math.Max(0, Math.Min(RenderSize.Height - 1, _at.Y)));
            bool SameRow(Rect box) => _shape.Upright ? Math.Abs(own.X - box.X) < 0.5 : Math.Abs(own.Y - box.Y) < 0.5;
            if (_shape.Upright ? at.X < own.Left || at.X >= own.Right : at.Y < own.Top || at.Y >= own.Bottom)
                return buttons.FirstOrDefault(b => BoxOf(b) is var box && !SameRow(box) && box.Contains(at));

            var drawn = _at - _grab;
            double start = _shape.Upright ? drawn.Y : drawn.X, length = _shape.Upright ? own.Height : own.Width;
            int from = buttons.IndexOf(dragged);
            return buttons.Skip(from + 1).LastOrDefault(b => SameRow(BoxOf(b)) && DragShift.Past(start, length, b, after: true, _shape.Upright))
                ?? buttons.Take(from).FirstOrDefault(b => SameRow(BoxOf(b)) && DragShift.Past(start, length, b, after: false, _shape.Upright));
        }

        /// <summary>Draws the dragged button under the pointer, as far as the strip goes.</summary>
        private void Follow(Size room)
        {
            if (_dragged == null) return;
            var slot = BoxOf(_dragged);
            var to = _at - _grab;
            DragShift.Hold(_dragged, new Vector(
                Math.Max(0, Math.Min(room.Width - slot.Width, to.X)) - slot.X,
                Math.Max(0, Math.Min(room.Height - slot.Height, to.Y)) - slot.Y));
        }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonUp(e);
            if (_dragged != null) e.Handled = true;
            EndDrag();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (e.OriginalSource == this) EndDrag();
        }

        internal void EndDrag()
        {
            _pressed = null;
            if (_dragged is not { } button) return;
            _dragged = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
            DragShift.Settle(button, () =>
            {
                if (button == _dragged) return;   // taken up again on its way
                TaskButton.SetIsLifted(button, false);
                button.ClearValue(ZIndexProperty);
            });
        }

        private static Rect BoxOf(UIElement button) => LayoutInformation.GetLayoutSlot((FrameworkElement)button);

        private void OpenCard(TaskButton button)
        {
            _previews?.Dismiss();
            BarCard.Open(button, _shape, opened => TaskCard.Build(opened, button.Group, button.Icon, () => Start(button), () => NotOpened(button)));
        }

        /// <summary>The first of a program's buttons shows that the program is starting.</summary>
        internal void ShowStarts()
        {
            var shown = new HashSet<string>();
            foreach (var button in InternalChildren.Cast<TaskButton>())
            {
                string key = TaskGroups.KeyOf(button.Group.App);
                StartSign.SetIsOn(button, Starts.Now.Has(key) && shown.Add(key));
            }
        }

        private void NotOpened(TaskButton button)
        {
            if (!Children.Contains(button) || PresentationSource.FromVisual(button) == null) return;
            var app = button.Group.App;
            BarCard.Open(button, _shape, _ => TaskCard.NotOpened(app.Name, button.Group.Windows.Count > 0 ? null : Unpin(app)));
        }

        private static CardTile Unpin(TaskApp app)
            => BarConnections.Unpin("Str_Taskbar_Unpin", () => App.SetSetting(TaskPins.Setting, TaskPins.Toggle(App.GetSetting(TaskPins.Setting), app)));

        /// <summary>Opens what is pinned here. When it can't open, a card on its button says so.</summary>
        private void Start(TaskButton button, bool again = false)
        {
            var app = button.Group.App;
            if (BarConnections.NumberIn(app.Id) is not { } number) { TaskCard.Start(app, () => NotOpened(button), again); return; }
            if (PresentationSource.FromVisual(button) is not HwndSource bar || BarConnections.Open(App.GetSetting, App.SetSetting, number, bar.Handle) is not { } why) return;
            BarCard.Open(button, _shape, opened => BarConnections.Refused(app.Name, why, () => { opened.HandOn(); BarMenu.Start("--new-window --connections"); }, Unpin(app)));
        }

        internal void KeepPreviewsAway() => _previews?.KeepAway();
        internal void ClosePreviews() => _previews?.Dismiss();

        /// <summary>The bar has closed.</summary>
        internal void Leave()
        {
            _previews?.Leave();
            _previews = null;
        }

        private TaskPreviews Previews() => _previews ??= new TaskPreviews(Window.GetWindow(this)!, _icons);

        private void AskForIcon(TaskButton button)
        {
            double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            var group = button.Group;
            // KillerShell's windows each have their own tab's icon, and one tab can't stand for several windows.
            bool program = group.Windows.Count == 0 || group.Windows.Count > 1 && string.Equals(group.App.Path, OwnProgram, StringComparison.OrdinalIgnoreCase);
            _icons.Ask(program ? IntPtr.Zero : group.Windows[0].Handle, group.App, (int)Math.Round(_shape.IconSize * scale),
                found => Dispatcher.BeginInvoke(new Action(() => button.Icon = found)));
        }

        private static readonly string OwnProgram = typeof(App).Assembly.Location;

        /// <summary>For a window that may have changed its icon. Some programs rename theirs many times a second, so
        /// after one question the next ones wait and are asked together.</summary>
        private void AskForIconAgain(TaskButton button)
        {
            if (_iconRest.IsEnabled) { _iconWaits.Add(button); return; }
            AskForIcon(button);
            _iconRest.Start();
        }

        private readonly HashSet<TaskButton> _iconWaits = [];
        private readonly DispatcherTimer _iconRest = new() { Interval = TimeSpan.FromMilliseconds(300) };

        private bool[] IconsAlone() => [.. InternalChildren.Cast<TaskButton>().Select(button => !_shape.Names || button.Group.Windows.Count == 0)];

        private double Along(Size room) => _shape.Upright ? room.Height : room.Width;

        private Rect RectOf((int Row, double Start, double Length) place, Size room) => _shape.Upright
            ? new Rect(place.Row * room.Width / _rows, place.Start, room.Width / _rows, place.Length)
            : new Rect(place.Start, place.Row * room.Height / _rows, place.Length, room.Height / _rows);

        protected override Size MeasureOverride(Size available)
        {
            var places = BarRows.Places(IconsAlone(), Along(available), _shape, _rows);
            for (int i = 0; i < places.Count; i++) InternalChildren[i].Measure(RectOf(places[i], available).Size);
            double longest = places.Count == 0 ? 0 : places.Max(p => p.Start + p.Length);
            return _shape.Upright ? new Size(0, longest) : new Size(longest, 0);
        }

        protected override Size ArrangeOverride(Size final)
        {
            bool[] alone = IconsAlone();
            var places = BarRows.Places(alone, Along(final), _shape, _rows);
            for (int i = 0; i < places.Count; i++) InternalChildren[i].Arrange(RectOf(places[i], final));
            Follow(final);   // the dragged button may have another place now, as when a window opens
            int needed = BarRows.Needed(alone, _room, _shape, _rows);
            if (needed != _rows) Dispatcher.BeginInvoke(new Action(() => NeedsRows?.Invoke(needed)));
            return final;
        }
    }

    /// <summary>One button: an icon, a title, and how many windows are behind it when there is more than one.</summary>
    internal sealed class TaskButton : Button
    {
        private readonly Image _icon = new() { VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _title = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly Border _titleClip = new() { ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        private readonly TextBlock _count = new() { FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        // The count on an upright bar, which has no room beside the icon.
        private readonly CutFace _badge = new()
        {
            Padding = new Thickness(3, 0, 3, 0), Margin = new Thickness(0, 0, -5, -4), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Child = new TextBlock { FontSize = 10, FontWeight = FontWeights.SemiBold },
        };
        private BarShape _shape = null!;

        // What tells an open program from a pinned one when neither has a name. The quiet paper alone is too faint for weak eyes.
        private readonly CutFace _open = new()
        {
            Height = 3, Width = 12, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -2), Visibility = Visibility.Collapsed,
        };

        internal TaskButton()
        {
            RenderOptions.SetBitmapScalingMode(_icon, BitmapScalingMode.HighQuality);
            var row = new DockPanel();
            DockPanel.SetDock(_icon, Dock.Left);
            DockPanel.SetDock(_count, Dock.Right);
            _count.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(_icon);
            row.Children.Add(_count);
            // A name too long for its button scrolls to its end while the pointer is on the button, as a tab's
            // title does (Controls/TabTitleScroll.cs).
            _title.TextTrimming = TextTrimming.None;
            _title.Margin = new Thickness(0);
            _titleClip.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _title } };
            Controls.TabTitleScroll.SetHoverSource(_titleClip, this);
            row.Children.Add(_titleClip);
            _badge.SetResourceReference(Border.BackgroundProperty, "FooterBackgroundBrush");
            _badge.SetResourceReference(Border.CornerRadiusProperty, "SmallCornerRadius");
            ((TextBlock)_badge.Child).SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");   // on the bar's color, whatever the button has
            var layers = new Grid();
            layers.Children.Add(row);
            layers.Children.Add(_badge);
            _open.SetResourceReference(Border.BackgroundProperty, "PrimaryBrush");
            layers.Children.Add(_open);
            Content = layers;
            SetResourceReference(StyleProperty, "BarButton");
        }

        /// <summary>Dragged along the bar, over the other buttons. The BarButton style gives it a face then (BarStyles.xaml).</summary>
        public static readonly DependencyProperty IsLiftedProperty = DependencyProperty.RegisterAttached(
            "IsLifted", typeof(bool), typeof(TaskButton), new PropertyMetadata(false));

        public static bool GetIsLifted(DependencyObject element) => (bool)element.GetValue(IsLiftedProperty);
        public static void SetIsLifted(DependencyObject element, bool value) => element.SetValue(IsLiftedProperty, value);

        /// <summary>For a button of the same style with a live picture in it, which can't go up with the button.</summary>
        public static readonly DependencyProperty StaysDownProperty = DependencyProperty.RegisterAttached(
            "StaysDown", typeof(bool), typeof(TaskButton), new PropertyMetadata(false));

        public static bool GetStaysDown(DependencyObject element) => (bool)element.GetValue(StaysDownProperty);
        public static void SetStaysDown(DependencyObject element, bool value) => element.SetValue(StaysDownProperty, value);

        internal TaskGroup Group { get; private set; } = null!;

        internal ImageSource? Icon
        {
            get => _icon.Source;
            set => _icon.Source = value;
        }

        internal void Fit(BarShape shape)
        {
            _shape = shape;
            FontSize = shape.TextSize;
            if (Group != null) Arrange();
        }

        /// <summary>Takes what it should show now. True when that needs another icon.</summary>
        internal bool Take(TaskGroup group, IntPtr inFront)
        {
            var before = Group;
            Group = group;
            EscalatedMark.SetIsOn(this, group.Escalated);
            Tag = group.Flashing ? "attention" : group.Windows.Any(w => w.Handle == inFront) ? "front" : group.Windows.Count > 0 ? "open" : null;
            ShowOpenSign();
            // The program's own cut, so the others keep theirs when one closes or is dragged.
            if (before?.Key != group.Key) CutTab.SetPlace(this, group.Key.Aggregate(0, (sum, letter) => (sum * 31 + letter) & 0xFFFFFF));
            _open.CutFill = Tag is "front" or "attention" ? Brushes.Transparent : null;   // that paper says enough
            string shown = BidiText.Isolate(group.Title) ?? "", count = group.Windows.Count > 1 ? group.Windows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
            if (_title.Text != shown || _count.Text != count || before == null || before.Windows.Count == 0 != (group.Windows.Count == 0))
            {
                _title.Text = shown;
                _count.Text = count;
                ToolTip = shown;
                if (group.Windows.Count == 0)
                {
                    ClearValue(ToolTipService.InitialShowDelayProperty);
                    ClearValue(ToolTipService.BetweenShowDelayProperty);
                }
                else
                {
                    // Behind the preview, which is up by then if there is one (TaskPreviews.Rest) and turns the name down.
                    ToolTipService.SetInitialShowDelay(this, 700);
                    ToolTipService.SetBetweenShowDelay(this, 0);
                }
                AutomationProperties.SetName(this, count.Length > 0 ? group.Title + " (" + count + ")" : group.Title);
                Arrange();
            }
            // A pinned connection has the icon of the program that opens it, which can be another one since.
            return before == null || before.App.Id != group.App.Id || group.Windows.Count == 0 && before.App.Path != group.App.Path || before.Windows.Count > 1 != group.Windows.Count > 1
                || before.Windows.FirstOrDefault()?.Handle != group.Windows.FirstOrDefault()?.Handle;
        }

        /// <summary>Its name isn't on it, and no preview says what it is.</summary>
        internal bool NeedsItsName(bool previewIsUp) => !previewIsUp && _titleClip.Visibility != Visibility.Visible;

        internal void ShowOpenSign() => OpenSign.SetLook(this, Tag is "front" || BarCard.IsAt(this) ? OpenSign.On : null);

        private void Arrange()
        {
            bool iconAlone = _shape.Upright || !_shape.Names || Group.Windows.Count == 0;
            _open.Visibility = !_shape.Names && Group.Windows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _icon.Width = _icon.Height = _shape.IconSize;
            _titleClip.Visibility = iconAlone ? Visibility.Collapsed : Visibility.Visible;
            bool counted = _count.Text.Length > 0;
            _count.Visibility = counted && !iconAlone ? Visibility.Visible : Visibility.Collapsed;
            _badge.Visibility = counted && iconAlone ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)_badge.Child).Text = _count.Text;
            if (!_shape.Upright && iconAlone)
            {
                Padding = new Thickness(0);
                HorizontalContentAlignment = HorizontalAlignment.Center;
            }
            else
            {
                ClearValue(PaddingProperty);
                ClearValue(HorizontalContentAlignmentProperty);
            }
        }
    }
}
