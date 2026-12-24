using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>An app that says it can open a type. Page is where Windows' own settings let the user choose it.</summary>
    internal sealed record AppChoice(string Name, string Class, string Page);

    /// <summary>The app Windows opens a kind of file or link with, and the others it could. No name means none was chosen.
    /// A Store app has an ID, and often no file.</summary>
    internal sealed record DefaultApp(string Type, string Name, string File = "", IReadOnlyList<AppChoice>? Others = null, string AppId = "");

    /// <summary>
    /// Reads the app for each common type. Since Windows 10 no program may set one, so a choice opens Windows Settings on
    /// the app picked, with the link Microsoft documents for it, and the user finishes there.
    /// </summary>
    internal static class DefaultApps
    {
        private const int IsProtocol = 0x1000, Executable = 2, FriendlyName = 4, ClassName = 20, AppUserModelId = 21;

        internal static readonly string[] Types = ["http", "mailto", ".htm", ".pdf", ".jpg", ".png", ".mp3", ".mp4", ".txt", ".zip"];

        internal static IReadOnlyList<DefaultApp> Read()
        {
            var registered = Registered();
            return [.. Types.Select(type =>
            {
                string name = For(type), current = Ask(type, ClassName);
                return new DefaultApp(type, name, name.Length == 0 ? "" : Ask(type, Executable),
                    [.. registered[type].Where(app => app.Class != current && app.Name != name).GroupBy(app => app.Name).Select(same => same.First())
                        .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)], name.Length == 0 ? "" : Ask(type, AppUserModelId));
            })];
        }

        /// <summary>The app for a file type, such as ".pdf", or for a kind of link, such as "http".</summary>
        internal static string For(string type)
            // With none chosen Windows answers with the program that asks which to use.
            => Path.GetFileName(Ask(type, Executable)).Equals("OpenWith.exe", StringComparison.OrdinalIgnoreCase) ? "" : Ask(type, FriendlyName);

        /// <summary>The registry entry Windows opens a type with, or nothing when none was chosen.</summary>
        internal static string EntryFor(string type) => Ask(type, ClassName);

        /// <summary>The page in Windows Settings for one app, by the name it registered or by its app ID.</summary>
        internal static string PageFor(string name, string appId, bool everyone)
            => "ms-settings:defaultapps?" + (appId.Length > 0 ? "registeredAUMID=" + Uri.EscapeDataString(appId)
                : (everyone ? "registeredAppMachine=" : "registeredAppUser=") + Uri.EscapeDataString(name));

        private static ILookup<string, AppChoice> Registered()
        {
            var found = new List<(string Type, AppChoice App)>();
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                    using var all = root.OpenSubKey(@"Software\RegisteredApplications");
                    foreach (string name in all?.GetValueNames() ?? [])
                        if (all!.GetValue(name) is string path) Add(found, root, name, path, hive == RegistryHive.LocalMachine);
                }
                catch (Exception error) when (error is SecurityException or UnauthorizedAccessException or IOException) { /* closed to this account */ }
            return found.ToLookup(one => one.Type, one => one.App);
        }

        private static void Add(List<(string, AppChoice)> found, RegistryKey root, string name, string path, bool everyone)
        {
            try
            {
                using var app = root.OpenSubKey(path);
                if (app == null) return;   // uninstalled, and left its name behind
                string? shown = null;
                foreach (string type in Types)
                {
                    using var types = app.OpenSubKey(type[0] == '.' ? "FileAssociations" : "URLAssociations");
                    if (types?.GetValue(type) is not string { Length: > 0 } progId) continue;
                    shown ??= Plain(app.GetValue("ApplicationName") as string) is { Length: > 0 } own ? own : name;
                    using var appClass = Registry.ClassesRoot.OpenSubKey(progId + @"\Application");
                    found.Add((type, new AppChoice(shown, progId, PageFor(name, appClass?.GetValue("AppUserModelID") as string ?? "", everyone))));
                }
            }
            catch (Exception error) when (error is SecurityException or UnauthorizedAccessException or IOException) { /* closed to this account */ }
        }

        // A name that starts with @ is in a file or a Store app's package, in the language Windows is in.
        private static string? Plain(string? name)
        {
            if (name is not ['@', ..]) return name;
            var plain = new StringBuilder(512);
            return SHLoadIndirectString(name, plain, plain.Capacity, IntPtr.Zero) == 0 ? plain.ToString() : null;
        }

        private static string Ask(string type, int what)
        {
            var answer = new StringBuilder(1024);
            int length = answer.Capacity;
            return AssocQueryString(type[0] == '.' ? 0 : IsProtocol, what, type, null, answer, ref length) == 0 ? answer.ToString() : "";
        }

        [DllImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", CharSet = CharSet.Unicode)]
        private static extern int AssocQueryString(int flags, int what, string association, string? extra, StringBuilder result, ref int length);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int SHLoadIndirectString(string source, StringBuilder result, int length, IntPtr reserved);
    }
}
