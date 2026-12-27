using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerShell.Controls
{
    /// <summary>The shadow of the Settings window's open tab: above the tab, below it and to its left, the one its page casts
    /// (PaneShade). It has the values of the shared side tab (KillerUI's SideTabFace). The clip keeps it off the page, which the
    /// tab is one sheet with. 98SE has no soft shadows, so it shows nothing there.</summary>
    internal sealed class SettingsTabShade : Grid
    {
        // Further out than the shadow reaches.
        private const double Beyond = 24;

        private readonly PaneShade _caster = new();

        /// <summary>Whether the tab stands level with the page's top. Its shadow then fades out over the page's corner as the page's
        /// own fades in, and the two make one even edge above both.</summary>
        internal static readonly DependencyProperty AtTopProperty = DependencyProperty.Register(nameof(AtTop), typeof(bool), typeof(SettingsTabShade),
            new PropertyMetadata(false, (shade, _) => ((SettingsTabShade)shade).Fit()));
        internal bool AtTop { get => (bool)GetValue(AtTopProperty); set => SetValue(AtTopProperty, value); }

        public SettingsTabShade()
        {
            IsHitTestVisible = false;
            _caster.SetResourceReference(PaneShade.CornersProperty, "SideTabCornerRadius");
            Children.Add(_caster);
            SizeChanged += (_, _) => Fit();
            Fit();
        }

        private void Fit()
        {
            _caster.Margin = new Thickness(0, 0, AtTop ? 1 : -Beyond, 0);
            double width = Math.Max(0, ActualWidth - 1);
            var beside = new RectangleGeometry(new Rect(-Beyond, -Beyond, width + Beyond, ActualHeight + 2 * Beyond));
            Clip = !AtTop ? beside : new GeometryGroup
            {
                FillRule = FillRule.Nonzero,
                Children = { beside, new RectangleGeometry(new Rect(-Beyond, -Beyond, width + 2 * Beyond, Beyond)) },
            };
        }
    }
}
