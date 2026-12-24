using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Windows;
using KillerShell.Shell;
using Microsoft.Win32;

// What the Remote connections page can import: the PCs that Remote Desktop remembers, .rdp files, and the hosts of an SSH config.
//
// All three are only read, and only when someone asks for it. What is found is a list to choose from, and it goes through the
// same checks as an entry that is typed (Services/RemoteConnections.cs). The user names beside Remote Desktop's history and in
// its files are never looked at. The SSH config is read as text, because having ssh.exe interpret it can run commands from it.
namespace KillerShell.Services
{
    /// <param name="LeftOut">How many can't be used.</param>
    internal sealed record RemoteFound(IReadOnlyList<RemoteConnection> Entries, int LeftOut);

    /// <summary>Where an import looks. The demo mode and the tests have made up ones.</summary>
    internal sealed record RemoteSources(Func<RemoteFound> Desktop, Func<RemoteFound> Ssh, Func<Window?, IReadOnlyList<string>> Pick)
    {
        internal static RemoteSources Shared => MainWindow.DemoMode ? Demo : Real;

        private static readonly RemoteSources Real = new(
            () =>
            {
                using var client = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Terminal Server Client");
                return RemoteImport.FromHistory(client);
            },
            () => RemoteImport.FromConfig(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh", "config")),
            owner =>
            {
                var picker = new Controls.FileDialog(Controls.FileDialogMode.Open)
                {
                    Title = MainWindow.LocStatic("Str_Remote_Import"), Multiselect = true,
                    Filter = string.Format(MainWindow.LocStatic("Str_FD_FilesOfType"), "RDP") + "|*" + RemoteConnections.Ending,
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                };
                return picker.ShowDialog(owner) == true ? picker.FileNames : [];
            });

        internal static readonly RemoteSources Demo = new(
            () => new([new() { Address = "fairview-pc08" }, new() { Address = "fairview-pc12" }, new() { Address = "10.20.4.30", Port = 3390 }], 0),
            () => new([new() { Kind = RemoteKind.Ssh, Address = "web02" }, new() { Kind = RemoteKind.Ssh, Address = "db01.lab.example" }], 0),
            _ => []);
    }

    internal static class RemoteImport
    {
        private const int Largest = 1 << 20;

