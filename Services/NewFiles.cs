using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>A kind of file the New menu can make: a copy of a template, or a few first bytes, or nothing at all.</summary>
    internal sealed record NewFileType(string Extension, string Name, byte[] Data, string? Template = null);

    /// <summary>One ShellNew key, as a program registered it. <paramref name="OwnClass"/> is the class it sits under, if any.</summary>
    internal sealed record ShellNewKey(string Extension, string? OwnClass, string DefaultClass, IReadOnlyDictionary<string, object> Values);

    /// <summary>Where a new shortcut goes, and the file name it gets.</summary>
    internal sealed record ShortcutAim(string Target, string Arguments, string Name);

    /// <summary>
    /// The files a folder's New menu makes. Windows keeps the kinds other programs add under ShellNew in the registry. The ones that
    /// run a program or code of their own to make the file are left out.
    /// </summary>
    internal static class NewFiles
    {
        // These are on the menu already, or aren't files anyone starts from a menu.
        private static readonly HashSet<string> Own = new([".txt", ".zip", ".lnk", ".url", ".library-ms"], StringComparer.OrdinalIgnoreCase);

        private static volatile IReadOnlyList<NewFileType> _registered = [];
        private static int _reading;
        private static DateTime _readAt;

        /// <summary>What other programs added, as last read. Reading takes about half a second, so it is done in the background.</summary>
        internal static IReadOnlyList<NewFileType> Registered => _registered;

        /// <summary>Reads them again in the background, at most once a minute.</summary>
        internal static void Refresh()
        {
            if (DateTime.UtcNow - _readAt < TimeSpan.FromMinutes(1) || Interlocked.Exchange(ref _reading, 1) == 1) return;
            _readAt = DateTime.UtcNow;
            Task.Run(() =>
            {
                try { _registered = Offer(Read(), extension => ShellTypeNames.For("file" + extension, false), TemplateFolders()); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException) { }
                finally { Interlocked.Exchange(ref _reading, 0); }
            });
        }

        internal static NewFileType Text(string name) => new(".txt", name, []);

        internal static NewFileType Zip(string name) => new(".zip", name, [0x50, 0x4B, 5, 6, .. new byte[18]]);   // an archive with nothing in it

        internal static List<NewFileType> Offer(IEnumerable<ShellNewKey> keys, Func<string, string> nameOf, IReadOnlyList<string> templateFolders)
        {
            var types = new List<NewFileType>();
            foreach (var group in keys.Where(key => !Own.Contains(key.Extension)).GroupBy(key => key.Extension, StringComparer.OrdinalIgnoreCase))
            {
                // Windows reads the extension's own key, then the one under the class the extension belongs to now.
                var type = group.Where(key => key.OwnClass == null || string.Equals(key.OwnClass, key.DefaultClass, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(key => key.OwnClass != null)
                    .Select(key => TypeOf(key, nameOf, templateFolders)).FirstOrDefault(made => made != null);
                if (type != null) types.Add(type);
            }
            return [.. types.OrderBy(type => type.Name, StringComparer.CurrentCultureIgnoreCase)];
        }

        private static NewFileType? TypeOf(ShellNewKey key, Func<string, string> nameOf, IReadOnlyList<string> templateFolders)
        {
            if (key.Values.ContainsKey("Command") || key.Values.ContainsKey("Handler")) return null;
            string name = nameOf(key.Extension);
            if (name.Length == 0) return null;
            if (key.Values.TryGetValue("FileName", out var file) && TemplateAt(file as string, templateFolders) is { } template) return new(key.Extension, name, [], template);
            if (key.Values.TryGetValue("Data", out var data) && (data as byte[] ?? (data is string text ? Encoding.Default.GetBytes(text) : null)) is { } bytes)
                return new(key.Extension, name, bytes);
            return key.Values.ContainsKey("NullFile") ? new(key.Extension, name, []) : null;
        }

        private static string? TemplateAt(string? file, IReadOnlyList<string> folders)
        {
            if (string.IsNullOrWhiteSpace(file) || file!.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            string path = Environment.ExpandEnvironmentVariables(file);
            if (ShortcutTarget.IsRemote(path)) return null;
            return Path.IsPathRooted(path) ? (File.Exists(path) ? path : null) : folders.Select(folder => Path.Combine(folder, path)).FirstOrDefault(File.Exists);
        }

        private static string[] TemplateFolders() =>
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "ShellNew"),
            Environment.GetFolderPath(Environment.SpecialFolder.Templates),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonTemplates),
        ];

        private static List<ShellNewKey> Read()
        {
            var keys = new List<ShellNewKey>();
            foreach (string extension in Registry.ClassesRoot.GetSubKeyNames())
            {
                if (extension.Length < 2 || extension[0] != '.') continue;
                try
                {
                    using var key = Registry.ClassesRoot.OpenSubKey(extension);
                    if (key == null) continue;
                    string owner = key.GetValue("") as string ?? "";
                    Add(null, "ShellNew");
                    if (owner.Length > 0) Add(owner, owner + @"\ShellNew");

                    void Add(string? ownClass, string path)
                    {
                        using var found = key.OpenSubKey(path);
                        if (found != null)
                            keys.Add(new(extension, ownClass, owner, found.GetValueNames().ToDictionary(name => name, name => found.GetValue(name) ?? "", StringComparer.OrdinalIgnoreCase)));
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException) { }   // one unreadable key
            }
            return keys;
        }

        /// <summary>The name itself, or the first numbered one that is free.</summary>
        internal static string FreeName(string folder, string name)
        {
            string path = Path.Combine(folder, name);
            return File.Exists(path) || Directory.Exists(path) ? Path.GetFileName(FileOps.UniqueName(path)) : name;
        }

        /// <summary>Makes the file. Returns null, or why it couldn't. Never writes over one that is there.</summary>
        internal static string? Make(NewFileType type, string path)
            => Try(path, () =>
            {
                byte[] data = type.Template == null ? type.Data : File.ReadAllBytes(type.Template);
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                file.Write(data, 0, data.Length);
            });

        /// <summary>
        /// What a typed location means: a file or folder, a program with or without arguments, or a web address. Null when nothing is there.
        /// </summary>
        internal static ShortcutAim? Aim(string typed)
        {
            typed = typed.Trim();
            if (typed.Length == 0) return null;
            try
            {
                var (file, arguments) = RunDialog.Parse(typed, path => path.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Path.IsPathRooted(path) && (File.Exists(path) || Directory.Exists(path)));
                file = file.Trim('"');
                if (Uri.TryCreate(typed, UriKind.Absolute, out var address) && !address.IsFile)
                    return new(address.AbsoluteUri, "", (address.Host.Length > 0 ? address.Host : address.Scheme) + ".url");
                string? target = Path.IsPathRooted(file) ? (File.Exists(file) || Directory.Exists(file) ? Path.GetFullPath(file) : null) : OnPath(file);
                if (target == null) return null;
                if (target.Length > 3) target = target.TrimEnd('\\');
                string name = Directory.Exists(target) ? Path.GetFileName(target) : Path.GetFileNameWithoutExtension(target);
                return new(target, arguments, (name.Length > 0 ? name : target.Substring(0, 1)) + ".lnk");   // a drive has no name of its own
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        }

        private static string? OnPath(string program)
        {
            if (program.IndexOfAny(['\\', '/', ':']) >= 0) return null;
            var folders = new[] { Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.Windows) }
                .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split([';'], StringSplitOptions.RemoveEmptyEntries).Where(folder => folder.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Path.IsPathRooted(folder)));
            string[] names = Path.HasExtension(program) ? [program] : [program + ".exe", program + ".com", program + ".cmd", program + ".bat"];
            return folders.SelectMany(folder => names.Select(name => Path.Combine(folder, name))).FirstOrDefault(File.Exists);
        }

        internal static string? MakeShortcut(ShortcutAim aim, string path)
        {
            if (aim.Name.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
                return Make(new(".url", "", Encoding.ASCII.GetBytes("[InternetShortcut]\r\nURL=" + aim.Target + "\r\n")), path);
            return File.Exists(path) || Directory.Exists(path) ? "already exists" : Try(path, () => ShortcutTarget.Create(path, aim.Target, aim.Arguments));
        }

        private static string? Try(string path, Action make)
        {
            try { make(); return null; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or System.Runtime.InteropServices.COMException) { return error.Message; }
        }
    }
}
