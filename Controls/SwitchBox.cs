using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerShell.Controls
{
    /// <summary>
    /// A check box for something Windows has the last word on. A click, the space bar or a screen reader asks for the
    /// change, and the box stays as it is until whoever was asked sets it.
    /// </summary>
    internal sealed class SwitchBox : CheckBox
    {
        internal static readonly RoutedEvent AskedEvent = EventManager.RegisterRoutedEvent("Asked", RoutingStrategy.Direct, typeof(RoutedEventHandler), typeof(SwitchBox));

        /// <summary>The color of the words on a selected row, for a box that stands on one. The row can have the accent's color, which
        /// the box and its tick have too, so they take this one there and the box's see-through well goes. A box that the theme fills
        /// keeps its own colors, and so does one whose words have the accent's.</summary>
        internal static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(SwitchBox),
            new PropertyMetadata(null, (box, _) => ((SwitchBox)box).TakeInk()));

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            TakeInk();
        }

        private void TakeInk()
        {
            const string Well = "RadioWellBrush";
            Resources.Remove(Well);   // or the theme's own isn't found
            var ink = (Brush?)GetValue(InkProperty);
            if (TryFindResource(Well) is SolidColorBrush { Color.A: 255 } || ReferenceEquals(ink, TryFindResource("PrimaryBrush"))) ink = null;
            if (ink != null) Resources[Well] = Brushes.Transparent;
            Paint("ring", Border.BorderBrushProperty);
            Paint("dot", TextBlock.ForegroundProperty);

            void Paint(string part, DependencyProperty color)
            {
                if (GetTemplateChild(part) is not { } at) return;
                if (ink == null) at.ClearValue(color); else at.SetValue(color, ink);
            }
        }

        protected override void OnToggle() => RaiseEvent(new RoutedEventArgs(AskedEvent, this));
    }
}
