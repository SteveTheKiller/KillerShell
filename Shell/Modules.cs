using System;
using System.IO;
using System.Reflection;

// KillerPivot and KillerScripts, shipped inside the exe. Partial of MainWindow.
//
// Both are embedded resources (see the csproj) rather than files beside the app: KillerShell is
// one portable exe, and a user who copies it to a USB stick and runs it on a customer's machine
// gets the modules too, with no install, no PSGallery and no internet. That is the whole point -
// the machines these are most useful on are the ones you cannot install anything on.
//
// They are unpacked to LocalAppData rather than run from memory because PowerShell resolves
// modules by PATH: a module has to exist as a directory with a manifest in it before
// Import-Module or auto-loading can find it. The folder is stamped with the app version, so a
// KillerShell upgrade re-writes the modules instead of leaving an old copy in place forever.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        private static readonly string[] BundledModules = ["KillerPivot", "KillerScripts"];

        private static bool _modulesReady;

        /// <summary>
        /// Unpack the bundled modules and put them on PSModulePath. Called before the first
        /// shell starts, not at launch: most sessions never open a terminal, and this touches
        /// the disk.
        /// </summary>
        /// <remarks>
        /// PSModulePath is set on THIS process, and the pty child inherits our environment block
        /// (ConPty passes lpEnvironment as null), so every shell opened from here inherits it.
        /// It is placed first here by BundledModulePath and moved to the front again (never
        /// duplicated) inside PowerShell by PromptArgs, because PowerShell 7 inserts its standard module folders at startup. The bundled
        /// copies take precedence over installed gallery copies in each terminal session.
        /// </remarks>
        internal static void EnsureBundledModules()
        {
            if (_modulesReady) return;
            _modulesReady = true;      // set first: a failure here must not retry on every tab

            try
            {
                string current = Environment.GetEnvironmentVariable("PSModulePath") ?? string.Empty;
                string? root = ModulesRoot(IsElevated);
                if (root == null)
                {
                    // Elevated with no admin-only folder: run without the bundled modules
                    // rather than from a folder a medium process can write.
                    Environment.SetEnvironmentVariable("PSModulePath", ElevatedModulePath(current));
                    return;
                }
                foreach (var name in BundledModules) Unpack(name, root);

                if (IsElevated) current = ElevatedModulePath(current);
                Environment.SetEnvironmentVariable("PSModulePath",
                    Services.BundledModulePath.WithBundledFirst(current, root));
            }
            catch
            {
                // A locked or unwritable LocalAppData is not worth failing a shell over. The
                // terminal still opens; the modules are simply not there.
            }
        }

        /// <summary>
        /// Version-stamped so an upgrade lands its own copy. Without the stamp a module fixed in
        /// a later KillerShell would never replace the one unpacked by an earlier one, because
        /// the check below is "does the folder exist".
        /// </summary>
        private static string UserModulesRoot() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KillerShell", "Modules", AppVersion());

        /// <summary>
        /// Where an elevated KillerShell keeps its own copies: %ProgramData%\KillerShell\Elevated,
        /// accepted only when every level is admin-only. Tests point it elsewhere so they never
        /// touch the real %ProgramData%.
        /// </summary>
        internal static string? ElevatedBase { get; set; }

        internal static string? ElevatedFolder(params string[] parts)
        {
            string baseDir = ElevatedBase ?? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var all = new string[parts.Length + 2];
            all[0] = "KillerShell"; all[1] = "Elevated";
            Array.Copy(parts, 0, all, 2, parts.Length);
            return Services.AdminOnlyFolder.Ensure(baseDir, all);
        }

        /// <summary>
        /// The user's LocalAppData copy unelevated. Elevated, an admin-only copy, or null when
        /// none can be made: a medium process can edit anything under LocalAppData, and an
        /// elevated shell that imported it would run that code as admin.
        /// </summary>
        internal static string? ModulesRoot(bool elevated) =>
            elevated ? ElevatedFolder("Modules", AppVersion()) : UserModulesRoot();

        /// <summary>PSModulePath with every per-user KillerShell module folder removed.</summary>
        internal static string ElevatedModulePath(string current)
        {
            string family = Path.GetDirectoryName(UserModulesRoot())!.TrimEnd('\\', '/');
            var keep = new System.Collections.Generic.List<string>();
            foreach (string entry in (current ?? string.Empty).Split(';'))
            {
                string e = entry.Trim().TrimEnd('\\', '/');
                if (e.Length == 0) continue;
                if (e.StartsWith(family, StringComparison.OrdinalIgnoreCase)) continue;
                keep.Add(entry);
            }
            return string.Join(";", keep);
        }

        private static string AppVersion() =>
            Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0";

        internal static void UnpackModule(string module, string root) => Unpack(module, root);

        private static void Unpack(string module, string root)
        {
            string dir = Path.Combine(root, module);

            // Every file is compared with the copy inside the exe and rewritten when it differs.
            // There is no "already unpacked" marker to trust: a marker says nothing about
            // whether the files beside it were edited since.
            Directory.CreateDirectory(dir);

            var asm = Assembly.GetExecutingAssembly();
            string prefix = asm.GetName().Name + ".Modules." + module + ".";

            foreach (var res in asm.GetManifestResourceNames())
            {
                if (!res.StartsWith(prefix, StringComparison.Ordinal)) continue;

                // Resource names flatten the path and there are no subfolders in either module,
                // so what is left after the prefix IS the file name, dot and all.
                string file = res[prefix.Length..];

                using var src = asm.GetManifestResourceStream(res);
                if (src == null) continue;

                // Written to a temp name and moved into place, so an interrupted write cannot
                // leave a truncated .psd1 that the check above would then accept as complete.
                string target = Path.Combine(dir, file);
                string temp   = target + ".tmp";

                byte[] shipped;
                using (var ms = new MemoryStream()) { src.CopyTo(ms); shipped = ms.ToArray(); }
                if (File.Exists(target) && SameBytes(File.ReadAllBytes(target), shipped)) continue;

                File.WriteAllBytes(temp, shipped);
                if (File.Exists(target)) File.Delete(target);
                File.Move(temp, target);
            }

            // Left by earlier versions; nothing reads it any more.
            try { File.Delete(Path.Combine(dir, ".unpacked")); } catch { }
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
