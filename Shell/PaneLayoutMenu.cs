using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        private const string DetailsBottomIcon = "M0,0 H14 V14 H0 Z M0,10 H14";
        private const string DetailsRightIcon = "M0,0 H14 V14 H0 Z M10,0 V14";
        private const string DetailsOffIcon = "M0,0 H14 V14 H0 Z M2,2 L12,12";

        private void PopulateDetailsPaneMenu(FilePane pane)
        {
            // A small strip card, rebuilt on each opening so the layout in use is the lit tile.
            var menu = Controls.CardMenus.Prepare(pane.DetailsPaneBtn.ContextMenu);
            Controls.CardMenus.WatchKeyboardStart(menu);
            menu.Items.Add(Controls.CardMenus.Tiles(menu, new[]
            {
                Controls.CardMenus.Tile("detailsbottom", 0xE74B, "Str_Layout_DetailsBottom", null, null,
                    () => SetDetailsPanePosition(pane, 1), on: pane.DetailsPaneOpen && !pane.DetailsPaneOnRight) with { Icon = "pane-bottom" },
                Controls.CardMenus.Tile("detailsright", 0xE72A, "Str_Layout_DetailsRight", null, null,
                    () => SetDetailsPanePosition(pane, 2), on: pane.DetailsPaneOpen && pane.DetailsPaneOnRight) with { Icon = "pane-right" },
                Controls.CardMenus.Tile("detailsoff", 0xE711, "Str_Layout_DetailsOff", null, null,
                    () => SetDetailsPanePosition(pane, 0), on: !pane.DetailsPaneOpen) with { Icon = "pane-none" },
            }));
        }

        private static void UpdateDetailsPaneButton(FilePane pane)
        {
            pane.DetailsPaneGlyph.Data = Geometry.Parse(!pane.DetailsPaneOpen ? DetailsOffIcon
                : pane.DetailsPaneOnRight ? DetailsRightIcon : DetailsBottomIcon);
            KillerFamily.Controls.CutIcon.SetNamed(pane.DetailsPaneBtn, !pane.DetailsPaneOpen ? "pane-none" : pane.DetailsPaneOnRight ? "pane-right" : "pane-bottom");
            pane.DetailsPaneBtn.SetResourceReference(FrameworkElement.ToolTipProperty,
                !pane.DetailsPaneOpen ? "Str_TT_DetailsBottom" : pane.DetailsPaneOnRight ? "Str_TT_DetailsOff" : "Str_TT_DetailsRight");
        }    }
}
