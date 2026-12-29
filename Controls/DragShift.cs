using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KillerShell.Controls
{
    /// <summary>
    /// How a part that is dragged along its row moves, and how the others make room: a pane's tabs (Shell/Tabs.cs) and
    /// the taskbar's buttons (Desktop/TaskStrip.cs). The dragged part is drawn where the pointer holds it. One it passes
    /// slides into the place that came free, and the dragged one slides into its own when it is let go. With motion off,
    /// or fades alone, the last two are there at once.
    /// </summary>
    internal static class DragShift
    {
        private static bool Slides => Anim.Enabled && Anim.Travel > 0;

        /// <summary>True once the dragged part's leading edge is past the middle of this neighbor's place. An edge against
        /// a middle, so two parts can't keep swapping under a still pointer, whatever their lengths.</summary>
        internal static bool Past(double start, double length, FrameworkElement neighbor, bool after, bool upright = false)
        {
            var slot = LayoutInformation.GetLayoutSlot(neighbor);
            double middle = upright ? slot.Y + slot.Height / 2 : slot.X + slot.Width / 2;
            return after ? start + length > middle : start < middle;
        }

        /// <summary>How far from its place the part is drawn now, part-way through a slide included.</summary>
        internal static Vector Offset(FrameworkElement part)
            => part.RenderTransform is TranslateTransform move ? new Vector(move.X, move.Y) : new Vector();

        /// <summary>Draws the part this far from its place, and keeps it there.</summary>
        internal static void Hold(FrameworkElement part, Vector off)
        {
            // One that slides gets a transform of its own, so the end of that slide can't move it.
            if (part.RenderTransform is not TranslateTransform { HasAnimatedProperties: false, IsFrozen: false } move)
                part.RenderTransform = move = new TranslateTransform();
            move.X = off.X;
            move.Y = off.Y;
        }

        /// <summary>The part has its new place and is still drawn this far from it. It slides there.</summary>
        internal static void MakeRoom(FrameworkElement part, Vector from) => Slide(part, from, Anim.RoomMs, null);

        /// <summary>The dragged part slides from the pointer into its place. <paramref name="landed"/> is called once it is
        /// there, also when it was taken up again on its way.</summary>
        internal static void Settle(FrameworkElement part, Action landed) => Slide(part, Offset(part), Anim.SettleMs, landed);

        private static void Slide(FrameworkElement part, Vector from, double ms, Action? landed)
        {
            if (!Slides || Math.Abs(from.X) < 0.5 && Math.Abs(from.Y) < 0.5)
            {
                part.RenderTransform = null;
                landed?.Invoke();
                return;
            }
            var move = new TranslateTransform(from.X, from.Y);
            part.RenderTransform = move;
            DoubleAnimation Home(double start) => new(start, 0, Anim.Length(ms)) { EasingFunction = Anim.SlideEase };
            var along = Home(from.X);
            along.Completed += (_, _) =>
            {
                Anim.EndSlide(part, move);
                landed?.Invoke();
            };
            move.BeginAnimation(TranslateTransform.XProperty, along);
            move.BeginAnimation(TranslateTransform.YProperty, Home(from.Y));
        }
    }
}
