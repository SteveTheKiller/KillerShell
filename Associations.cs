using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;
using AppMainWindow = KillerShell.Shell.MainWindow;

// ═══════════════════════════════════════════════════════════════════
//  WINDOWS SHELL INTEGRATION  -  associations, Open With, folder verbs
// ═══════════════════════════════════════════════════════════════════
// Three things this deliberately does NOT do.
//
// It never writes UserChoice. Since Windows 8 that key is protected by a signed hash and an
// app that forges it is either broken or about to be. The honest flow is: REGISTER the app,
// then hand the user to Settings and let them pick. Anything that claims to set itself as
// the default without asking is lying to you.
//
// It never takes the `open` verb on a type whose default action RUNS or MERGES something.
// .bat, .cmd and .reg get an Edit verb instead. Silently turning "double-click merges this
// into the registry" into "double-click opens a text editor" ends in a support call, and the
// reverse ends in something worse. .ps1 IS in the text list, because Windows already opens
// those in an editor on double-click by design - owning it changes nothing about what a
// double-click means, which is the whole test.
//
// A normal installation registers these capabilities so Windows can offer KillerShell as an
// editor. A portable exe still writes nothing unless the user explicitly registers it from the
// Associations card.
namespace KillerShell
{
    public partial class App
    {
        internal const string AssocProgId  = "KillerShell.Document";
        internal const string AssocAppName = "KillerShell";

        /// <summary>HKCU\Software\Classes, or HKLM\Software\Classes for a machine-wide install.</summary>
        private static RegistryKey RootFor(bool machine) =>
            machine ? Registry.LocalMachine : Registry.CurrentUser;

        // Types whose default action already IS "show me the text", so taking the open verb
        // changes what OPENS them, never what they DO.
        internal static readonly string[] TextExtensions =
        [
            ".txt", ".log", ".err", ".out", ".trace",
            ".ini", ".conf", ".cfg", ".inf", ".properties", ".env",
            ".yml", ".yaml", ".csv", ".tsv", ".md",
            ".ps1", ".psm1", ".psd1",
        ];

        /// <summary>The kinds of file those types are. Each has an entry of its own in the registry, because an entry has one
        /// icon, and that icon in a file beside the exe. The uninstaller takes these files with it and stops at any other
        /// (UninstallRemoval.cs), so a new one goes in here and nowhere else.</summary>
        internal static readonly (string Picture, string ProgId, string Name, string IconFile)[] FileKinds =
        [
            (Services.IconNames.Text, AssocProgId, "Text document", "text-file.ico"),
            ("markdown_document_icon", "KillerShell.Markdown", "Markdown document", "markdown-file.ico"),
            ("settings_document_icon", "KillerShell.Settings", "Settings file", "settings-file.ico"),
            ("table_document_icon", "KillerShell.Table", "Table", "table-file.ico"),
            ("script_document_icon", "KillerShell.Script", "Script", "script-file.ico"),
        ];

        /// <summary>The entry for a type, the same kind of file that it is in KillerShell's own lists. A kind without an entry
        /// of its own, such as a log, is text.</summary>
        internal static string ProgIdOf(string extension)
        {
            string? picture = Services.IconNames.OfFile(extension);
            int at = Array.FindIndex(FileKinds, kind => kind.Picture == picture);
            return at < 0 ? AssocProgId : FileKinds[at].ProgId;
        }

