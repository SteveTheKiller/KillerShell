using System.Linq;
using System.Windows;
using System.Windows.Input;
using KillerShell.Models;

// The shell bar: the strip across the top of a terminal tab. Partial of MainWindow.
//
// It replaces the folder location row on a shell tab (PaneBars.cs). The row was never much use
// there: back and forward walk a folder history a pty knows nothing about, up has nowhere to go,
// and typing a path into the address box navigates the TAB rather than cd-ing the shell - which
// is the kind of near-miss that is worse than a missing control.
//
// What is left is the one thing that is genuinely live: where the shell currently is. The buffer
// already tracks it from OSC 7 (TerminalTabs wires DirectoryChanged), so the readout is free and
// always right, including after a cd three levels deep in a script.
//
// The buttons are the menu rows a hand reaches for often enough not to want a right-click first.
// Everything else - copy, paste, select all, edit prompt, reset prompt, close - stays in the
// menu, because a bar that carries every command is a bar that starts shedding them on a split
// window (Terminal/TerminalMenu.cs).
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        /// <summary>Repaint the shell bar for <paramref name="t"/>, in the pane showing it.</summary>
        private void SyncTerminalBar(SearchTab t)
        {
            if (t.Term == null) return;

            var pane = LivePanes().FirstOrDefault(p => ReferenceEquals(p.TerminalSlot.Content, t.Term));
            if (pane == null) return;

            // An SSH tab names its server here. That is no folder to change or to open, and the pane's strip is shared by all
            // of its shells, so each of them sets it both ways.
            bool server = t.LaunchProfile?.ConnectionId != null;
            pane.TermCwdText.Text = server ? t.LaunchProfile!.Server
                : string.IsNullOrEmpty(t.CurrentFolder) ? Loc("Str_Scope_Empty")
                : t.CurrentFolder;
            pane.TermPrefixText.Visibility = server ? Visibility.Collapsed : Visibility.Visible;
            pane.TermFolderBtn.IsEnabled = !server;
            pane.TermCwdText.Cursor = server ? Cursors.Arrow : Cursors.IBeam;
            if (server) pane.TermCwdText.ToolTip = t.LaunchProfile!.Server;
            else pane.TermCwdText.SetResourceReference(FrameworkElement.ToolTipProperty, "Str_TT_TermCwd");
        }

        /// <summary>
        /// Click the shell's cwd to edit it in place - type a folder and press Enter to cd the
        /// LIVE shell there, not just the tab's own bookkeeping.
        /// </summary>
        /// <remarks>
        /// This used to open the path as a folder tab instead, the same job TermFolderBtn (the
        /// folder icon two buttons over) already does on its own - a real control duplicated by
        /// the text next to it. What replaced it is the thing a shell bar's address really ought
        /// to do: an ordinary address box that used to sit here for every kind of tab navigated
        /// the TAB rather than cd-ing the shell, which is exactly the near-miss TerminalBar.cs's
        /// header comment says this bar exists to avoid - so this is scoped narrowly to sending
        /// one `cd` to the shell, never touching CurrentFolder/RootPath itself. Those still only
        /// ever change from the shell's own OSC 7 report (TerminalTabs.cs DirectoryChanged),
        /// which is what actually fires once the cd below lands.
        /// </remarks>
        internal void TermCwd_Click(object sender, MouseButtonEventArgs e)
        {
            var t = _active;
            if (t.Term == null || t.LaunchProfile?.ConnectionId != null) return;
            var pane = LivePanes().FirstOrDefault(p => ReferenceEquals(p.TerminalSlot.Content, t.Term));
            if (pane == null) return;

            pane.TermCwdBox.Text = t.CurrentFolder;
            pane.TermCwdText.Visibility = Visibility.Collapsed;
            pane.TermCwdBox.Visibility = Visibility.Visible;
            pane.TermCwdBox.Focus();
            pane.TermCwdBox.SelectAll();
        }

        private static void EndEditTermCwd(FilePane pane)
        {
            pane.TermCwdBox.Visibility = Visibility.Collapsed;
            pane.TermCwdText.Visibility = Visibility.Visible;
        }

        /// <summary>Enter commits (cd's the shell), Escape cancels back to the live readout.</summary>
        internal void TermCwdBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (sender is not System.Windows.Controls.TextBox box) return;
            var pane = LivePanes().FirstOrDefault(p => ReferenceEquals(p.TermCwdBox, box));
            if (pane == null) return;

            if (e.Key == Key.Escape)
            {
                EndEditTermCwd(pane);
                e.Handled = true;
                return;
            }
            if (e.Key != Key.Enter) return;
            e.Handled = true;

            var t = pane.Active;
            if (t?.Term == null) { EndEditTermCwd(pane); return; }

            var profile = t.LaunchProfile ?? Terminal.TerminalProfile.PowerShell();
            var target = TermCwdInput.Resolve(box.Text, profile, t.CurrentFolder);
            string path = target.Path;

            // A file is something to open, not somewhere to go. A program or script is staged
            // in THIS shell after a cd to its folder, waiting for Enter; anything else opens the
            // same way it would from the address bar (AddressBar.cs).
            if (target.Kind == TermCwdKind.File)
            {
                string file = path;
                string? staged = Services.AddressTarget.Classify(file) == Services.AddressTargetKind.Terminal
                    ? Services.AddressTarget.StagedCommand(profile.Kind, System.IO.Path.GetFileName(file))
                    : null;
                EndEditTermCwd(pane);
                if (staged == null) { OpenTypedFile(file); return; }

                t.Term.Send(profile.ChangeDirectoryCommand(System.IO.Path.GetDirectoryName(file)!));
                t.Term.Send(staged);
                t.Term.Focus();
                return;
            }

            if (target.Kind == TermCwdKind.Ignore) return;
            if (target.Kind == TermCwdKind.NotFound)
            {
                // Stays in edit mode rather than reverting - a typo is worth the chance to fix,
                // not a round trip back through click-to-edit.
                SetTabStatusKey(t, "Str_Status_TermCwdNotFound", path);
                return;
            }

            // Send a literal path using this shell's quoting and directory-change command.
            t.Term.Send(profile.ChangeDirectoryCommand(path));
            t.Term.Focus();
            EndEditTermCwd(pane);
        }

        /// <summary>Clicking away without pressing Enter cancels rather than commits.</summary>
        internal void TermCwdBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.TextBox box) return;
            var pane = LivePanes().FirstOrDefault(p => ReferenceEquals(p.TermCwdBox, box));
            if (pane != null) EndEditTermCwd(pane);
        }

        internal void TermNew_Click(object sender, RoutedEventArgs e)
            => OpenShell(Terminal.TerminalProfileStore.Default());

        internal void TermAdmin_Click(object sender, RoutedEventArgs e)
            => OpenShell(Terminal.TerminalProfile.PowerShell(elevated: true), _active.CurrentFolder);

        internal void TermFolder_Click(object sender, RoutedEventArgs e)
            => OpenFolderTabLeft(_active.LaunchProfile?.BrowsePath(_active.CurrentFolder) ?? _active.CurrentFolder);

        /// <summary>
        /// Clear scrollback without sending input to the running program.
        /// </summary>
        /// <remarks>
        /// Keep the visible screen and pending input, matching the card and keyboard shortcut.
        /// </remarks>
        internal void TermClear_Click(object sender, RoutedEventArgs e)
        {
            var term = _active.Term;
            if (term == null) return;
            term.ClearScrollback();
            term.Focus();
        }

        internal void TermFonts_Click(object sender, RoutedEventArgs e)
            => FontsRow_Click(this, new RoutedEventArgs());   // Fonts.cs
    }
}
