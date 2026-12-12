using System.Collections.Generic;
using KillerFamily.Controls;

// The title bar card's app tiles and the Run prompt behind one of them. Partial of MainWindow.
//
// The kit's window card (SystemMenu.cs) leaves three spots for the app: one after Move and Size, two before Close.
// They hold Run (Windows' Win+R box, Controls/RunDialog.xaml), New window (Ctrl+N) and App Settings (Ctrl+,), and
// Compact mode (CompactMode.cs) follows them.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        partial void AddSystemMenuTiles(List<List<CardTile>> groups)
        {
            groups[1].Add(new CardTile(char.ConvertFromUtf32(0xE7AC), Loc("Str_Run_Tile"), null, ShowRunDialog) { Id = "run" });
            groups[2].InsertRange(0,
            [
                new CardTile(char.ConvertFromUtf32(0xE78B), Loc("Str_Sys_NewWindow"), "Ctrl+N", OpenNewWindow) { Id = "newwindow" },
                new CardTile(char.ConvertFromUtf32(0xE713), Loc("Str_Sys_Settings"), "Ctrl+,", ShowAppSettings) { Id = "settings" },
                new CardTile(char.ConvertFromUtf32(0xE740), Sentence(Loc("Str_Ks_Compact")), "Shift+F11", ToggleCompactMode) { Id = "compact", Checked = Compact },
            ]);
        }

        /// <summary>
        /// The Run prompt, starting programs in the focused pane's folder when it is browsing one, so "cmd" or
        /// "code ." lands where you are, the way a shell tab does.
        /// </summary>
        internal void ShowRunDialog()
        {
            var dialog = new RunDialog(TargetFolder()) { Owner = this };
            dialog.ShowDialog();
        }
    }
}
