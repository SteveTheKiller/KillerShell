using System.Windows;
using System.Windows.Controls;

namespace KillerShell.Controls
{
    /// <summary>Tells the page's shadow (PaneShade) where the Settings window's open tab stands, so that one shadow runs around the
    /// two, as with the shared side tab (KillerUI's SideTabFace). It fills the tab, shows while the tab is open and draws nothing.</summary>
    internal sealed class SettingsTabShade : Grid, IOpenTab
    {
        /// <summary>Whether the tab stands level with the page's top, where it has no curve into the page's left line.</summary>
        internal static readonly DependencyProperty AtTopProperty = DependencyProperty.Register(nameof(AtTop), typeof(bool), typeof(SettingsTabShade),
            new PropertyMetadata(false));
        internal bool AtTop { get => (bool)GetValue(AtTopProperty); set => SetValue(AtTopProperty, value); }

        public SettingsTabShade()
        {
            IsHitTestVisible = false;
            PaneShade.Follow(this);
        }

        TabFace? IOpenTab.Face
        {
            get
            {
                double w = ActualWidth, h = ActualHeight, corner = TryFindResource("SideTabCornerRadius") is CornerRadius radius ? radius.TopLeft : 0;
                return w > 0 && h > 0 ? new TabFace(new Point(w, 0), new Point(w, h), new Point(0, 0), corner, corner, AtTop ? 0 : 8, 8) : null;
            }
        }
    }
}
