using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Opens a card beside the bar, over one of its buttons. A card is the one thing here that takes the focus.
    /// Arrows and Escape need it, and it is how Windows tells the card that a click landed somewhere else. The
    /// window that had it gets it back when the card closes, unless a tile hands it on.
    /// </summary>
    internal sealed class BarCard
    {
        private const double Inset = 8;
        private static BarCard? _open;

        private readonly IntPtr _before;
        private bool _handedOn;

        private BarCard(IntPtr before) => _before = before;

        /// <summary>For a tile whose program or window takes the focus next. Only something started from the window
        /// in front is allowed to.</summary>
        internal void HandOn() => _handedOn = true;

        /// <summary>For a tile that closes or minimizes a window. Windows only picks the next window to bring
        /// forward when the one going away is in front.</summary>
        internal void GiveBack()
        {
            _handedOn = true;
            DesktopNative.SetForegroundWindow(_before);
        }

        /// <summary>For a tile that may have to open another card, which waits until this one is gone.</summary>
        internal void Then(Action next)
        {
            _handedOn = true;
            _next = next;
        }

        internal void RunNext()
        {
            var next = _next;
            _next = null;
            _first = _before;
            try { next?.Invoke(); }
            finally { _first = IntPtr.Zero; }
        }

        private Action? _next;
        private static IntPtr _first;   // had the focus before the card that opens another one, which gives it back there

        /// <param name="build">Makes the card. It is given this, for its tiles.</param>
        /// <param name="atEnd">For a button at the far end of the bar: the card ends where the button does.</param>
        /// <param name="along">For a card about the whole bar: how far along it the card starts.</param>
        internal static void Open(FrameworkElement button, BarShape shape, Func<BarCard, ContextMenu> build, bool atEnd = false, double along = 0)
        {
            if (_open != null) return;
            IntPtr bar = ((HwndSource)PresentationSource.FromVisual(button)).Handle;
            var opened = _open = new BarCard(_first != IntPtr.Zero ? _first : DesktopNative.GetForegroundWindow()) { _button = button };
            ShowSign(button);
            var card = build(opened);
            card.PlacementTarget = button;
            Place(card, button, shape, atEnd, along);
            card.Closed += (_, _) =>
            {
                _open = null;
                ShowSign(button);
                button.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>   // after the tile has run
                {
                    if (!opened._handedOn && DesktopNative.GetForegroundWindow() == bar) DesktopNative.SetForegroundWindow(opened._before);
                    opened.RunNext();
                }));
            };
            DesktopNative.SetForegroundWindow(bar);
            card.IsOpen = true;
        }

        private FrameworkElement? _button;

        /// <summary>Its card is open.</summary>
        internal static bool IsAt(FrameworkElement button) => _open?._button == button;

        // The clock's face has colors of its own, which the selection's color could hide.
        private static void ShowSign(FrameworkElement button)
        {
            if (button is TaskButton task) task.ShowOpenSign();
            else if (button is Button) OpenSign.SetLook(button, !IsAt(button) ? null : button is BarClock ? OpenSign.Held : OpenSign.On);
        }

        /// <summary>Runs something when a button is right-clicked, or the menu key or Shift+F10 is pressed on it.</summary>
        internal static void OnRightClick(Button button, Action open) => OnRightClick(button, _ => open());

        /// <param name="open">Is told where on <paramref name="button"/> the pointer was, or null for a key.</param>
        internal static void OnRightClick(FrameworkElement button, Action<Point?> open)
        {
            button.MouseUp += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.Right) return;
                open(e.GetPosition(button));
                e.Handled = true;
            };
            button.KeyDown += (_, e) =>
            {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key != Key.Apps && (key != Key.F10 || Keyboard.Modifiers != ModifierKeys.Shift)) return;
                open(null);
                e.Handled = true;
            };
        }

        /// <summary>Eight pixels off the bar, starting where the button does. Windows keeps the whole popup on the
        /// screen, its empty shadow margin included, so beside the bar's first button that margin shrinks to the
        /// same eight pixels.</summary>
        private static void Place(ContextMenu card, FrameworkElement button, BarShape shape, bool atEnd, double along)
        {
            // From the bar's own start, whichever way it reads. A window mirrors what is in it and not itself.
            var bar = (FrameworkElement)Window.GetWindow(button)!.Content;
            var start = button.TranslatePoint(new Point(), bar);
            var (before, after) = ((BarWindow)Window.GetWindow(button)!).RoomAround;   // a dock's ends aren't the screen's
            card.ApplyTemplate();
            var halo = new Thickness();
            if (card.Template?.FindName("MenuRoot", card) is FrameworkElement root)
            {
                halo = root.Margin;
                if (atEnd && shape.Upright) halo.Bottom = Math.Min(halo.Bottom, Math.Max(Inset, after + bar.ActualHeight - start.Y - button.ActualHeight));
                else if (atEnd) halo.Right = Math.Min(halo.Right, Math.Max(Inset, after + bar.ActualWidth - start.X - button.ActualWidth));
                else if (shape.Upright) halo.Top = Math.Min(halo.Top, Math.Max(Inset, before + start.Y + along));
                else halo.Left = Math.Min(halo.Left, Math.Max(Inset, before + start.X + along));
                root.Margin = halo;
            }
            card.HorizontalOffset = card.VerticalOffset = 0;   // the style's own are for a menu at the mouse
            card.Placement = PlacementMode.Custom;
            card.CustomPopupPlacementCallback = (popup, target, _) =>
            {
                double scale = target.Width / button.ActualWidth;   // both sizes arrive in screen pixels
                bool mirrored = button.FlowDirection == FlowDirection.RightToLeft;
                double haloLeft = mirrored ? halo.Right : halo.Left, haloRight = mirrored ? halo.Left : halo.Right;
                double left = mirrored ? bar.ActualWidth - start.X - button.ActualWidth : start.X;
                double right = bar.ActualWidth - left - button.ActualWidth, below = bar.ActualHeight - start.Y - button.ActualHeight;
                // Where the popup's corner goes, measured from the button's own top left corner.
                double x = shape.Edge == BarEdge.Left ? target.Width + (right + Inset - haloLeft) * scale
                         : shape.Edge == BarEdge.Right ? (haloRight - left - Inset) * scale - popup.Width
                         : mirrored != atEnd ? target.Width + haloRight * scale - popup.Width : -haloLeft * scale;
                double y = shape.Edge == BarEdge.Top ? target.Height + (below + Inset - halo.Top) * scale
                         : shape.Edge == BarEdge.Bottom ? (halo.Bottom - start.Y - Inset) * scale - popup.Height
                         : atEnd ? target.Height + halo.Bottom * scale - popup.Height : -halo.Top * scale;
                if (shape.Upright) y += along * scale;
                else x += (mirrored ? -along : along) * scale;
                // WPF measures a mirrored button's offset from its top right corner (FlyoutPlacement.ScreenX).
                return [new CustomPopupPlacement(new Point(mirrored ? x - target.Width : x, y), PopupPrimaryAxis.None)];
            };
        }
    }
}
