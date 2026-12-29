using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using KillerShell.Models;
using KillerShell.Terminal;

// Dragging a tab out of the window entirely, browser-style: past the edge and it lets go,
// becoming its own window. Partial of MainWindow.
//
// Each window is its own OS process (NewWindow.cs), not a second Window in this one - so a torn-
// out tab cannot literally travel across the boundary the way MoveTabToPaneAt moves one between
// panes in the SAME process (PaneDrag.cs). What crosses instead is enough startup state to
// rebuild the tab, the same --new-window / --cwd / --shell mechanism NewWindow.cs and Elevation.cs
// already use to seed a fresh process: a folder tears out exactly like Ctrl+N, a shell tab tears
// out as a FRESH shell in the same folder (the actual running process cannot follow, so this is a
// restart, not a reattachment, and MayMove asks before it ends anything), a document tab as the same file reopened, and a Processes or
// Event Viewer tab as a fresh one of its own kind. BACKLOG.md has the case for going further
// (real in-process multi-window) if that trade-off ever stops being good enough - flagged there
// rather than assumed.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        // ═══════════════════════════════════════════════════════════
        //  GESTURE
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// True once the pointer has cleared the window by a real margin, not just clipped an
        /// edge pixel - the same slack a browser gives you before a tab actually lets go rather
        /// than snapping back to a reorder.
        /// </summary>
        private bool OutsideWindow(System.Windows.Input.MouseEventArgs e)
            => IsOutside(e.GetPosition(this), new System.Windows.Size(ActualWidth, ActualHeight), WindowState == System.Windows.WindowState.Maximized);

        internal static bool IsOutside(System.Windows.Point p, System.Windows.Size window, bool maximized)
        {
            // Around a maximized window there may be nothing but a taskbar, which can be less than 40 high.
            double slack = maximized ? 8 : 40;
            return p.X < -slack || p.X > window.Width + slack
                || p.Y < -slack || p.Y > window.Height + slack;
        }

        /// <summary>A tab let go outside the window, from its strip (Tabs.cs) or its grip (LoneTabGrip.cs): another
        /// KillerShell window there takes it, and otherwise it gets a window of its own.</summary>
        private void DropOutsideWindow(SearchTab t, System.Windows.Input.MouseEventArgs e)
        {
            var other = FindOtherKillerShellWindowAt(PointToScreen(e.GetPosition(this)));   // TabHandoff.cs
            if (!MayMove(t)) return;
            LetGo(other, window => MergeTabIntoWindow(t, window), () => TearOutTab(t));   // TabHandoff.cs
        }

        /// <summary>
        /// Asks before a move to another window ends what runs in a terminal. Only an idle shell can be started again there. A
        /// window's only tab stays where it is (TearOutTab), and a program Windows handed over never leaves (BuildRelaunchArgs).
        /// </summary>
        private bool MayMove(SearchTab t)
        {
            if (t.Term == null || _tabs.Count <= 1 && !Tiled || t.LaunchProfile?.Id == TerminalProfile.HandoffId) return true;
            return MayEnd(t.Term.Running(t.LaunchProfile?.ExePath ?? string.Empty), running =>
            {
                var question = EndQuestion(running);
                question.Owner = this;
                question.ShowDialog();
                return question.Confirmed && _tabs.Contains(t);
            });
        }

        /// <param name="running">What runs, an empty text when it has no name, or null when nothing does.</param>
        internal static bool MayEnd(string? running, Func<string, bool> ask) => running == null || ask(running);

        internal static Controls.ConfirmDialog EndQuestion(string running)
        {
            var question = new Controls.ConfirmDialog(running.Length == 0 ? LocStatic("Str_Dlg_MoveMayRun") : string.Format(LocStatic("Str_Dlg_MoveRuns"), running),
                LocStatic("Str_Dlg_MoveEnds"), LocStatic("Str_Btn_EndAndMove"));
            question.DefaultToCancel();
            return question;
        }

        /// <summary>What runs in this window's terminals, for a question before all of them end.</summary>
        internal string? RunningHere() => RunningIn(AllPanes.SelectMany(pane => pane.Tabs).Where(tab => tab.Term != null)
            .Select(tab => tab.Term!.Running(tab.LaunchProfile?.ExePath ?? string.Empty)).ToList());

        /// <param name="each">For each terminal: names, an empty text for something without one, or null when it is idle.</param>
        internal static string? RunningIn(IEnumerable<string?> each)
        {
            var busy = each.OfType<string>().ToList();
            return busy.Count == 0 ? null : string.Join(", ", busy.Where(names => names.Length > 0).SelectMany(names => names.Split([", "], StringSplitOptions.None))
                .Distinct(StringComparer.OrdinalIgnoreCase));
        }

        /// <summary>Says in a question that closes KillerShell what it would end, and has Enter keep it.</summary>
        internal static void NameRunning(Controls.ConfirmDialog question, string? running)
        {
            if (running == null) return;
            string says = running.Length == 0 ? LocStatic("Str_Dlg_EndsMayRun") : string.Format(LocStatic("Str_Dlg_EndsRunning"), running);
            question.DetailText.Text = question.DetailText.Text.Length == 0 ? says : question.DetailText.Text + "\n\n" + says;
            question.DetailText.Visibility = System.Windows.Visibility.Visible;
            question.DefaultToCancel();
        }

        /// <param name="hand">Offers the tab to a window. False when that one refused it or didn't answer.</param>
        /// <param name="tearOut">Gives the tab a window of its own.</param>
        internal static void LetGo(IntPtr other, Func<IntPtr, bool> hand, Action tearOut)
        {
            if (other == IntPtr.Zero || !hand(other)) tearOut();
        }

        // ═══════════════════════════════════════════════════════════
        //  TEAR OUT
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// Close <paramref name="t"/> here and reopen its content in a brand new window. Called
        /// from DropOutsideWindow once OutsideWindow says the drop let go outside the frame.
        /// </summary>
        private void TearOutTab(SearchTab t)
        {
            string? flags = BuildRelaunchArgs(t, out string cwd);
            if (flags == null) return;   // BuildRelaunchArgs already set the status (unsaved doc)

            string exe = Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
            if (string.IsNullOrEmpty(exe)) return;

            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Arguments = ProcessRelaunchArgs("--new-window " + flags),
                WorkingDirectory = Directory.Exists(cwd) ? cwd : (Path.GetDirectoryName(exe) ?? string.Empty),
            };

            try { Process.Start(psi); }
            catch (Exception ex)
            {
                SetTabStatusKey(t, "Str_Status_ElevateFailed", ex.Message);
                return;
            }

            // Only close it here once the new window is actually on its way - a launch failure
            // above returns before this, so a tab is never lost on a tear-out that did not work.
            // If it was the ONLY tab in the window, leave it: CloseTab would just spawn a fresh
            // blank tab in its place (Tabs.cs), which makes tearing out your one tab read as
            // "clone this window" rather than "move it" - not what the gesture means.
            if (_tabs.Count > 1 || Tiled) CloseTab(t, moved: true);   // Tabs.cs
        }

        /// <summary>
        /// The --processes / --eventviewer / --performance / --registry / --edit / --shell+--cwd / --cwd
        /// flags (no --new-window) that rebuild <paramref name="t"/> as a fresh tab somewhere
        /// else - a new process's command line (TearOutTab above) or a WM_COPYDATA handoff to
        /// another already-running window (TabHandoff.cs MergeTabIntoWindow), which is the same
        /// idea aimed at an existing window instead of a new one. Null means it could not proceed
        /// - an unsaved or untitled document has nothing safe to hand over - and the tab's own
        /// status line already says why; both callers just bail when they see it.
        /// </summary>
        private string? BuildRelaunchArgs(SearchTab t, out string cwd)
        {
            // CurrentFolder is meaningful on a shell tab too, not just a browse tab - it tracks
            // the live cwd (TerminalTabs.cs DirectoryChanged, "the tab title is where the shell
            // is"). Gating this on IsBrowsing was the bug (2026-08-02): IsBrowsing is
            // false for every shell tab, so a restored or torn-out shell always fell back to
            // Home regardless of where it actually was. Only Home is truly folderless -
            // Processes, Event Viewer and Performance all ignore this out-param entirely (see
            // below) - so any real CurrentFolder wins here now.
            cwd = !string.IsNullOrEmpty(t.CurrentFolder) ? t.CurrentFolder : HomeFolder;

            if (t.IsProcessList) return "--processes";
            if (t.IsEventViewer) return "--eventviewer";
            if (t.IsPerformanceMonitor) return "--performance";
            if (t.IsStorageAnalyzer) return "--storage";
            if (t.IsConnections) return "--connections";
            // Only ever arrives here from an already-elevated window - RegistryEditorTabs.cs has
            // no unelevated entry point at all, so a torn-out or restored Registry tab can only
            // ever have existed inside a process that was already admin, the same reasoning
            // --eventviewer relies on above.
            if (t.IsRegistryEditor) return "--registry";

            if (t.IsTerminal)
            {
                // A program Windows handed over (ConsoleHandoff.cs) has no command to start again
                // elsewhere, and closing its tab here would end it. It stays where it is.
                if (t.LaunchProfile?.Id == TerminalProfile.HandoffId)
                {
                    SetTabStatusKey(t, "Str_Status_TearOutHandoff");
                    return null;
                }

                // An SSH tab goes by the number of its saved entry, never by a command (RemoteTabs.cs).
                if (t.LaunchProfile?.ConnectionId is { } server) return "--connection " + server;

                // The running shell cannot follow across a process boundary - a torn-out or
                // merged terminal tab reopens as a FRESH shell in the same folder, not the same
                // session (see the file header). Carry the launch profile with the current folder.
                return "--terminal-profile " + (t.LaunchProfile ?? TerminalProfile.PowerShell()).HandoffToken()
                    + " --cwd " + QuoteToken(TrimForArg(cwd));
            }

            if (t.Editor != null)
            {
                if (t.Editor.IsUntitled || t.Editor.Dirty)
                {
                    // Nothing safe to hand over: an untitled document has no path to reopen, and
                    // unsaved text would be dropped on the floor mid-drag with no chance to ask
                    // first. Save it here, then drag it again.
                    SetTabStatusKey(t, "Str_Status_TearOutNeedsSave");
                    return null;
                }
                return "--edit " + QuoteToken(TrimForArg(t.Editor.FilePath));
            }

            return "--cwd " + QuoteToken(TrimForArg(cwd));
        }

        /// <summary>
        /// One value in the handoff grammar TokenizeArgs reads back: quoted whole, with a literal
        /// quote doubled. A WSL folder may contain quotes, which used to end the token early.
        /// Strings written before doubling existed hold no quotes, so they read back unchanged.
        /// </summary>
        internal static string QuoteToken(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

        // WM_COPYDATA/session strings use the existing transport grammar. Only the
        // process boundary needs Windows argv escaping, including trailing separators.
        internal static string ProcessRelaunchArgs(string handoff) =>
            string.Join(" ", TokenizeArgs(handoff).Select(Services.WslDistributions.QuoteArgument));

        /// <summary>
        /// Splits a "--flag value" string the way BuildRelaunchArgs writes it - quoted segments
        /// kept whole, with "" inside one standing for a literal quote (QuoteToken), everything
        /// else split on spaces. Not a general shell tokenizer (no single quotes) - the only
        /// strings this ever sees are ones this file wrote itself, carried over a WM_COPYDATA
        /// handoff or a saved session instead of real process argv (TabHandoff.cs ApplyHandoff).
        /// </summary>
        internal static List<string> TokenizeArgs(string s)
        {
            var result = new List<string>();
            int i = 0;
            while (i < s.Length)
            {
                while (i < s.Length && s[i] == ' ') i++;
                if (i >= s.Length) break;
                if (s[i] == '"')
                {
                    var token = new System.Text.StringBuilder();
                    int j = i + 1;
                    while (j < s.Length)
                    {
                        if (s[j] == '"')
                        {
                            if (j + 1 < s.Length && s[j + 1] == '"') { token.Append('"'); j += 2; continue; }
                            break;
                        }
                        token.Append(s[j++]);
                    }
                    result.Add(token.ToString());
                    i = j + 1;
                }
                else
                {
                    int j = s.IndexOf(' ', i);
                    if (j < 0) j = s.Length;
                    result.Add(s[i..j]);
                    i = j;
                }
            }
            return result;
        }

        /// <summary>
        /// Act on --processes / --eventviewer / --performance / --edit from a tear-out relaunch
        /// (or, for --eventviewer, an elevated one - Elevation.cs RelaunchElevatedEventViewer
        /// hands out the exact same flag Ctrl+F9's Processes relaunch already does for
        /// "--processes", just started with the runas verb instead of plainly; --performance
        /// never goes through an elevated relaunch, since Performance needs none). Called once
        /// the window is up, alongside ApplyStartupShell (Elevation.cs) - same reason: opening
        /// any of these needs the panes to exist first.
        /// </summary>
        internal void ApplyStartupTearOut()
        {
            var args = Environment.GetCommandLineArgs();
            bool acted = false;

            if (Array.Exists(args, a => string.Equals(a, "--processes", StringComparison.OrdinalIgnoreCase)))
            {
                OpenTaskManager();   // ProcessTabs.cs - singleton; fine even as the window's first tab
                acted = true;
            }
            else if (Array.Exists(args, a => string.Equals(a, "--eventviewer", StringComparison.OrdinalIgnoreCase)))
            {
                OpenEventViewer();   // EventViewerTabs.cs - singleton; fine even as the window's first tab
                acted = true;
            }
            else if (Array.Exists(args, a => string.Equals(a, "--performance", StringComparison.OrdinalIgnoreCase)))
            {
                OpenPerformanceMonitor();   // PerformanceTabs.cs - singleton; fine even as the window's first tab
                acted = true;
            }
            else if (Array.Exists(args, a => string.Equals(a, "--storage", StringComparison.OrdinalIgnoreCase)))
            {
                OpenStorageAnalyzer();   // StorageTabs.cs - singleton; fine even as the window's first tab
                acted = true;
            }
            else if (Array.Exists(args, a => string.Equals(a, "--connections", StringComparison.OrdinalIgnoreCase)))
            {
                OpenConnections();   // ConnectionsTabs.cs
                acted = true;
            }
            else if (PcSettingsPage(args) is { } page)
            {
                OpenPcSettings(page);   // PcSettingsTabs.cs
                acted = true;
            }
            else if (Array.Exists(args, a => string.Equals(a, "--registry", StringComparison.OrdinalIgnoreCase)))
            {
                // Only ever arrives here already elevated - same reasoning as --eventviewer just
                // above: RegistryEditorTabs.cs has no unelevated variant at all.
                OpenRegistryEditor();   // RegistryEditorTabs.cs - singleton; fine even as the window's first tab
                acted = true;
            }
            else if (Array.Exists(args, a => string.Equals(a, "--new-document", StringComparison.OrdinalIgnoreCase)))
            {
                NewDocument();   // EditorTabs.cs - from the KillerShell menu (Desktop/LauncherRail.cs)
                acted = true;
            }
            else if (ConnectionIn(args) is { } connection)
            {
                acted = OpenConnectionTab(connection, wait: false);   // RemoteTabs.cs
            }
            else
            {
                for (int i = 1; i < args.Length - 1; i++)
                {
                    if (!string.Equals(args[i], "--edit", StringComparison.OrdinalIgnoreCase)) continue;

                    string path = args[i + 1];
                    if (File.Exists(path)) { OpenForEditing(path); acted = true; }   // EditorTabs.cs
                    break;
                }
            }

            if (!acted) return;

            // Same rule OpenStartupShell (TerminalTabs.cs) follows: the window seeded itself
            // with a blank Home tab before this ran (Tabs.cs), which is right for an ordinary
            // window and wrong for a torn-out one - it was launched to be THAT ONE tab, and a
            // leftover Home tab beside it is a second thing nobody asked for.
            var keep = Pane.Active;
            var others = new SearchTab[Pane.Tabs.Count];
            Pane.Tabs.CopyTo(others, 0);
            foreach (var t in others)
                if (!ReferenceEquals(t, keep)) FinishCloseTab(t);   // Tabs.cs
        }
    }
}
