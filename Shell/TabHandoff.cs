using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using KillerShell.Models;
using KillerShell.Terminal;

// Dragging a tab straight into ANOTHER KillerShell window - the reverse of tearing one out
// (TabTearOut.cs). Two windows are two OS processes (NewWindow.cs), so a drop on another
// window's frame cannot literally move the tab's live control across the boundary any more than
// tear-out can: what crosses is the same --cwd/--shell/--edit/--processes/--eventviewer/
// --performance/--registry relaunch state
// TabTearOut.BuildRelaunchArgs already builds, carried over as a WM_COPYDATA message instead of
// a process command line. The receiving window opens it as one MORE tab rather than replacing
// what it already has - ApplyStartupTearOut (TabTearOut.cs) is for a window that exists to BE
// that one tab; a window on the other end of a merge already has a life of its own.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        // ═══════════════════════════════════════════════════════════
        //  FINDING THE OTHER WINDOW
        // ═══════════════════════════════════════════════════════════
        // POINT is Chrome.cs's own (WmGetMinMaxInfo) - one struct per native shape per window,
        // not one per file that happens to need it.
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);


        private const uint GA_ROOT = 2;

        /// <summary>
        /// True when <paramref name="hwnd"/> belongs to another KillerShell.exe process - same
        /// exe path as this one, whichever process actually owns the window. Shared by the
        /// point-hit search below.
        /// </summary>
        private static bool IsKillerShellProcessWindow(IntPtr hwnd)
        {
            try
            {
                _ = GetWindowThreadProcessId(hwnd, out uint pid);
                using var proc = System.Diagnostics.Process.GetProcessById((int)pid);
                string? exe  = proc.MainModule?.FileName;
                string? mine = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
                if (exe == null || mine == null) return false;
                return string.Equals(exe, mine, StringComparison.OrdinalIgnoreCase);
            }
            // A process we cannot open (elevated and we are not, or it exited mid-check) is not
            // a usable target either way - same result as "nothing there".
            catch { return false; }
        }

        /// <summary>
        /// The top-level HWND of another, DIFFERENT KillerShell process sitting under
        /// <paramref name="screenPoint"/>, or <see cref="IntPtr.Zero"/> when there is none -
        /// nothing there, some other app entirely, or this very window (a drag that wandered
        /// back over itself is a reorder, not a merge).
        /// </summary>
        private IntPtr FindOtherKillerShellWindowAt(Point screenPoint)
        {
            var hit = WindowFromPoint(new POINT { x = (int)screenPoint.X, y = (int)screenPoint.Y });
            if (hit == IntPtr.Zero) return IntPtr.Zero;

            var root = GetAncestor(hit, GA_ROOT);
            if (root == IntPtr.Zero) root = hit;

            var self = new WindowInteropHelper(this).Handle;
            return WindowForTab(root, self, TakesTabs, IsKillerShellProcessWindow);
        }

        /// <summary>The window that a tab let go over <paramref name="root"/> goes to, or none. KillerShell's desktop, taskbar,
        /// menus, cards and Settings run the same program and have no tabs.</summary>
        internal static IntPtr WindowForTab(IntPtr root, IntPtr self, Func<IntPtr, bool> takesTabs, Func<IntPtr, bool> sameProgram)
            => root != IntPtr.Zero && root != self && takesTabs(root) && sameProgram(root) ? root : IntPtr.Zero;

        // The windows are processes of their own, so each one with tabs carries a mark that the others can read.
        private const string TabsMark = "KillerShell.TakesTabs";

        internal static bool TakesTabs(IntPtr window) => GetProp(window, TabsMark) != IntPtr.Zero;

        internal static void MarkForTabs(IntPtr window, bool takes)
        {
            if (takes) SetProp(window, TabsMark, new IntPtr(1));
            else RemoveProp(window, TabsMark);   // Windows wants it gone before the window is
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr hwnd, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetProp(IntPtr hwnd, string name, IntPtr value);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr RemoveProp(IntPtr hwnd, string name);

        // ═══════════════════════════════════════════════════════════
        //  HOVER FEEDBACK
        //  The accent caret that shows where a cross-window drop will land - the same
        //  TabDropCaret an in-process cross-PANE drag already lights up (PaneDrag.cs), lit here
        //  by the window being dragged OVER rather than the one doing the dragging.
        // ═══════════════════════════════════════════════════════════
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string msg);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        // Registered once per process by its string, so every KillerShell instance - whichever
        // one asks first - ends up with the same message ID; nothing to coordinate.
        private static readonly uint WM_KS_TABHOVER = RegisterWindowMessage("KillerShell_TabHover");

        // wParam is 1 for "hover here" / 0 for "gone" (lParam then unused). Packed rather than
        // sent as WM_COPYDATA: this fires on every mouse-move while a drag is outside the
        // window, and a synchronous SendMessage that often would make the drag feel exactly as
        // laggy as whatever the target window happens to be doing at that instant. PostMessage
        // just queues it and moves on.
        private static IntPtr PackPoint(Point p)
            => new(((int)p.X & 0xFFFF) | (((int)p.Y & 0xFFFF) << 16));

        private static Point UnpackPoint(IntPtr lParam)
        {
            long l = lParam.ToInt64();
            short x = unchecked((short)(l & 0xFFFF));
            short y = unchecked((short)((l >> 16) & 0xFFFF));
            return new Point(x, y);
        }

        // Which window (if any) is currently showing OUR drag's caret - tracked so a move that
        // leaves it, or a drag that ends without dropping there, can tell it to stop.
        private IntPtr _hoverTargetHwnd = IntPtr.Zero;

        /// <summary>
        /// Called on every drag move once the pointer clears this window's own frame
        /// (Tab_DragMove, Tabs.cs). Tells whichever OTHER KillerShell window is under the
        /// pointer to light up its drop caret, and tells the PREVIOUS one (if different) to turn
        /// its back off.
        /// </summary>
        private void UpdateCrossWindowHover(System.Windows.Input.MouseEventArgs e)
        {
            if (!OutsideWindow(e)) { ClearCrossWindowHover(); return; }   // TabTearOut.cs

            var screenPt = PointToScreen(e.GetPosition(this));
            var target = FindOtherKillerShellWindowAt(screenPt);

            if (target != _hoverTargetHwnd)
            {
                if (_hoverTargetHwnd != IntPtr.Zero)
                    PostMessage(_hoverTargetHwnd, WM_KS_TABHOVER, IntPtr.Zero, IntPtr.Zero);
                _hoverTargetHwnd = target;
            }

            if (target != IntPtr.Zero)
                PostMessage(target, WM_KS_TABHOVER, new IntPtr(1), PackPoint(screenPt));
        }

        /// <summary>Tell the last-hovered window (if any) to drop its caret. Safe to call when
        /// nothing is being hovered - the common case, every ordinary drag end.</summary>
        private void ClearCrossWindowHover()
        {
            if (_hoverTargetHwnd == IntPtr.Zero) return;
            PostMessage(_hoverTargetHwnd, WM_KS_TABHOVER, IntPtr.Zero, IntPtr.Zero);
            _hoverTargetHwnd = IntPtr.Zero;
        }

        /// <summary>Called from Chrome.cs's WndProc on WM_KS_TABHOVER.</summary>
        private void HandleTabHover(IntPtr wParam, IntPtr lParam)
        {
            if (wParam == IntPtr.Zero) { HideIncomingDropCaret(); return; }
            ShowIncomingDropCaret(UnpackPoint(lParam));
        }

        /// <summary>
        /// Lights up this window's OWN TabDropCaret at the point another window's drag is
        /// currently over, translated from screen coordinates into the focused pane's own strip.
        /// No ghost - there is nothing of the dragged tab to show, only where it would land.
        /// </summary>
        private void ShowIncomingDropCaret(Point screenPt)
        {
            var target = Pane;   // Panes.cs - this window's own focused pane
            var stripPt = target.TabStrip.PointFromScreen(screenPt);

            bool onStrip = target.TabBar.Visibility == Visibility.Visible && target.OnStripRow(stripPt.Y);
            if (!onStrip) { HideIncomingDropCaret(); return; }

            TabDragGhost.Visibility = Visibility.Collapsed;   // caret only - no ghost to show
            DragLayer.Visibility = Visibility.Visible;
            PositionDropCaret(target, stripPt);               // PaneDrag.cs
        }

        private void HideIncomingDropCaret()
        {
            TabDropCaret.Visibility = Visibility.Collapsed;
            DragLayer.Visibility = Visibility.Collapsed;
            TabDragGhost.Visibility = Visibility.Visible;   // restore default for this window's own drags
        }

        // ═══════════════════════════════════════════════════════════
        //  SENDING
        // ═══════════════════════════════════════════════════════════
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr hwnd, int msg, IntPtr wParam,
            ref COPYDATASTRUCT lParam, uint flags, uint timeout, out IntPtr result);

        [StructLayout(LayoutKind.Sequential)]
        private struct COPYDATASTRUCT
        {
            public IntPtr dwData;
            public int    cbData;
            public IntPtr lpData;
        }

        // COPYDATASTRUCT.dwData is a free-form tag; only one kind of handoff exists today, so
        // there is nothing to dispatch on beyond confirming a message really is one of ours.
        private const int HandoffTag = 0x4B534854;   // "KSHT"

        /// <summary>
        /// Hand <paramref name="t"/> to the window at <paramref name="targetHwnd"/> and close it
        /// here - the merge half of a drag that let go over another KillerShell window
        /// (Tab_DragUp, Tabs.cs).
        /// </summary>
        /// <returns>False when that window didn't take the tab.</returns>
        private bool MergeTabIntoWindow(SearchTab t, IntPtr targetHwnd)
        {
            string? args = BuildRelaunchArgs(t, out _);   // TabTearOut.cs
            if (args == null) return true;   // needs a save first - BuildRelaunchArgs already set the status

            if (!SendHandoffArgs(args, targetHwnd)) return false;

            // Same rule TearOutTab follows: only close it here once the handoff is actually on
            // its way, and leave the window's only tab alone - CloseTab would just spawn a fresh
            // blank one in its place (Tabs.cs), which makes "move my only tab" read as "clone
            // this window" instead of moving it.
            if (_tabs.Count > 1 || Tiled) CloseTab(t, moved: true);   // Tabs.cs
            return true;
        }

        /// <summary>
        /// Sends a relaunch-args flags string to another KillerShell window over WM_COPYDATA and
        /// brings it to the foreground - the ONE place this app builds and sends that message.
        /// Used by MergeTabIntoWindow above (a dragged tab) and by RelaunchElevatedProcesses /
        /// RelaunchElevatedEventViewer (Elevation.cs, handing an admin tab request to an
        /// already-open elevated window instead of prompting UAC for a new one). Both land on the
        /// receiving end in the exact same place, ApplyHandoff below, so a window on the other
        /// side of either call cannot tell which one sent it.
        /// </summary>
        /// <param name="patient">Waits up to half a minute, for a window that is still opening what it was sent before.</param>
        internal static bool SendHandoffArgs(string args, IntPtr targetHwnd, bool patient = false)
        {
            if (targetHwnd == IntPtr.Zero || targetHwnd == new IntPtr(0xffff) || !IsWindow(targetHwnd)
                || args.Length > 32766 || args.IndexOf('\0') >= 0) return false;
            var bytes = System.Text.Encoding.Unicode.GetBytes(args + "\0");
            var buf = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, buf, bytes.Length);
                var cds = new COPYDATASTRUCT
                {
                    dwData = new IntPtr(HandoffTag),
                    cbData = bytes.Length,
                    lpData = buf,
                };
                // Keep UIPI intact. A refused, rejected or stalled handoff is not delivery;
                // elevated callers can then use their normal consent-based launch path.
                if (SendMessageTimeout(targetHwnd, WM_COPYDATA, IntPtr.Zero, ref cds,
                    patient ? 0x0001u | 0x0020 : 0x0001 | 0x0002 | 0x0020, patient ? 30000u : 1500, out IntPtr accepted) == IntPtr.Zero
                    || accepted != new IntPtr(1)) return false;
            }
            finally { Marshal.FreeHGlobal(buf); }

            if (IsWindow(targetHwnd)) SetForegroundWindow(targetHwnd);
            return true;
        }

        // ═══════════════════════════════════════════════════════════
        //  RECEIVING
        // ═══════════════════════════════════════════════════════════
        /// <summary>Called from Chrome.cs's WndProc on WM_COPYDATA.</summary>
        private IntPtr HandleCopyData(IntPtr lParam)
        {
            try
            {
                var cds = Marshal.PtrToStructure<COPYDATASTRUCT>(lParam);
                if (cds.dwData.ToInt64() != HandoffTag || cds.lpData == IntPtr.Zero
                    || cds.cbData < 2 || cds.cbData > 65534 || cds.cbData % 2 != 0
                    || Marshal.ReadInt16(cds.lpData, cds.cbData - 2) != 0) return IntPtr.Zero;

                string args = Marshal.PtrToStringUni(cds.lpData, cds.cbData / 2 - 1) ?? string.Empty;
                if (args.IndexOf('\0') >= 0 || Dispatcher.HasShutdownStarted) return IntPtr.Zero;
                HideIncomingDropCaret();   // the drop landed - stop showing where it MIGHT go
                // Off the message pump before touching tabs/panes - WM_COPYDATA is delivered
                // synchronously and SendMessage on the OTHER end is blocked waiting for us.
                Dispatcher.BeginInvoke(new Action(() => ApplyHandoff(args)));
            }
            catch { return IntPtr.Zero; }
            return new IntPtr(1);
        }

        /// <summary>
        /// Opens the handed-off tab as one MORE tab in the focused pane. Unlike
        /// ApplyStartupTearOut (TabTearOut.cs), which clears the window's seed tab because that
        /// window exists to BE the one thing it was launched with, this window already has a
        /// life of its own - a merge lands beside what is already open, not instead of it.
        /// </summary>
        private void ApplyHandoff(string args, bool restoringSession = false)
        {
            var tok = TokenizeArgs(args);   // TabTearOut.cs

            if (tok.Exists(a => string.Equals(a, "--processes", StringComparison.OrdinalIgnoreCase)))
            {
                OpenTaskManager();   // ProcessTabs.cs - singleton; fine even as an extra tab
            }
            else if (tok.Exists(a => string.Equals(a, "--eventviewer", StringComparison.OrdinalIgnoreCase)))
            {
                // A handoff only ever comes from a window at the same integrity level (UIPI
                // drops the rest), so an elevated sender means an elevated receiver.
                OpenEventViewer();   // EventViewerTabs.cs - singleton; fine even as an extra tab
            }
            else if (tok.Exists(a => string.Equals(a, "--performance", StringComparison.OrdinalIgnoreCase)))
            {
                OpenPerformanceMonitor();   // PerformanceTabs.cs - singleton; fine even as an extra tab
            }
            else if (tok.Exists(a => string.Equals(a, "--storage", StringComparison.OrdinalIgnoreCase)))
            {
                OpenStorageAnalyzer();   // StorageTabs.cs - singleton; fine even as an extra tab
            }
            else if (tok.Exists(a => string.Equals(a, "--connections", StringComparison.OrdinalIgnoreCase)))
            {
                OpenConnections();   // ConnectionsTabs.cs
            }
            else if (PcSettingsPage(tok) is { } page)
            {
                OpenPcSettings(page);   // PcSettingsTabs.cs
            }
            else if (tok.Exists(a => string.Equals(a, "--registry", StringComparison.OrdinalIgnoreCase)))
            {
                // Same integrity-level reasoning as --eventviewer above.
                OpenRegistryEditor();   // RegistryEditorTabs.cs - singleton; fine even as an extra tab
            }
            else if (ConnectionIn(tok) is { } connection)
            {
                // A tab that comes back with its window doesn't go online by itself.
                OpenConnectionTab(connection, wait: restoringSession);   // RemoteTabs.cs
            }
            else
            {
                int edit  = tok.FindIndex(a => string.Equals(a, "--edit", StringComparison.OrdinalIgnoreCase));
                int shell = tok.FindIndex(a => string.Equals(a, "--shell", StringComparison.OrdinalIgnoreCase));
                int profileI = tok.FindIndex(a => string.Equals(a, "--terminal-profile", StringComparison.OrdinalIgnoreCase));
                int cwdI  = tok.FindIndex(a => string.Equals(a, "--cwd", StringComparison.OrdinalIgnoreCase));
                string cwd = cwdI >= 0 && cwdI + 1 < tok.Count ? tok[cwdI + 1] : HomeFolder;

                if (restoringSession && edit >= 0 &&
                    (edit + 1 >= tok.Count || !System.IO.File.Exists(tok[edit + 1])))
                    return;

                if (edit >= 0 && edit + 1 < tok.Count && System.IO.File.Exists(tok[edit + 1]))
                    OpenForEditing(tok[edit + 1]);   // EditorTabs.cs
                else if (profileI >= 0 && profileI + 1 < tok.Count)
                {
                    var launch = TerminalProfile.FromHandoffToken(tok[profileI + 1]);
                    if (launch != null) OpenShell(launch, cwd);
                }
                else if (shell >= 0 && shell + 1 < tok.Count)
                    OpenShell(string.Equals(tok[shell + 1], "cmd", StringComparison.OrdinalIgnoreCase)
                              ? TerminalProfile.Cmd() : TerminalProfile.PowerShell(), cwd);
                else if (!restoringSession)
                    OpenFolderTabLeft(cwd);   // TerminalTabs.cs
            }

            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }
    }
}
