using System;
using System.IO;
using System.Reflection;
using System.Text;
using KillerShell.Controls;

// KillerShell's own PowerShell prompt: where the script lives, and how it reaches a shell.
//
// PowerShell loads $PROFILE first and only then runs anything passed on the command line, so
// dot-sourcing the script from -Command lands AFTER the user's profile and its prompt wins -
// inside KillerShell and nowhere else. No file the user maintains is written to, and their
// Windows Terminal, VS Code and any pwsh they start themselves are untouched.
//
// The unpacked copy is the USER'S. It is written once and never overwritten, because the whole
// point of shipping a snippet rather than a compiled-in prompt is that it can be edited. A
// newer KillerShell drops its version beside it as KillerPrompt.default.ps1, so an upgrade can
// be diffed and taken deliberately instead of arriving as a silent stomp on a customization.
//
// Bash uses the same ownership model, with a BOM-less script sourced after ~/.bashrc.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        private const string PromptResource = "KillerShell.Terminal.KillerPrompt.ps1";

        /// <summary>The user's copy, the one the terminal menu opens for editing.</summary>
        internal static string PromptScriptPath => Path.Combine(PromptDir, "KillerPrompt.ps1");

        internal static string PromptPath(Terminal.TerminalShellKind kind) =>
            kind == Terminal.TerminalShellKind.Wsl ? Path.Combine(PromptDir, "KillerPrompt.bash") : PromptScriptPath;

        /// <summary>The shipped copy, refreshed on every launch so it always matches the exe.</summary>
        private static string PromptDefaultPath(Terminal.TerminalShellKind kind) => Path.Combine(PromptDir,
            kind == Terminal.TerminalShellKind.Wsl ? "KillerPrompt.default.bash" : "KillerPrompt.default.ps1");

        private static string PromptDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KillerShell", "prompt");

        // ═══════════════════════════════════════════════════════════
        //  UNPACK
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// Make sure the script is on disk. Safe to call repeatedly; only the reference copy is
        /// rewritten after the first run.
        /// </summary>
        internal static void EnsurePromptScript(Terminal.TerminalShellKind kind = Terminal.TerminalShellKind.PowerShell)
        {
            try
            {
                Directory.CreateDirectory(PromptDir);

                string shipped = ReadResource(kind);
                if (shipped.Length == 0) return;

                // Always current, so "reset" and "what changed in this version" both have an
                // answer without needing the exe unpacked again.
                WriteIfDifferent(PromptDefaultPath(kind), shipped, kind != Terminal.TerminalShellKind.Wsl);

                // The user's copy, only if it is not there. An edit survives every upgrade.
                string path = PromptPath(kind);
                if (!File.Exists(path))
                    File.WriteAllText(path, shipped, new UTF8Encoding(kind != Terminal.TerminalShellKind.Wsl));
            }
            catch { /* no prompt is a cosmetic loss; never let it stop a shell opening */ }
        }

        /// <summary>Put the shipped script back, replacing the user's copy.</summary>
        internal static void ResetPromptScript(Terminal.TerminalShellKind kind = Terminal.TerminalShellKind.PowerShell)
        {
            try
            {
                Directory.CreateDirectory(PromptDir);
                string shipped = ReadResource(kind);
                if (shipped.Length > 0)
                    File.WriteAllText(PromptPath(kind), shipped, new UTF8Encoding(kind != Terminal.TerminalShellKind.Wsl));
            }
            catch { }
        }

        // A BOM on the way out, unlike everywhere else in this project: PowerShell 5.1 reads a
        // BOM-less file as the system ANSI codepage, which turns every box-drawing and powerline
        // glyph in the script into mojibake. 7 defaults to UTF-8 and does not care either way.
        private static void WriteIfDifferent(string path, string content, bool bom)
        {
            try
            {
                if (File.Exists(path) && File.ReadAllText(path) == content) return;
                File.WriteAllText(path, content, new UTF8Encoding(bom));
            }
            catch { }
        }

        private static string ReadResource(Terminal.TerminalShellKind kind)
        {
            try
            {
                using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(
                    kind == Terminal.TerminalShellKind.Wsl ? "KillerShell.Terminal.KillerPrompt.bash" : PromptResource);
                if (s == null) return string.Empty;
                using var r = new StreamReader(s, Encoding.UTF8);
                string content = r.ReadToEnd();
                return kind == Terminal.TerminalShellKind.Wsl ? content.Replace("\r\n", "\n") : content;
            }
            catch { return string.Empty; }
        }

        // ═══════════════════════════════════════════════════════════
        //  INJECTION
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// The PowerShell startup arguments, including module precedence and the optional prompt.
        /// </summary>
        /// <remarks>
        /// -NoExit is what keeps the shell interactive after the command runs; without it
        /// PowerShell would dot-source the script and immediately exit, closing the tab.
        /// </remarks>
        internal static string PromptArgs(bool elevated)
        {
            // PowerShell 7 inserts its standard module folders ahead of an inherited path.
            // Restore the bundled root inside the session, even when the prompt is disabled.
            // The entry is moved to the front, never added again: this runs after $PROFILE and in
            // every nested pwsh that inherited the path.
            string? root = ModulesRoot(elevated);
            string modules = root == null ? string.Empty : Services.BundledModulePath.PowerShellSnippet(root);
            string modulesOnly = " -NoExit -Command \"" + modules + "\"";

            // Set KS_PROMPT=0 to opt out for good. Checked here rather than in the script so
            // opting out also skips unpacking and running the prompt script.
            if (Environment.GetEnvironmentVariable("KS_PROMPT") == "0") return modulesOnly;

            // Elevated, the editable copy is never run: any process running as the user can
            // write it. The admin tab gets the shipped prompt from an admin-only folder instead.
            string? script;
            if (elevated) script = ElevatedPromptPath(Terminal.TerminalShellKind.PowerShell);
            else { EnsurePromptScript(); script = PromptScriptPath; }
            if (script == null || !File.Exists(script)) return modulesOnly;

            // Single quotes inside the double-quoted -Command argument, so a path containing a
            // space needs no further escaping. A literal single quote in the path is doubled,
            // which is how PowerShell escapes one inside a single-quoted string.
            string safe = script.Replace("'", "''");

            // AFTER the script (and the $PROFILE before it) has settled on a prompt, wrap
            // whichever function won with a cwd reporter: an OSC 9;9 per render is what lets the
            // tab title and the shell bar follow a cd (TerminalBuffer.OscDispatch case 9 ->
            // DirectoryChanged -> TerminalTabs). Wrapped HERE rather than inside KillerPrompt.ps1
            // because the user's unpacked copy is never overwritten - a fix in the .ps1 would
            // reach no existing install - and because it has to survive a fully custom prompt
            // too. FileSystem-only: a registry or cert location must not become the tab's
            // RootPath. No double quotes anywhere in the wrapper - it lives inside the
            // double-quoted -Command - and [string][char]27 rather than [char]27 first, because
            // char + multi-char string throws under PowerShell's char arithmetic.
            const string wrap =
                "$script:KSCwdInner = $function:prompt; " +
                "function prompt { $q = & $script:KSCwdInner; $l = Get-Location; " +
                "if ($l.Provider.Name -eq 'FileSystem') " +
                "{ $q = [string][char]27 + ']9;9;' + $l.ProviderPath + [char]7 + $q }; $q }";

            // FIRST, before the dot-source: a Windows client ships with the Restricted execution
            // policy, under which neither KillerPrompt.ps1 nor the bundled script modules can
            // load, and a module that cannot load fails silently - its commands just come back
            // as "not recognized". Relaxed to RemoteSigned for THIS PROCESS only, and only from
            // Restricted: nothing is written to the machine or the user, a policy somebody chose
            // on purpose (AllSigned, or anything set by Group Policy, which wins over the
            // process scope and throws here) is left exactly as it was.
            const string policy =
                "try { if ((Get-ExecutionPolicy) -eq 'Restricted') " +
                "{ Set-ExecutionPolicy -ExecutionPolicy RemoteSigned -Scope Process -Force -ErrorAction Stop } } catch { }; ";

            return " -NoExit -Command \"" + modules + policy + ". '" + safe + "'; " + wrap + "; " + Terminal.TerminalControl.NetworkColorSetup + "\"";
        }

        // ═══════════════════════════════════════════════════════════
        //  THE MENU ROWS
        // ═══════════════════════════════════════════════════════════
        /// <summary>Open the user's copy, unpacking it first if this is the first run.</summary>
        internal void EditPromptScript(Terminal.TerminalShellKind kind = Terminal.TerminalShellKind.PowerShell)
        {
            EnsurePromptScript(kind);
            OpenForEditing(PromptPath(kind));   // EditorTabs.cs
        }

        /// <summary>Put the shipped script back, after asking.</summary>
        /// <remarks>
        /// Asked rather than just done, because this is the one row in the menu that destroys
        /// something. An upgrade never overwrites the user's copy, so a customization can only
        /// be lost here. The shipped text sits beside it as KillerPrompt.default.ps1 either way,
        /// which is what makes the reset safe to offer at all.
        ///
        /// Shells that are already open keep the prompt they dot-sourced at startup; the new
        /// script arrives with the next one. Re-running it in every live shell would mean typing
        /// into sessions the user is in the middle of using.
        /// </remarks>
        internal void ResetPromptWithConfirm(Terminal.TerminalShellKind kind = Terminal.TerminalShellKind.PowerShell)
        {
            var dlg = new ConfirmDialog(Loc("Str_Dlg_ResetPromptMsg"), PromptPath(kind),
                                        Loc("Str_Btn_Reset")) { Owner = this };
            dlg.DefaultToCancel();
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;

            ResetPromptScript(kind);
        }

        /// <summary>
        /// The shipped prompt written into an admin-only folder for an elevated tab, rewritten
        /// whenever it differs from the exe, or null when no such folder can be had.
        /// </summary>
        internal static string? ElevatedPromptPath(Terminal.TerminalShellKind kind)
        {
            try
            {
                string? dir = ElevatedFolder("prompt");
                if (dir == null) return null;
                string shipped = ReadResource(kind);
                if (shipped.Length == 0) return null;
                bool wsl = kind == Terminal.TerminalShellKind.Wsl;
                string path = Path.Combine(dir, wsl ? "KillerPrompt.bash" : "KillerPrompt.ps1");
                WriteIfDifferent(path, shipped, !wsl);
                return File.Exists(path) && File.ReadAllText(path) == shipped ? path : null;
            }
            catch { return null; }
        }

        internal static string BashPromptSetup(string distro, bool elevated)
        {
            if (Environment.GetEnvironmentVariable("KS_PROMPT") == "0") return string.Empty;
            string? path;
            if (elevated) path = ElevatedPromptPath(Terminal.TerminalShellKind.Wsl);
            else { EnsurePromptScript(Terminal.TerminalShellKind.Wsl); path = PromptPath(Terminal.TerminalShellKind.Wsl); }
            if (path == null || !File.Exists(path)) return string.Empty;
            // Resolve Windows paths inside the distribution, including custom mount roots.
            string state = Environment.GetEnvironmentVariable("KS_STATE") ?? string.Empty;
            return "KS_DISTRO=" + Services.WslDistributions.BashQuote(distro) + "\n"
                + "KS_STATE=$(wslpath -u " + Services.WslDistributions.BashQuote(state) + " 2>/dev/null)\n"
                + "__ks_script=$(wslpath -u " + Services.WslDistributions.BashQuote(path) + " 2>/dev/null)\n"
                + "if [[ -r $__ks_script ]]; then . \"$__ks_script\"; fi\n";
        }
    }
}
