using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using KillerShell.Desktop;

namespace KillerShell.Controls
{
    /// <summary>The taskbar's parts in their order, to drag into another one. The arrow keys pick a part, and the
    /// buttons beside the list move the one picked, for the keyboard and a screen reader.</summary>
    public sealed class BarPartsList : ListBox
    {
        private ListBoxItem? _dragged;

        /// <summary>The user moved a part.</summary>
        internal event Action? Moved;

        internal void Fill(Func<BarPart, (string Glyph, string Name)> look)
        {
            Items.Clear();
            foreach (BarPart part in Enum.GetValues(typeof(BarPart)))
            {
                var (glyph, name) = look(part);
                var item = new ListBoxItem { Tag = part, Content = name };
                AppSettingsDialog.SetTabGlyph(item, glyph);
                AutomationProperties.SetName(item, name);
                Items.Add(item);
            }
            SelectedIndex = 0;
        }

        internal string Order
        {
            get => string.Join(",", Items.Cast<ListBoxItem>().Select(item => item.Tag));
            set
            {
                if (value == Order) return;
                var picked = SelectedItem;
                var items = Items.Cast<ListBoxItem>().OrderBy(item => Array.IndexOf(value.Split(','), item.Tag.ToString())).ToList();
                Items.Clear();
                foreach (var item in items) Items.Add(item);
                SelectedItem = picked;
            }
        }

        /// <summary>Moves the part that is picked toward the bar's end, or its start.</summary>
        internal void Move(int by) => MoveTo(SelectedIndex + by);

        private void MoveTo(int to)
        {
            if (SelectedItem is not ListBoxItem item || to < 0 || to >= Items.Count || to == SelectedIndex) return;
            bool focused = item.IsKeyboardFocusWithin;
            Items.Remove(item);
            Items.Insert(to, item);
            SelectedItem = item;
            UpdateLayout();
            if (focused) item.Focus();
            Moved?.Invoke();
        }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonDown(e);
            _dragged = ItemsControl.ContainerFromElement(this, (DependencyObject)e.OriginalSource) as ListBoxItem;
            if (_dragged == null) return;
            SelectedItem = _dragged;
            _dragged.Focus();
            CaptureMouse();
            e.Handled = true;   // the list's own drag would pick every part the pointer passes
        }

        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e);
            if (_dragged == null) return;
            e.Handled = true;
            var at = e.GetPosition(this);
            if (Items.Cast<ListBoxItem>().FirstOrDefault(item => item != _dragged && BoxOf(item).Contains(at)) is not { } over) return;
            // Past its middle, so two parts of different lengths can't keep swapping under a still pointer.
            Rect box = BoxOf(over), own = BoxOf(_dragged);
            bool after = Items.IndexOf(over) > Items.IndexOf(_dragged);
            double middle = box.X + box.Width / 2;
            if (own.Y != box.Y || (after ? at.X > middle : at.X < middle)) MoveTo(Items.IndexOf(over));
        }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonUp(e);
            ReleaseMouseCapture();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            _dragged = null;
        }

        private Rect BoxOf(ListBoxItem item) => new(item.TranslatePoint(new Point(), this), item.RenderSize);
    }
}
