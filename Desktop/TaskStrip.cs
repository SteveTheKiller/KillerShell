using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>One bar's window buttons, all the same length along the bar. They shorten together as
    /// windows open, so every one stays on the bar, and a full bar grows another row (BarRows.cs). An upright bar
    /// shows their icons alone.</summary>
    internal sealed class TaskStrip : Panel
    {
        private const double LongestButton = 190;

        private readonly WindowIcons _icons;
        private readonly Dictionary<IntPtr, Button> _buttons = [];
        private BarShape _shape = null!;
        private IntPtr _inFront;
        private int _rows = 1;

        /// <summary>The buttons need this many rows now. The bar answers by setting <see cref="Rows"/>.</summary>
        internal event Action<int>? NeedsRows;

        internal int Rows
        {
            set
            {
                _rows = value;
                InvalidateMeasure();
            }
        }

        internal TaskStrip(WindowIcons icons)
        {
            _icons = icons;
            ClipToBounds = true;
        }

        internal BarShape Shape
        {
            set
            {
                _shape = value;
                foreach (var button in _buttons.Values) Fit(button);
                RefreshIcons();
                InvalidateMeasure();
            }
        }

        internal void Show(IReadOnlyList<OpenWindow> windows, IntPtr inFront)
        {
            _inFront = inFront;
            foreach (var gone in _buttons.Keys.Except(windows.Select(w => w.Handle)).ToList())
            {
                Children.Remove(_buttons[gone]);
                _buttons.Remove(gone);
            }
            for (int i = 0; i < windows.Count; i++)
            {
                var window = windows[i];
                if (!_buttons.TryGetValue(window.Handle, out var button)) _buttons[window.Handle] = button = NewButton(window.Handle);
                int at = Children.IndexOf(button);
                if (at != i)
                {
                    if (at >= 0) Children.RemoveAt(at);
                    Children.Insert(i, button);
                }
                Update(button, window);
            }
        }

        /// <summary>The icons again, at the size a new scaling needs.</summary>
        internal void RefreshIcons()
        {
            foreach (var pair in _buttons) AskForIcon(pair.Key, pair.Value);
        }

        private Button NewButton(IntPtr window)
        {
            var icon = new Image { VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            var title = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            var row = new DockPanel();
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            row.Children.Add(title);

            var button = new Button { Content = row };
            button.SetResourceReference(StyleProperty, "BarButton");
            button.Click += (_, _) => WindowControl.Click(window, _inFront);
            button.MouseUp += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.Middle) return;
                WindowControl.Close(window);
                e.Handled = true;
            };
            Fit(button);
            AskForIcon(window, button);
            return button;
        }

        private void Fit(Button button)
        {
            var row = (DockPanel)button.Content;
            var icon = (Image)row.Children[0];
            icon.Width = icon.Height = _shape.IconSize;
            row.Children[1].Visibility = _shape.Upright ? Visibility.Collapsed : Visibility.Visible;
            button.FontSize = _shape.TextSize;
        }

        private void AskForIcon(IntPtr window, Button button)
        {
            double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            _icons.Ask(window, (int)Math.Round(_shape.IconSize * scale), found => Dispatcher.BeginInvoke(new Action(() =>
                ((Image)((DockPanel)button.Content).Children[0]).Source = found)));
        }

        private void Update(Button button, OpenWindow window)
        {
            button.Tag = window.Flashing ? "attention" : window.Handle == _inFront ? "front" : null;
            var title = (TextBlock)((DockPanel)button.Content).Children[1];
            string shown = BidiText.Isolate(window.Title) ?? "";
            if (title.Text != shown)
            {
                title.Text = shown;
                button.ToolTip = shown;
                AutomationProperties.SetName(button, window.Title);
            }
        }

        /// <summary>One button's size in the room there is. An upright bar's are square while they fit.</summary>
        private Size ButtonSize(Size room)
        {
            double along = _shape.Upright ? room.Height : room.Width, longest = _shape.Upright ? _shape.Size : LongestButton;
            double length = InternalChildren.Count == 0 || double.IsInfinity(along) ? longest : Math.Min(longest, along / PerRow);
            return _shape.Upright ? new Size(room.Width / _rows, length) : new Size(length, room.Height / _rows);
        }

        private int PerRow => BarRows.Longest(InternalChildren.Count, _rows);

        protected override Size MeasureOverride(Size available)
        {
            var each = ButtonSize(available);
            foreach (UIElement child in InternalChildren) child.Measure(each);
            return _shape.Upright ? new Size(0, each.Height * PerRow) : new Size(each.Width * PerRow, 0);
        }

        protected override Size ArrangeOverride(Size final)
        {
            var each = ButtonSize(final);
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                int row = i / PerRow, at = i % PerRow;
                InternalChildren[i].Arrange(new Rect(_shape.Upright
                    ? new Point(row * each.Width, at * each.Height)
                    : new Point(at * each.Width, row * each.Height), each));
            }
            int needed = BarRows.Needed(InternalChildren.Count, _shape.Upright ? final.Height : final.Width, _shape, _rows);
            if (needed != _rows) Dispatcher.BeginInvoke(new Action(() => NeedsRows?.Invoke(needed)));
            return final;
        }
    }
}
