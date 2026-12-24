using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Forms;
using System.Windows.Interop;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Terminal;

// What a saved connection opens: Remote Desktop in Windows' own program, and SSH in a terminal tab. Partial of MainWindow.
//
// Both go by the entry's number and read the entry again, so nothing but a saved and checked entry is ever started
// (Services/RemoteConnections.cs), also when the number comes from a command line or another window.
//
// An SSH tab is a terminal tab like any other, except that its folder is the server's. Nothing here may take a path from it
// for one on this PC, so its CurrentFolder stays empty and what the server reports about folders isn't listened to.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        /// <summary>Starts a program for a saved connection. The tests put a stand-in here.</summary>
        internal static Action<RemoteStart> StartProgram { get; set; } = start =>
        {
            // No shell in between, and System32 as the folder, so nothing beside a document is picked up.
            using var started = Process.Start(new ProcessStartInfo(start.Program, start.Arguments)
                { UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory });
        };

        /// <summary>Connects to a saved entry.</summary>
        /// <param name="wait">For a tab that comes back with its window: it connects on Enter, not by itself.</param>
        /// <returns>The key of the text that says why it couldn't, or null.</returns>
        internal string? OpenConnection(string id, bool wait = false)
        {
            if (DemoMode) return null;
            var connections = RemoteConnections.Shared;
            var entry = connections.Find(id);
            if (RemoteConnections.Trouble(entry) is { } trouble) return trouble;

            if (entry!.Kind == RemoteKind.Ssh)
            {
                CaptureTab(_active);                                                                     // Tabs.cs
                if (CreateTerminalTabIn(Pane, TerminalProfile.Ssh(entry), string.Empty, title: entry.Title, wait: wait) is { } tab)
                    ActivateTab(tab);
                return null;
            }

            string? failed = StartDesktop(connections, id, new WindowInteropHelper(this).Handle);
            if (failed == null) RememberConnection(id, ThemeManager.GetSetting, ThemeManager.SetSetting);
            return failed;
        }

        /// <summary>Starts Remote Desktop for a saved entry. The taskbar's process does it with this too (Desktop/BarConnections.cs).</summary>
        /// <param name="window">Its screen is the one that a Remote Desktop in a window has to fit on.</param>
        /// <returns>The key of the text that says why it couldn't, or null.</returns>
        internal static string? StartDesktop(RemoteConnections connections, string id, IntPtr window)
        {
            var room = Screen.FromHandle(window).WorkingArea;
            if (connections.Command(id, room.Width, room.Height) is not { } start) return "Str_Remote_Unusable";
            try { StartProgram(start); return null; }
            catch (Win32Exception) { return "Str_Remote_Failed"; }
        }

        /// <summary>Puts a connection first among the ones used last, which the KillerShell menu shows.</summary>
        internal static void RememberConnection(string id, Func<string, string?> saved, Action<string, string> save)
            => save(RemoteConnections.RecentSetting, Desktop.LauncherList.Remember(saved(RemoteConnections.RecentSetting), id));

        /// <summary>What follows "--connection" in a command line, or null when it isn't there.</summary>
        private static string? ConnectionIn(IReadOnlyList<string> args)
        {
            for (int i = 0; i < args.Count; i++)
                if (string.Equals(args[i], "--connection", StringComparison.OrdinalIgnoreCase)) return i + 1 < args.Count ? args[i + 1] : string.Empty;
            return null;
        }

        /// <summary>Opens the entry named by "--connection", which is how an SSH tab comes back with its window or moves to another
        /// one. Anything but a saved SSH entry opens nothing.</summary>
        /// <returns>Whether there is a tab for it now.</returns>
        private bool OpenConnectionTab(string id, bool wait)
        {
            var entry = RemoteConnections.Shared.Find(id);
            string? trouble = entry is { Kind: RemoteKind.Desktop } ? "Str_Remote_Gone" : OpenConnection(id, wait);
            if (trouble == null) return !DemoMode;
            if (!wait) SetTabStatusKey(_active, trouble);
            return false;
        }

        /// <summary>Connects an SSH tab to what its entry says now. When that isn't possible the tab says why and waits for Enter.</summary>
        private void ConnectServer(SearchTab tab)
        {
            if (tab.Term is not { } term || tab.LaunchProfile?.ConnectionId is not { } id) return;
            var entry = RemoteConnections.Shared.Find(id);
            string? trouble = entry is { Kind: RemoteKind.Desktop } ? "Str_Remote_Gone" : RemoteConnections.Trouble(entry);
            var start = trouble == null ? RemoteConnections.Shared.Command(id, 0, 0) : null;
            if (start == null)
            {
                term.Wait(Loc(trouble ?? "Str_Remote_Unusable") + "\r\n" + Loc("Str_Term_Again"));
                return;
            }
            tab.LaunchProfile = TerminalProfile.Ssh(entry!);
            tab.TabGlyph = tab.LaunchProfile.Glyph;
            tab.Title = entry!.Title;
            SyncTerminalBar(tab);   // TerminalBar.cs
            RememberConnection(id, ThemeManager.GetSetting, ThemeManager.SetSetting);
            term.Start("\"" + start.Program + "\" " + start.Arguments, HomeFolder);
        }

        /// <summary>The two ways an SSH tab differs from a shell of this PC: its title is the server's, and Enter connects it again.</summary>
        private void SetUpServerTab(SearchTab tab, TerminalControl term, bool wait)
        {
            term.LocalFolder = false;
            term.Again = () => ConnectServer(tab);
            term.Buffer.TitleChanged += title => Dispatcher.BeginInvoke(new Action(() =>
                tab.Title = WindowName.OfServer(title, tab.LaunchProfile!.Name, tab.LaunchProfile.ExePath)));
            if (wait) term.Wait(string.Format(Loc("Str_Remote_Enter"), tab.LaunchProfile!.Name));
            else ConnectServer(tab);
        }
    }
}
