using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerFamily.Controls;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>What a click on a button of the taskbar does.</summary>
    internal enum TaskPress { Nothing, Window, Previews, Start, Another, Close }

    /// <summary>The card a right-click on a window's button opens, and starting the program behind a button.</summary>
    internal static class TaskCard
    {
        /// <param name="connect">Opens the connection that is pinned here.</param>
        /// <param name="failed">Says that the program couldn't be started.</param>
        internal static ContextMenu Build(BarCard opened, TaskGroup group, ImageSource? icon, Action connect, Action? failed = null)
        {
            var card = CardBuilder.Menu(Controls.CardMenus.TileWidth);
            var picture = new Controls.PixelImage { Source = icon, Width = 24, Height = 24 };
            card.Items.Add(CardBuilder.Header(group.Title, group.Windows.Count == 1 && group.App.Known && group.App.Name != group.Title ? group.App.Name : null,
                icon == null ? null : picture));

            CardTile Tile(int glyph, string key, bool enabled, Action run)
                => new(char.ConvertFromUtf32(glyph), Shell.MainWindow.LocStatic(key), null, run) { Enabled = enabled };
            var open = Tile(0xE78B, group.Windows.Count == 0 ? "Str_Btn_Open" : "Str_Sys_NewWindow", group.App.Known,
                () => { opened.HandOn(); if (group.Windows.Count == 0 || !StartAnother(group.App)) Start(group.App, failed, again: true); });
            // Only a pin has a button without a window.
            bool pinned = group.Windows.Count == 0 || TaskPins.Load(App.GetSetting(TaskPins.Setting)).Any(pin => pin.Id == group.App.Id);
            var pin = Tile(pinned ? 0xE77A : 0xE718, pinned ? "Str_Taskbar_Unpin" : "Str_Taskbar_Pin", group.App.Known,
                () => App.SetSetting(TaskPins.Setting, TaskPins.Toggle(App.GetSetting(TaskPins.Setting), group.App)));

            CardTile[] tiles;
            if (BarConnections.NumberIn(group.App.Id) != null)
                tiles = [Tile(0xE71B, "Str_Pc_Connect", true, () => opened.Then(connect)), BarConnections.Page(() => { opened.HandOn(); BarMenu.Start("--new-window --connections"); }), pin];
            else if (group.Windows.Count == 0) tiles = [open, pin];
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
                        [Tile(0xE7C2, "Str_Sys_Move", WindowControl.CanMove(window), () => { opened.HandOn(); WindowControl.Move(window); }) with { Drawing = IconDrawing.MoveArrows }],
                        [open, pin, Tile(0xE8BB, "Str_Sys_Close", true, () => { opened.GiveBack(); WindowControl.Close(window); })],
                    ]),
                ];
            }
            card.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(card, "Taskbar", [tiles]), new Thickness(0)));
            return card;
        }

        /// <summary>Starts a program the way the Start menu does, or from its file when it isn't there.</summary>
        /// <param name="again">Asked for on purpose, so it starts even while one is on its way.</param>
        internal static void Start(TaskApp app, Action? failed = null, bool again = false)
            => Starts.Now.Begin(TaskGroups.KeyOf(app), Starts.WindowOf(app), () => Launch(app), failed, again);

        /// <summary>From the KillerShell menu, which knows some programs by another name than the bar does.</summary>
        internal static void Start(InstalledApp app, Action failed)
            => Starts.Now.Begin(TaskGroups.KeyOf(app.OnBar), Starts.WindowOf(app.OnBar), () => Launch(new TaskApp(app.Id, app.Name, app.Target)), failed, fromMenu: true);

        private static ShellOpenResult Launch(TaskApp app)
        {
            var result = ShellOpenResult.Failed;
            foreach (string way in WaysToStart(app))
                if ((result = TryStart(way)) != ShellOpenResult.Failed) break;   // No to Windows' question is an answer
            return result;
        }

        /// <summary>The card that says a program couldn't be opened, on the button that was pressed.</summary>
        internal static ContextMenu NotOpened(string name, CardTile? unpin)
            => BarConnections.Because(name, "Str_Taskbar_StartFailed", unpin == null ? [] : [unpin]);

        /// <param name="own">The button is KillerShell's own.</param>
        internal static TaskPress Clicked(bool own, bool shift, int windows)
            => own && shift ? TaskPress.Another : windows > 1 ? TaskPress.Previews : windows == 0 ? TaskPress.Start : TaskPress.Window;

        internal static TaskPress MiddleClicked(bool own, int windows) => own ? TaskPress.Another : windows == 1 ? TaskPress.Close : TaskPress.Nothing;

        /// <summary>One more window of KillerShell, with one tab. False for any other program.</summary>
        internal static bool StartAnother(TaskApp app)
        {
            if (AnotherWindow(app) is not { } own) return false;
            Starts.Now.Begin(TaskGroups.KeyOf(app), Starts.WindowOf(app), () => TryStart(own.File, arguments: own.Arguments), again: true);
            return true;
        }

        /// <summary>How to get one more window of KillerShell itself, or null for any other program. Its file alone brings back a
        /// hidden window (Services/TrayWake.cs).</summary>
        internal static (string File, string Arguments)? AnotherWindow(TaskApp app)
            => string.Equals(System.IO.Path.GetFileName(app.Path), System.IO.Path.GetFileName(typeof(App).Assembly.Location), StringComparison.OrdinalIgnoreCase)
                ? (app.Path, "--new-window") : null;

        /// <summary>What to start for a pin, the first one that works. Nothing for a connection's, which BarConnections opens by its
        /// number: its path is only there for the icon.</summary>
        internal static IReadOnlyList<string> WaysToStart(TaskApp app)
            => BarConnections.NumberIn(app.Id) != null ? [] : app.Path.Length > 0 ? [@"shell:AppsFolder\" + app.Id, app.Path] : [@"shell:AppsFolder\" + app.Id];

        /// <summary>Opens a file in the program Windows has for it.</summary>
        internal static void OpenFile(string file, Action failed) => Starts.OpenFile(file, () => TryStart(file), failed, fromMenu: true);

        /// <summary>Windows asks before it starts one, and no is an answer.</summary>
        internal static void StartAsAdministrator(TaskApp app, string file, Action failed)
            => Starts.Now.Begin(TaskGroups.KeyOf(app) + " administrator", Starts.WindowOf(app), () => TryStart(file, "runas"), failed, fromMenu: true);

        private static ShellOpenResult TryStart(string what, string verb = "", string arguments = "")
        {
            try
            {
                using var started = Process.Start(new ProcessStartInfo(what, arguments) { UseShellExecute = true, ErrorDialog = false, Verb = verb,
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) });
                return ShellOpenResult.Opened;
            }
            catch (Win32Exception error) when (error.NativeErrorCode == ShellOpen.ErrorCancelled) { return ShellOpenResult.Declined; }
            catch (Exception error) when (error is Win32Exception or System.IO.FileNotFoundException or InvalidOperationException) { return ShellOpenResult.Failed; }
        }
    }
}
