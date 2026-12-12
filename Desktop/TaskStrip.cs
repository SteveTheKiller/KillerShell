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
    /// <summary>One bar's window buttons, all the same width. They narrow together as windows open, so
    /// every one stays on the bar.</summary>
    internal sealed class TaskStrip : Panel
    {
        private const double WidestButton = 190;

        private readonly WindowIcons _icons;
        private readonly Dictionary<IntPtr, Button> _buttons = [];
        private IntPtr _inFront;

        internal TaskStrip(WindowIcons icons)
        {
            _icons = icons;
            ClipToBounds = true;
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
            var icon = new Image { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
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
            AskForIcon(window, button);
            return button;
        }

        private void AskForIcon(IntPtr window, Button button)
        {
            double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            _icons.Ask(window, (int)Math.Round(16 * scale), found => Dispatcher.BeginInvoke(new Action(() =>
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

        private double ButtonWidth(double room)
            => InternalChildren.Count == 0 || double.IsInfinity(room) ? WidestButton : Math.Min(WidestButton, room / InternalChildren.Count);

        protected override Size MeasureOverride(Size available)
        {
            double width = ButtonWidth(available.Width);
            foreach (UIElement child in InternalChildren) child.Measure(new Size(width, available.Height));
            return new Size(width * InternalChildren.Count, 0);
        }

        protected override Size ArrangeOverride(Size final)
        {
            double width = ButtonWidth(final.Width), left = 0;
            foreach (UIElement child in InternalChildren)
            {
                child.Arrange(new Rect(left, 0, width, final.Height));
                left += width;
            }
            return final;
        }
    }
}
