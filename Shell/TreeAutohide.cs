using System.Windows;
using System.Windows.Controls;

namespace KillerShell.Shell
{
    // Autohide rail (RailAutohide.cs) in this window: with the setting on, a closed folder tree's icon rail leaves the
    // window, and comes back over the panes when the mouse rests at that edge. In compact mode it always stays, because
    // it stands in for the title bar (CompactMode.cs). Partial of MainWindow.
    public partial class MainWindow
    {
        internal const string RailAutohideSetting = "SidebarRailAutohide";

        private RailAutohide? _railAutohide;

        // The rail is inside the scaled part of the window, so its width is the theme's own at every app size.
        internal RailAutohide Autohide => _railAutohide ??= new RailAutohide(ScaleHost, PaneHost, () => ((GridLength)FindResource("RailColumnWidth")).Value, IconRail)
        {
            Ground = ClientFace,
        };

        /// <summary>The free part of the rail opens and closes the tree, as its chevron does. In compact mode it moves the
        /// window instead (CompactMode.cs).</summary>
        internal RailToggle FreeRail { get; private set; } = null!;
        private void InitRailToggle() => FreeRail = new RailToggle(IconRail, SidebarToggleBtn, () => RailBottom)
        {
            Off = () => Compact,
            JustOut = () => _railAutohide?.JustOut == true,
        };

        private static bool RailAutohides => Services.ThemeManager.GetSetting(RailAutohideSetting) == "1";
        private bool RailAway => _railAutohide?.Away == true;

        /// <summary>Takes a closed tree's rail off the panes when the setting is on. shown: it stays out until the mouse
        /// has left it.</summary>
        private void HideRail(bool shown)
        {
            if (_treeOpen || Compact || !RailAutohides) return;
            RailCol.Width = new GridLength(0);
            Autohide.Fold(_treeRight ? SidebarSide.Right : SidebarSide.Left, shown);
            MovePanesForRail();
        }

        /// <summary>Puts the rail back beside the panes.</summary>
        private void ShowRail()
        {
            if (!RailAway) return;
            Autohide.Release();
            RailCol.SetResourceReference(ColumnDefinition.WidthProperty, "RailColumnWidth");
            MovePanesForRail();
        }

        // Tiling.cs: the panes' gap to the window's edge, and their own edges on whole pixels at the new place.
        private void MovePanesForRail()
        {
            foreach (var pane in AllPanes) pane.QueueSnap();
            ApplyPaneMargins();
        }

        internal void ToggleRailAutohide()
        {
            Services.ThemeManager.SetSetting(RailAutohideSetting, RailAutohides ? "0" : "1");
            if (RailAutohides) HideRail(shown: true);
            else ShowRail();
        }
    }
}