        // ═══════════════════════════════════════════════════════════
        //  REMOTE DESKTOP'S HISTORY
        // ═══════════════════════════════════════════════════════════
        /// <summary>The PCs that Remote Desktop remembers for this account, the last one first. Its Computer box is the MRU values of
        /// "Default", and "Servers" has a key for each PC it ever connected to.</summary>
        internal static RemoteFound FromHistory(RegistryKey? client)
        {
            var found = new Found();
            try
            {
                using var recent = client?.OpenSubKey("Default");
                foreach (string name in (recent?.GetValueNames() ?? []).Where(name => Number(name) >= 0).OrderBy(Number))
                    if (recent?.GetValue(name) is string text) Take(text);
                using var servers = client?.OpenSubKey("Servers");
                // Without the port, so one that is there already is the same PC.
                foreach (string name in servers?.GetSubKeyNames() ?? [])
                    if (!found.Entries.Any(entry => string.Equals(entry.Address, name, StringComparison.OrdinalIgnoreCase))) Take(name);
            }
            catch (Exception error) when (error is IOException or SecurityException or UnauthorizedAccessException) { }
            return found.Result;

            void Take(string text)
            {
                text = text.Trim(' ');
                if (text.Length > 0) found.Take(TrySplit(text, out string address, out int port) ? new() { Address = address, Port = port } : null);
            }

            static int Number(string name)
                => name.StartsWith("MRU", StringComparison.OrdinalIgnoreCase) && int.TryParse(name.Substring(3), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : -1;
        }

        /// <summary>server, server:port, [IPv6], [IPv6]:port or a bare IPv6 address.</summary>
        private static bool TrySplit(string text, out string address, out int port)
        {
            (address, port) = (text, 0);
            string rest = string.Empty;
            int colon = text.IndexOf(':'), closed = text.IndexOf(']');
            if (text[0] == '[')
            {
                if (closed < 0) return false;
                (address, rest) = (text.Substring(1, closed - 1), text.Substring(closed + 1));
            }
            else if (colon >= 0 && colon == text.LastIndexOf(':')) (address, rest) = (text.Substring(0, colon), text.Substring(colon));
            if (rest.Length == 0) return true;
            if (rest[0] != ':' || rest.Length == 1 || !RemoteConnections.TryPort(rest.Substring(1), out port)) return false;
            if (port == RemoteConnections.DesktopPort) port = 0;
            return true;
        }

        // ═══════════════════════════════════════════════════════════
        //  .RDP FILES
        // ═══════════════════════════════════════════════════════════
        /// <summary>An entry for each file that says where to connect to. It keeps only the path, so what is in the file counts, also
        /// after it was changed.</summary>
        internal static RemoteFound FromFiles(IEnumerable<string> paths)
        {
            var found = new Found();
            foreach (string path in paths)
                found.Take(new() { File = path }, () => Lines(path).Any(line => line.StartsWith("full address:s:", StringComparison.OrdinalIgnoreCase) && line.Substring(15).Trim().Length > 0));
            return found.Result;
        }

        // ═══════════════════════════════════════════════════════════
        //  SSH'S CONFIG
        // ═══════════════════════════════════════════════════════════
        /// <summary>The names after each "Host", which ssh.exe is then given as they are, so that all options for them apply. Those with
        /// a wildcard or a "!" are no names. Files brought in with "Include" and "Match" blocks aren't followed.</summary>
        internal static RemoteFound FromConfig(string path)
        {
            var found = new Found();
            foreach (string line in Lines(path))
            {
                var words = Words(line);
                if (words.Count == 0 || !words[0].Equals("Host", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (string name in words.Skip(1))
                    if (name.Length > 0 && name.IndexOfAny(['*', '?', '!']) < 0) found.Take(new() { Kind = RemoteKind.Ssh, Address = name });
            }
            return found.Result;
        }

        /// <summary>A line of the config in parts: the option, which one "=" may follow, and its words, which may be in quotation marks.
        /// A "#" starts a comment.</summary>
        private static List<string> Words(string line)
        {
            var words = new List<string>();
            int at = 0;
            Skip();
            while (at < line.Length && line[at] != '#')
            {
                int first = at;
                if (line[at] == '"')
                {
                    int end = line.IndexOf('"', at + 1);
                    words.Add(end < 0 ? line.Substring(at + 1) : line.Substring(at + 1, end - at - 1));
                    at = end < 0 ? line.Length : end + 1;
                }
                else
                {
                    while (at < line.Length && !char.IsWhiteSpace(line[at]) && (line[at] != '=' || words.Count > 0)) at++;
                    words.Add(line.Substring(first, at - first));
                }
                Skip();
                if (words.Count > 1 || at == line.Length || line[at] != '=') continue;
                at++;
                Skip();
            }
            return words;

            void Skip() { while (at < line.Length && char.IsWhiteSpace(line[at])) at++; }
        }

        // ═══════════════════════════════════════════════════════════
        //  READING
        // ═══════════════════════════════════════════════════════════
        /// <summary>The lines of a small text file, or none when it can't be read.</summary>
        private static string[] Lines(string path)
        {
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (file.Length > Largest) return [];
                // Remote Desktop writes UTF-16 with a mark at the start. What is looked for is plain letters, so anything else will do as UTF-8.
                using var reader = new StreamReader(file, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                return reader.ReadToEnd().Split('\r', '\n');
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException) { return []; }
        }

        /// <summary>What was found so far, each once.</summary>
        private sealed class Found
        {
            private int _leftOut;

            internal List<RemoteConnection> Entries { get; } = [];
            internal RemoteFound Result => new(Entries, _leftOut);

            /// <param name="entry">Null for one that couldn't even be read.</param>
            /// <param name="more">What has to be true as well. Not asked for one that is no use anyway.</param>
            internal void Take(RemoteConnection? entry, Func<bool>? more = null)
            {
                if (entry != null && Entries.Any(one => RemoteConnections.Same(one, entry))) return;
                if (entry == null || RemoteConnections.Problem(entry) != RemoteField.None || more?.Invoke() == false) _leftOut++;
                else Entries.Add(entry);
            }
        }
    }
}
