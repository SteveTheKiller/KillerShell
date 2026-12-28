using System.Collections.Generic;
using System.IO;
using System.Linq;
using KillerShell.Models;

// Paths handed to us on the command line, by Explorer's "Open in KillerShell" verbs or by a
// file association (both registered in Associations.cs). Parsed in App.OnStartup, opened
// here once the window is up.
//
// Deferred to Loaded for the same reason the first-run Home navigation is: navigating a
// folder reveals it in the tree, and the tree's roots do not exist until InitFolderTree has
// run in the constructor.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        /// <summary>Bare (non-flag) command-line arguments, filled by App.OnStartup.</summary>
        internal static readonly List<string> StartupPaths = [];

        /// <summary>
        /// The bare paths on a command line. A switch that takes a value has it skipped with it, or an elevated relaunch
        /// would open its own working directory a second time as a browse tab.
        /// </summary>
        internal static IEnumerable<string> PathsIn(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.Length == 0) continue;
                if (a[0] != '-' && a[0] != '/') yield return a;
                else if (a.ToLowerInvariant() is "--shell" or "--terminal-profile" or "--cwd" or "--connection" or KillerShell.Services.FinishUpdate.FailedArgument) i++;
            }
        }

        /// <summary>
        /// Opens whatever the shell asked us to open: a folder becomes a browse tab, a file
        /// becomes an editor tab. Anything that is neither is skipped rather than reported -
        /// a stale shortcut is not worth a dialog on startup.
        /// </summary>
        private void OpenStartupPaths()
        {
            if (StartupPaths.Count == 0) return;

            // The tab the window opened with. It is still blank when nothing was restored, and
            // the first-run Home navigation in Loaded skips it because these paths are pending.
            var startTab = _active;
            bool first = true;
            bool handedToExplorer = false;
            foreach (string raw in StartupPaths)
            {
                string path;
                try { path = Path.GetFullPath(raw); } catch { continue; }

                if (!File.Exists(path) && NeedsExplorer(path, Directory.Exists))
                {
                    // A place Explorer can recover: a drive with no disc or card, a mapped drive to
                    // reconnect, a share to sign in to. Explorer has the prompt for each, which
                    // matters now that "Open folders in KillerShell" sends every folder here. Run
                    // directly, so the folder setting cannot send it straight back.
                    try { System.Diagnostics.Process.Start(KillerShell.Services.SystemTools.Explorer, "\"" + path + "\""); handedToExplorer = true; }
                    catch { }
                    continue;
                }

                if (Directory.Exists(path))
                {
                    // The first folder reuses the tab that is already open, so a single
                    // "Open in KillerShell" does not leave an empty Home tab behind it.
                    if (!first) ActivateTab(CreateTab());
                    _ = NavigateTo(path);      // Browse.cs
                    first = false;
                }
                else if (File.Exists(path))
                {
                    OpenForEditing(path);      // EditorTabs.cs
                    // A first file takes the blank tab's place, as a first folder reuses it,
                    // so opening one file does not leave an empty tab beside it.
                    if (first && !ReferenceEquals(_active, startTab) && IsBlankTab(startTab))
                        FinishCloseTab(startTab);   // Tabs.cs
                    first = false;
                }
            }

            // A window opened only for a place Explorer took over has nothing left to show.
            if (first && handedToExplorer && IsNewWindow())
            {
                StartupPaths.Clear();
                Dispatcher.BeginInvoke(new System.Action(Close));
                return;
            }

            // Nothing on the command line could be opened: land at Home rather than leave the
            // blank tab sitting on an empty pane.
            if (first && IsBlankTab(startTab)) _ = NavigateTo(HomeFolder);   // Browse.cs

            // Consumed once. A second window opened later from the rail must not re-open
            // whatever the first one was launched with.
            StartupPaths.Clear();
        }

        /// <summary>A drive root such as E:\, as a drive double-click arrives.</summary>
        internal static bool IsDriveRoot(string fullPath)
            => string.Equals(Path.GetPathRoot(fullPath), fullPath, System.StringComparison.OrdinalIgnoreCase)
               && fullPath.Length <= 3;

        /// <summary>
        /// A folder that is not there but Explorer can bring back with a prompt: a drive that is
        /// not ready, anything on a drive that is gone (a mapped drive to reconnect), or a network
        /// path (a share to sign in to). A missing folder on a drive that is there is just stale,
        /// and is skipped quietly.
        /// </summary>
        internal static bool NeedsExplorer(string fullPath, System.Func<string, bool> directoryExists)
        {
            if (directoryExists(fullPath)) return false;
            if (IsDriveRoot(fullPath) || fullPath.StartsWith(@"\\", System.StringComparison.Ordinal)) return true;
            string? root = Path.GetPathRoot(fullPath);
            return !string.IsNullOrEmpty(root) && !directoryExists(root!);
        }

        /// <summary>Started with --new-window: a window of its own, with no session behind it.</summary>
        private static bool IsNewWindow() => System.Array.Exists(System.Environment.GetCommandLineArgs(),
            a => string.Equals(a, "--new-window", System.StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// A window "Open folders in KillerShell" opened for a folder (FolderOpenerSetting.cs: a
        /// new window and a bare path). Like a handed-off console's window it is there for that one
        /// job: it never replaces the remembered session, asks to quit, hides to the tray or checks
        /// for updates (IsTaskWindow).
        /// </summary>
        internal bool IsFolderWindow { get; } = IsFolderLaunch(System.Environment.GetCommandLineArgs(), StartupPaths.Count);

        internal static bool IsFolderLaunch(string[] args, int startupPaths)
            => startupPaths > 0
               && System.Array.Exists(args, a => string.Equals(a, "--new-window", System.StringComparison.OrdinalIgnoreCase))
               && !System.Array.Exists(args, a => string.Equals(a, "--edit", System.StringComparison.OrdinalIgnoreCase));

        /// <summary>A window opened for one job, a handed-off program or a folder, not the one you live in.</summary>
        internal bool IsTaskWindow => IsConsoleWindow || IsFolderWindow;

        /// <summary>
        /// Whether this window leaves the remembered session alone: it never writes its tabs back
        /// and skips the quit prompt that offers to keep them.
        /// </summary>
        internal bool KeepsNoSessionHere => !_hasSession && !DemoMode;

        /// <summary>Asked once, before the first tab: does this window have the remembered tabs?</summary>
        private readonly bool _hasSession;

        /// <summary>Whether a start beside this window gets one tab instead of the remembered ones. An administrator's window,
        /// the demo and the window of a handed-off program are there for one job, and the one behind Settings alone is never
        /// shown.</summary>
        internal static bool CountsAsOpen(string[] args, bool demo, bool elevated, bool console)
            => !demo && !elevated && !console && PcSettingsPage(args) == null && !SettingsAlone(args);

        /// <param name="othersOpen">Another KillerShell window is open. After an update or an install the new one starts
        /// beside the one it replaces, which has saved its tabs for it.</param>
        /// <param name="take">Whether no other KillerShell has them (Services/SessionOwner.cs).</param>
        internal static bool TakesSession(string[] args, bool elevated, bool taskWindow, bool demo, bool othersOpen, System.Func<bool> take)
            => !demo && !KeepsNoSession(args, elevated, taskWindow)
                && (!othersOpen || System.Array.IndexOf(args, Services.TrayWake.NoWakeArgument) >= 0) && take();

        /// <remarks>
        /// --new-window marks a Ctrl+N window and a torn-out tab. They start without restoring the
        /// session, and both instances share one settings store, so letting them write it back
        /// meant whichever window closed last replaced the main window's tabs with its own.
        /// </remarks>
        internal static bool KeepsNoSession(string[] args, bool elevated, bool taskWindow)
            => elevated || taskWindow
               || System.Array.Exists(args, a => string.Equals(a, "--new-window", System.StringComparison.OrdinalIgnoreCase));

        /// <summary>A tab nothing has been put in yet: no folder, search, document or tool.</summary>
        private static bool IsBlankTab(SearchTab t) =>
            !t.IsBrowsing && string.IsNullOrEmpty(t.CurrentFolder) && t.PipeFiles == null
            && !t.IsTerminal && !t.IsEditor && !t.IsProcessList && !t.IsEventViewer
            && !t.IsPerformanceMonitor && !t.IsRegistryEditor && !t.IsStorageAnalyzer && !t.IsConnections
            && !t.Groups.Any(g => g.Terms.Any(x => !string.IsNullOrWhiteSpace(x.Pattern)));
    }
}
