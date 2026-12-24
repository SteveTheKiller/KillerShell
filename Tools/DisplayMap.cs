using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The monitors drawn where they are. One can be dragged to another side of the rest, or sent there with the arrow keys.</summary>
    internal sealed class DisplayMap : Canvas
    {
        private const double MapHeight = 150;

        private readonly Action<string> _choose;
        private readonly Action<string, int, int> _move;
        private IReadOnlyList<DisplayScreen> _screens = [];
        private string _chosen = "";
        private Func<DisplayScreen, string> _name = screen => screen.Id;
        private double _scale, _left, _top;
        private Box? _held;
        private Point _from;

        internal DisplayMap(Action<string> choose, Action<string, int, int> move)
        {
            (_choose, _move) = (choose, move);
            Height = MapHeight;
            Margin = new Thickness(0, 4, 0, 4);
            ClipToBounds = true;
            FlowDirection = FlowDirection.LeftToRight;   // left is left in every language
            SizeChanged += (_, _) => Place();
        }

        internal void Show(IReadOnlyList<DisplayScreen> screens, string chosen, Func<DisplayScreen, string> name)
        {
            (_screens, _chosen, _name) = (screens, chosen, name);
            if (_held != null) return;
            // A box stays while its monitor does, so it keeps the keyboard.
            foreach (var gone in Children.OfType<Box>().Where(box => screens.All(screen => screen.Id != box.Id)).ToList()) Children.Remove(gone);
            foreach (var screen in screens.Where(screen => Children.OfType<Box>().All(box => box.Id != screen.Id)))
            {
                var box = new Box(screen.Id);
                Watch(box);
                Children.Add(box);
            }
            Place();
        }

        private void Place()
        {
            if (_screens.Count == 0 || ActualWidth <= 0 || _held != null) return;
            _left = _screens.Min(screen => screen.X);
            _top = _screens.Min(screen => screen.Y);
            double width = _screens.Max(screen => screen.X + screen.Mode.Width) - _left, height = _screens.Max(screen => screen.Y + screen.Mode.Height) - _top;
            // Some room is left around them, or there would be nowhere to drag one to.
            _scale = Math.Min(ActualWidth * 0.7 / width, MapHeight * 0.7 / height);
            _left -= (ActualWidth / _scale - width) / 2;
            _top -= (MapHeight / _scale - height) / 2;
            foreach (var box in Children.OfType<Box>())
            {
                var screen = _screens.First(found => found.Id == box.Id);
                SetLeft(box, (screen.X - _left) * _scale);
                SetTop(box, (screen.Y - _top) * _scale);
                box.Width = Math.Max(8, screen.Mode.Width * _scale - 2);
                box.Height = Math.Max(8, screen.Mode.Height * _scale - 2);
                box.Look(screen.Id.TrimStart('\\', '.').Replace("DISPLAY", ""), _name(screen), screen.Id == _chosen);
            }
        }

        private void Watch(Box box)
        {
            box.Pick = () => _choose(box.Id);
            box.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                box.Focus();
                _from = e.GetPosition(this);
                _from.Offset(-GetLeft(box), -GetTop(box));
                SetZIndex(box, 1);
                _held = box;
                box.CaptureMouse();
            };
            box.MouseMove += (_, e) =>
            {
                if (_held != box) return;
                var at = e.GetPosition(this);
                SetLeft(box, Math.Max(0, Math.Min(ActualWidth - box.Width, at.X - _from.X)));
                SetTop(box, Math.Max(0, Math.Min(MapHeight - box.Height, at.Y - _from.Y)));
            };
            box.MouseLeftButtonUp += (_, _) => box.ReleaseMouseCapture();
            box.LostMouseCapture += (_, _) =>
            {
                if (_held != box) return;
                _held = null;
                SetZIndex(box, 0);
                var screen = _screens.FirstOrDefault(found => found.Id == box.Id);
                double left = GetLeft(box), top = GetTop(box);
                Show(_screens, _chosen, _name);   // takes away boxes whose monitor left during the drag
                if (screen == null) return;
                if (Math.Abs(GetLeft(box) - left) + Math.Abs(GetTop(box) - top) > 6) _move(box.Id, (int)(left / _scale + _left), (int)(top / _scale + _top));
                else _choose(box.Id);
            };
            box.KeyDown += (_, e) =>
            {
                var screen = _screens.FirstOrDefault(found => found.Id == box.Id);
                var others = _screens.Where(found => found.Id != box.Id).ToList();
                if (screen == null) return;
                e.Handled = true;
                if (e.Key is Key.Space or Key.Enter) { _choose(box.Id); return; }
                (int X, int Y)? place = others.Count == 0 ? null : e.Key switch
                {
                    Key.Left => (others.Min(other => other.X) - screen.Mode.Width, screen.Y),
                    Key.Right => (others.Max(other => other.X + other.Mode.Width), screen.Y),
                    Key.Up => (screen.X, others.Min(other => other.Y) - screen.Mode.Height),
                    Key.Down => (screen.X, others.Max(other => other.Y + other.Mode.Height)),
                    _ => null,
                };
                if (place is { } to) _move(box.Id, to.X, to.Y);
                else e.Handled = false;
            };
        }

        internal sealed class Box : Border
        {
            private readonly TextBlock _number = new() { FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

            internal Box(string id)
            {
                Id = id;
                Focusable = true;
                Cursor = Cursors.SizeAll;
                BorderThickness = new Thickness(1);
                CornerRadius = new CornerRadius(ThemeManager.Radius("ControlCornerRadius", 4));
                Child = _number;
                SetResourceReference(FocusVisualStyleProperty, SystemParameters.FocusVisualStyleKey);
                AutomationProperties.SetAutomationId(this, "Monitor:" + id);
            }

            internal string Id { get; }

            internal bool Chosen { get; private set; }

            /// <summary>Makes this the monitor the page shows, as a click or Space does.</summary>
            internal Action Pick { get; set; } = () => { };

            internal void Look(string number, string name, bool chosen)
            {
                Chosen = chosen;
                _number.Text = number;
                ToolTip = name;
                AutomationProperties.SetName(this, name);
                SetResourceReference(BackgroundProperty, chosen ? "SelectionBg" : "SurfaceBrush");
                SetResourceReference(BorderBrushProperty, "PaneBorderBrush");   // the cards' edge, which 98SE has too
                _number.SetResourceReference(TextBlock.ForegroundProperty, chosen ? "SelectionFg" : "TextBrush");
            }

            protected override AutomationPeer OnCreateAutomationPeer() => new BoxPeer(this);
        }

        /// <summary>Tells a screen reader the boxes are a choice of monitors, and which one is chosen.</summary>
        private sealed class BoxPeer(Box box) : FrameworkElementAutomationPeer(box), System.Windows.Automation.Provider.ISelectionItemProvider
        {
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;
            protected override string GetClassNameCore() => nameof(DisplayMap) + "." + nameof(Box);
            public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.SelectionItem ? this : base.GetPattern(pattern);

            public bool IsSelected => box.Chosen;
            public System.Windows.Automation.Provider.IRawElementProviderSimple? SelectionContainer => null;
            public void Select() => box.Pick();
            public void AddToSelection() => throw new InvalidOperationException();
            public void RemoveFromSelection() => throw new InvalidOperationException();
        }
    }
}
