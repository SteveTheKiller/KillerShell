using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerFamily.Controls;

namespace KillerShell.Desktop
{
    /// <summary>The card a right-click on a window's button opens, and starting the program behind a button.</summary>
    internal static class TaskCard
    {
        internal static ContextMenu Build(BarCard opened, TaskGroup group, ImageSource? icon)
        {
            var card = CardBuilder.Menu(Controls.CardMenus.TileWidth);
            var picture = new Image { Source = icon, Width = 24, Height = 24 };
            card.Items.Add(CardBuilder.Header(group.Title, group.Windows.Count == 1 && group.App.Known && group.App.Name != group.Title ? group.App.Name : null,
                icon == null ? null : picture));

            CardTile Tile(int glyph, string key, bool enabled, Action run)
                => new(char.ConvertFromUtf32(glyph), Shell.MainWindow.LocStatic(key), null, run) { Enabled = enabled };
            var open = Tile(0xE78B, group.Windows.Count == 0 ? "Str_Btn_Open" : "Str_Sys_NewWindow", group.App.Known, () => { opened.HandOn(); Start(group.App); });
            string? pins = App.GetSetting(TaskPins.Setting);
            bool pinned = System.Linq.Enumerable.Any(TaskPins.Load(pins), pin => pin.Id == group.App.Id);
            var pin = Tile(pinned ? 0xE77A : 0xE718, pinned ? "Str_Taskbar_Unpin" : "Str_Taskbar_Pin", group.App.Known,
                () => App.SetSetting(TaskPins.Setting, TaskPins.Toggle(App.GetSetting(TaskPins.Setting), group.App)));

            CardTile[] tiles;
            if (group.Windows.Count == 0) tiles = [open, pin];
            else if (group.Windows.Count > 1)
                tiles = [open, pin, Tile(0xE8BB, "Str_Taskbar_CloseAll", true, () =>
                {
                    opened.GiveBack();
                    foreach (var window in group.Windows) WindowControl.Close(window.Handle);
                })];
            else
            {
                IntPtr window = group.Windows[0].Handle;
                // One of the first three never applies. It steps out, as on a window's own card, so there are two rows of three.
                tiles =
                [
                    .. Shell.MainWindow.PackSystemMenuTiles(
                    [
                        [
                            Tile(0xE923, "Str_Sys_Restore", WindowControl.CanRestore(window), () => { opened.HandOn(); WindowControl.Restore(window); }),
                            Tile(0xE921, "Str_Sys_Minimize", WindowControl.CanMinimize(window), () => { opened.GiveBack(); WindowControl.Minimize(window); }),
                            Tile(0xE922, "Str_Sys_Maximize", WindowControl.CanMaximize(window), () => { opened.HandOn(); WindowControl.Maximize(window); }),
                        ],
                        [Tile(0xE7C2, "Str_Sys_Move", WindowControl.CanMove(window), () => { opened.HandOn(); WindowControl.Move(window); })],
                        [open, pin, Tile(0xE8BB, "Str_Sys_Close", true, () => { opened.GiveBack(); WindowControl.Close(window); })],
                    ]),
                ];
            }
            card.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(card, "Taskbar", [tiles]), new Thickness(0)));
            return card;
        }

        /// <summary>Starts a program the way the Start menu does, or from its file when it isn't there.</summary>
        internal static void Start(TaskApp app)
        {
            DeskCommands.OffTheBeat(() =>
            {
                if (!TryStart(@"shell:AppsFolder\" + app.Id) && app.Path.Length > 0) TryStart(app.Path);
            });
        }

        /// <summary>Opens a file in the program Windows has for it.</summary>
        internal static void OpenFile(string file) => DeskCommands.OffTheBeat(() => TryStart(file));

        /// <summary>Windows asks before it starts one, and no is an answer.</summary>
        internal static void StartAsAdministrator(string file) => DeskCommands.OffTheBeat(() => TryStart(file, "runas"));

        private static bool TryStart(string what, string verb = "")
        {
            try
            {
                using var started = Process.Start(new ProcessStartInfo(what) { UseShellExecute = true, ErrorDialog = false, Verb = verb,
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) });
                return true;
            }
            catch (Exception error) when (error is Win32Exception or System.IO.FileNotFoundException or InvalidOperationException) { return false; }
        }
    }
}