        /// <summary>The entry to register a type with. One from before the kinds had entries of their own stays where the
        /// account has picked a default app for the type, whichever that is. To Windows a new entry is a newly installed app,
        /// and it asks again what opens the type.</summary>
        private static string EntryFor(RegistryKey root, string extension)
        {
            using var hints = root.OpenSubKey(@"Software\Classes\" + extension + @"\OpenWithProgids");
            if (hints == null || Array.IndexOf(hints.GetValueNames(), AssocProgId) < 0) return ProgIdOf(extension);
            // The account has the choice, for an all-users install too.
            var account = root.Name == Registry.LocalMachine.Name ? Registry.CurrentUser : root;
            using var choice = account.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\" + extension + @"\UserChoice");
            return choice?.GetValue("ProgId") is string ? AssocProgId : ProgIdOf(extension);
        }

        // Types whose default action runs or merges. We only ever ADD a verb to these, hung
        // off the shell's own ProgID for the extension rather than off one of ours.
        internal static readonly (string Ext, string ShellProgId)[] EditOnlyExtensions =
        [
            (".bat", "batfile"),
            (".cmd", "cmdfile"),
            (".reg", "regfile"),
        ];

        /// <summary>Our own verb key name, used everywhere so removal can find them all.</summary>
        private const string VerbOpen = "KillerShell";
        private const string VerbTerm = "KillerShellTerminal";
        private const string VerbEdit = "KillerShellEdit";

        private static string ExePath =>
            System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName;

        // The icons Explorer draws for our types. They have to be real files on disk:
        // DefaultIcon can only address a resource inside an exe BY INDEX, and index 0 is the
        // app icon, so a distinct file icon cannot be served from the exe itself. Written
        // beside the exe rather than into LocalAppData so an all-users install points every
        // account at one copy. Same arrangement as KillerPDF's pdf-file.ico.
        private static string FileIconPathFor(string exe, string iconFile) =>
            Path.Combine(Path.GetDirectoryName(exe)!, iconFile);

        /// <summary>
        /// Drops the icons of all kinds beside the exe. Called only from RegisterAssociations and for
        /// a copy that is registered, i.e. only once the user has explicitly opted in - a portable
        /// copy writes nothing until then. Failure is not fatal: WriteProgIds falls back to the app
        /// icon if a file is absent, which is what happens if the exe sits somewhere unwritable.
        /// </summary>
        internal static void EnsureFileIcons(string exe)
        {
            foreach (var kind in FileKinds) EnsureFileIcon(exe, kind.IconFile);
        }

        private static void EnsureFileIcon(string exe, string iconFile)
        {
            try
            {
                string fileIconPath = FileIconPathFor(exe, iconFile);
                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                var rn = Array.Find(asm.GetManifestResourceNames(),
                    n => n.EndsWith("." + iconFile, StringComparison.OrdinalIgnoreCase));
                if (rn == null) return;

                using var rs = asm.GetManifestResourceStream(rn)!;
                using var ms = new MemoryStream();
                rs.CopyTo(ms);
                byte[] embedded = ms.ToArray();

                // NOT "if it already exists, leave it" (the bug: an icon dropped by an OLDER
                // build never got refreshed - RegisterAssociations only calls this once per
                // install/re-register, so upgrading past a rebranded icon left every text
                // association pointing at the file on disk from whenever it was first written,
                // however many versions ago that was, until the user unregistered and
                // re-registered by hand). Compare bytes and only rewrite when the embedded icon
                // actually differs, so a repeat call after this fix stays a no-op once the file
                // on disk matches what THIS build carries.
                if (File.Exists(fileIconPath))
                {
                    try
                    {
                        byte[] onDisk = File.ReadAllBytes(fileIconPath);
                        if (onDisk.Length == embedded.Length)
                        {
                            bool same = true;
                            for (int i = 0; i < onDisk.Length; i++)
                                if (onDisk[i] != embedded[i]) { same = false; break; }
                            if (same) return;
                        }
                    }
                    catch { /* fall through and try to overwrite */ }
                }

                File.WriteAllBytes(fileIconPath, embedded);
            }
            catch { }
        }

        /// <summary>
        /// Whether this exe is the one the associations open files with, read from the ProgID's
        /// open command. Only that copy keeps the icons beside itself current.
        /// </summary>
        internal static bool ShouldRefreshFileIcon(string? registeredCommand, string exe)
            => !string.IsNullOrEmpty(registeredCommand)
               && registeredCommand!.StartsWith("\"" + exe + "\"", StringComparison.OrdinalIgnoreCase);

        /// <summary>The ProgID's open command in HKCU or HKLM, or null when neither has one.</summary>
        internal static string? RegisteredOpenCommand(bool machine)
        {
            try
            {
                using var k = RootFor(machine).OpenSubKey(@"Software\Classes\" + AssocProgId + @"\shell\open\command");
                return k?.GetValue("") as string;
            }
            catch { return null; }
        }

        /// <summary>
        /// True when our ProgID is present, which is the one key everything else hangs off.
        /// Cheap enough to call whenever the card opens.
        /// </summary>
        internal static bool AssociationsRegistered(bool machine)
        {
            try
            {
                using var k = RootFor(machine).OpenSubKey(@"Software\Classes\" + AssocProgId);
                return k != null;
            }
            catch { return false; }
        }

        /// <summary>
        /// Writes the ProgID, the OpenWithProgids hints, the Edit verbs, the folder verbs and
        /// the Capabilities block that puts KillerShell in Settings' Default apps list.
        /// Returns false if anything threw - which for HKLM means "not elevated".
        /// </summary>
        internal static bool RegisterAssociations(bool machine) =>
            RegisterAssociations(machine, ExePath);

        internal static bool RegisterAssociations(bool machine, string exe)
        {
            try
            {
                var root = RootFor(machine);

                EnsureFileIcons(exe);   // must land before WriteProgIds, which tests for the files
                WriteAssociationKeys(root, exe);

                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Every key registration writes, under <paramref name="root"/> (a hive, or a test fixture).</summary>
        internal static void WriteAssociationKeys(RegistryKey root, string exe)
        {
            WriteProgIds(root, exe);
            WriteOpenWithHints(root);
            WriteEditVerbs(root, exe);
            WriteFolderVerbs(root, exe);
            WriteCapabilities(root, exe);
        }

        /// <summary>
        /// Brings a registered copy up to this build: the icons, and the kinds of file that an older version registered as
        /// one. An update only replaces the exe and never registers again. Nothing is written for a copy that isn't
        /// registered, and an all-users one needs an administrator.
        /// </summary>
        internal static void RefreshFileTypes(bool machine, string exe)
        {
            if (!ShouldRefreshFileIcon(RegisteredOpenCommand(machine), exe) || (machine && !AppMainWindow.IsElevated)) return;
            EnsureFileIcons(exe);
            try
            {
                if (!AddFileKinds(RootFor(machine), exe)) return;
                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        }

        /// <summary>Whether two copies are the same version. An older one's uninstaller stops at the files a newer one writes.</summary>
        private static bool SameVersion(string exe, string other)
        {
            try
            {
                return System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileVersion is { Length: > 0 } version
                    && version == System.Diagnostics.FileVersionInfo.GetVersionInfo(other).FileVersion;
            }
            catch (IOException) { return false; }   // no such copy
        }

        /// <summary>Registers the kinds that are missing, and says whether there were any. The verbs stay as they are.</summary>
        internal static bool AddFileKinds(RegistryKey root, string exe)
        {
            bool all = Array.TrueForAll(FileKinds, kind =>
            {
                using var key = root.OpenSubKey(@"Software\Classes\" + kind.ProgId);
                return key != null;
            });
            if (all) return false;
            WriteProgIds(root, exe);
            WriteOpenWithHints(root);
            WriteCapabilities(root, exe);
            return true;
        }

        // One ProgID for each kind of file rather than one per extension. Windows 11 lists
        // defaults per extension anyway, so a ProgID each would buy nothing but 19 near
        // identical keys to keep in step.
        // KillerShell.Document was the entry for every type before 1.8.3, and Windows has it stored
        // wherever someone made KillerShell the default since. So it goes on opening them all.
        private static void WriteProgIds(RegistryKey root, string exe)
        {
            foreach (var kind in FileKinds)
            {
                string fileIconPath = FileIconPathFor(exe, kind.IconFile);
                using var p = root.CreateSubKey(@"Software\Classes\" + kind.ProgId);
                p.SetValue("", kind.Name);
                p.SetValue("FriendlyTypeName", kind.Name);
                // Prefer the icon of its kind; fall back to the app icon if it is not there.
                using (var i = p.CreateSubKey("DefaultIcon"))
                    i.SetValue("", File.Exists(fileIconPath) ? "\"" + fileIconPath + "\",0" : exe + ",0");
                using (var c = p.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + exe + "\" \"%1\"");
                using var s = p.CreateSubKey(@"shell\open"); s.SetValue("FriendlyAppName", AssocAppName);
            }
        }

        // OpenWithProgids is the non-destructive half of this: it puts KillerShell in the
        // Open With list for each type WITHOUT touching whatever is currently the default.
        // The user promotes it in Settings if they want to; nothing here decides for them.
        private static void WriteOpenWithHints(RegistryKey root)
        {
            foreach (string ext in TextExtensions)
            {
                string progId = EntryFor(root, ext);
                using var k = root.CreateSubKey(@"Software\Classes\" + ext + @"\OpenWithProgids");
                k.SetValue(progId, Array.Empty<byte>(), RegistryValueKind.None);
                // From before the kinds had entries of their own. With both, KillerShell would be on the list twice.
                if (progId != AssocProgId) k.DeleteValue(AssocProgId, throwOnMissingValue: false);
            }
        }

        // The run-or-merge types. The verb hangs off the shell's OWN ProgID (batfile, regfile)
        // so the default action is untouched and this is purely an extra menu row.
        private static void WriteEditVerbs(RegistryKey root, string exe)
        {
            foreach (var (_, shellProgId) in EditOnlyExtensions)
            {
                using var v = root.CreateSubKey(@"Software\Classes\" + shellProgId + @"\shell\" + VerbEdit);
                v.SetValue("", "Edit with KillerShell");
                v.SetValue("Icon", exe + ",0");
                using var c = v.CreateSubKey("command");
                c.SetValue("", "\"" + exe + "\" \"%1\"");
            }
        }

        // Folder verbs. Windows has no "default file manager" setting and Explorer cannot be
        // displaced, so this is the whole of what a third-party browser can honestly claim:
        // a row on the right-click menu of a folder, of a drive, and of the empty space
        // inside one. Background takes %V rather than %1 - there is no item under the cursor
        // there, and %1 would hand us the literal string.
        private static void WriteFolderVerbs(RegistryKey root, string exe)
        {
            foreach (string owner in new[] { "Directory", "Drive" })
            {
                using var v = root.CreateSubKey(@"Software\Classes\" + owner + @"\shell\" + VerbOpen);
                v.SetValue("", "Open in KillerShell");
                v.SetValue("Icon", exe + ",0");
                using var c = v.CreateSubKey("command");
                c.SetValue("", Services.FolderOpenerSetting.VerbCommand(exe));   // the same command it makes the default
            }

            using (var v = root.CreateSubKey(@"Software\Classes\Directory\Background\shell\" + VerbOpen))
            {
                v.SetValue("", "Open in KillerShell");
                v.SetValue("Icon", exe + ",0");
                using var c = v.CreateSubKey("command");
                c.SetValue("", "\"" + exe + "\" \"%V\\.\"");
            }

            // The shell verb is the cheap 90% of "default terminal". The real thing on
            // Windows 11 is a COM handoff server that receives every console session the OS
            // starts, which is a different product decision, not a bigger registry write.
            foreach (var (owner, token) in new[] { ("Directory", "%1"), ("Directory\\Background", "%V") })
            {
                using var v = root.CreateSubKey(@"Software\Classes\" + owner + @"\shell\" + VerbTerm);
                v.SetValue("", "Open KillerShell terminal here");
                v.SetValue("Icon", exe + ",0");
                using var c = v.CreateSubKey("command");
                c.SetValue("", "\"" + exe + "\" --shell pwsh --cwd \"" + token + "\\.\"");
            }
        }

        // Capabilities + RegisteredApplications is what actually makes KillerShell appear in
        // Settings > Default apps as a thing you can pick. Without it the ProgID above is
        // reachable only through Open With.
        private static void WriteCapabilities(RegistryKey root, string exe)
        {
            using (var cap = root.CreateSubKey(@"Software\KillerShell\Capabilities"))
            {
                cap.SetValue("ApplicationName", AssocAppName);
                cap.SetValue("ApplicationDescription",
                    "A Windows shell for power users and admins, with a file manager, terminals, a text editor, search, and administration tools.");
                cap.SetValue("ApplicationIcon", exe + ",0");

                using var fa = cap.CreateSubKey("FileAssociations");
                foreach (string ext in TextExtensions) fa.SetValue(ext, EntryFor(root, ext));
            }

            using var reg = root.CreateSubKey(@"Software\RegisteredApplications");
            reg.SetValue(AssocAppName, @"Software\KillerShell\Capabilities");
        }

        /// <summary>
        /// Takes it all back out. Called from the Associations card and from both uninstall
        /// paths, because a ProgID pointing at a deleted exe is how you get a broken Open With
        /// list that nothing in the UI will ever offer to clean up.
        /// </summary>
        /// <param name="keepFolderOpener">
        /// True when another install stays (a duplicate being removed): its own verb carries
        /// "Open folders in KillerShell" on, so turning it off would only lose the user's choice.
        /// </param>
        internal static bool UnregisterAssociations(bool machine, bool keepFolderOpener = false)
        {
            var root = RootFor(machine);
            bool ok = true;

            // Before the folder verb goes, put back what opened folders before. A default naming
            // a missing verb falls back to Explorer, as Windows' own "none" does, but whatever the
            // user had before KillerShell would never come back (FolderOpenerSetting.cs).
            if (!keepFolderOpener)
                try { FolderOpenerSetting().TurnOff(); } catch { ok = false; }

            ok &= RemoveAssociationKeys(root);

            try { SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero); } catch { }
            return ok;
        }

        /// <summary>
        /// Deletes what registration wrote under <paramref name="root"/>. Creating a value or verb
        /// also creates the keys above it (the extension and its OpenWithProgids, a class and its
        /// shell key), so once ours is gone each of those is deleted when it is empty, and only then:
        /// a key that still holds another program's value or subkey stays.
        /// </summary>
        internal static bool RemoveAssociationKeys(RegistryKey root)
        {
            bool ok = true;

            foreach (var kind in FileKinds) ok &= Kill(root, @"Software\Classes\" + kind.ProgId);

            foreach (string ext in TextExtensions)
            {
                try
                {
                    // All of them, because older versions put the one for text on every type.
                    using (var k = root.OpenSubKey(@"Software\Classes\" + ext + @"\OpenWithProgids", writable: true))
                        foreach (var kind in FileKinds) k?.DeleteValue(kind.ProgId, throwOnMissingValue: false);
                    PruneIfEmpty(root, @"Software\Classes\" + ext + @"\OpenWithProgids");
                    PruneIfEmpty(root, @"Software\Classes\" + ext);
                }
                catch { ok = false; }
            }

            foreach (var (_, shellProgId) in EditOnlyExtensions)
            {
                ok &= Kill(root, @"Software\Classes\" + shellProgId + @"\shell\" + VerbEdit);
                PruneIfEmpty(root, @"Software\Classes\" + shellProgId + @"\shell");
                PruneIfEmpty(root, @"Software\Classes\" + shellProgId);
            }

            // Background before Directory: it sits inside it.
            foreach (string owner in new[] { @"Directory\Background", "Directory", "Drive" })
            {
                ok &= Kill(root, @"Software\Classes\" + owner + @"\shell\" + VerbOpen);
                ok &= Kill(root, @"Software\Classes\" + owner + @"\shell\" + VerbTerm);
                PruneIfEmpty(root, @"Software\Classes\" + owner + @"\shell");
                PruneIfEmpty(root, @"Software\Classes\" + owner);
            }

            ok &= Kill(root, @"Software\KillerShell\Capabilities");
            // Capabilities may be the only thing registration put under it; the app's own
            // settings and install markers live here too, so it goes only when empty.
            PruneIfEmpty(root, @"Software\KillerShell");

            try
            {
                using var reg = root.OpenSubKey(@"Software\RegisteredApplications", writable: true);
                reg?.DeleteValue(AssocAppName, throwOnMissingValue: false);
            }
            catch { ok = false; }

            return ok;
        }

        /// <summary>Deletes <paramref name="path"/> only when it has no values (the default included)
        /// and no subkeys. Best effort: an empty key is no data of ours, so one that cannot be
        /// opened or deleted does not make the removal fail.</summary>
        private static void PruneIfEmpty(RegistryKey root, string path)
        {
            try
            {
                bool empty;
                using (var key = root.OpenSubKey(path))
                {
                    if (key == null) return;
                    empty = key.ValueCount == 0 && key.SubKeyCount == 0;
                }
                if (empty) root.DeleteSubKey(path, throwOnMissingSubKey: false);
            }
            catch { }
        }

        /// <summary>Delete a subtree, treating "was not there" as success.</summary>
        private static bool Kill(RegistryKey root, string path)
        {
            try { root.DeleteSubKeyTree(path, throwOnMissingSubKey: false); return true; }
            catch { return false; }
        }
    }
}
