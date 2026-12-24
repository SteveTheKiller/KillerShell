using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Xml;
using System.Xml.Linq;
using KillerShell.Shell;
using Microsoft.Win32;

// The PCs and servers someone saved on the Remote connections page, and what is started for them.
//
// What is saved here ends up in the arguments of ssh.exe and mstsc.exe, and both have options that start other
// programs (ssh -oProxyCommand=...). So an address, a user name and a port may only have characters that can't be
// an option, end one or start another, and that is checked when an entry is saved and again before each start,
// because any program of the same account can write to the registry in between. Nothing goes through a command
// shell, and no password is ever asked for, kept or written down.
namespace KillerShell.Services
{
    internal enum RemoteKind { Desktop, Ssh }

    /// <summary>How a Remote Desktop opens.</summary>
    internal enum RemoteView { Full, AllMonitors, Window }

    /// <summary>The part of an entry that can't be used as it is.</summary>
    internal enum RemoteField { None, Name, Address, Port, User, Group }

    internal sealed record RemoteConnection
    {
        /// <summary>Random and never used again, so an old session or pin can't open another server.</summary>
        public string Id { get; init; } = Guid.NewGuid().ToString("N");
        public string Name { get; init; } = string.Empty;
        public RemoteKind Kind { get; init; }
        public string Address { get; init; } = string.Empty;

        /// <summary>0 for the usual one of its kind.</summary>
        public int Port { get; init; }

        /// <summary>For SSH only. Windows' Remote Desktop can't be given one and remembers the last one itself.</summary>
        public string User { get; init; } = string.Empty;
        public string Group { get; init; } = string.Empty;
        public RemoteView View { get; init; }

        public string Title => Name.Length > 0 ? Name : Address;

        /// <summary>Where it goes, for the eye: user@address:port, with the parts that were filled in.</summary>
        public string Place => (Kind == RemoteKind.Ssh && User.Length > 0 ? User + "@" : string.Empty)
            + (Port <= 0 ? Address : (Address.IndexOf(':') >= 0 ? "[" + Address + "]" : Address) + ":" + Port.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>A program by its full path, and all of its arguments.</summary>
    internal sealed record RemoteStart(string Program, string Arguments);

    /// <remarks>Every KillerShell window is a process of its own, so nothing is kept here: each call reads the list again.</remarks>
    internal sealed class RemoteConnections(Func<string?> read, Action<string> write, bool madeUp = false)
    {
        internal const string Setting = "RemoteConnections";
        internal const int LongestText = 100, LongestAddress = 253, LongestUser = 104;

        private static readonly RemoteConnections Real = new(() => ThemeManager.GetSetting(Setting), value => ThemeManager.SetSetting(Setting, value));
        private static readonly Lazy<RemoteConnections> MadeUp = new(Demo);

        /// <summary>The account's own list, and in demo mode the made up one.</summary>
        internal static RemoteConnections Shared => MainWindow.DemoMode ? MadeUp.Value : Real;

        // ═══════════════════════════════════════════════════════════
        //  THE LIST
        // ═══════════════════════════════════════════════════════════
        internal List<RemoteConnection> Load() => Deserialize(read());

        internal RemoteConnection? Find(string id) => Load().FirstOrDefault(entry => entry.Id == id);

        /// <summary>Adds an entry or replaces the one with its number. Saves nothing when a part of it can't be used, and says which.</summary>
        internal RemoteField Put(RemoteConnection entry)
        {
            entry = entry with
            {
                Name = entry.Name.Trim(' '), Address = entry.Address.Trim(' '), Group = entry.Group.Trim(' '),
                User = entry.Kind == RemoteKind.Ssh ? entry.User.Trim(' ') : string.Empty,
            };
            var problem = Problem(entry);
            if (problem != RemoteField.None) return problem;
            var entries = Load();
            int at = entries.FindIndex(one => one.Id == entry.Id);
            if (at < 0) entries.Add(entry);
            else entries[at] = entry;
            write(Serialize(entries));
            return RemoteField.None;
        }

        internal void Remove(string id)
        {
            var entries = Load();
            if (entries.RemoveAll(entry => entry.Id == id) > 0) write(Serialize(entries));
        }

        /// <summary>The ones without a group first, then group by group, by name.</summary>
        internal static IEnumerable<RemoteConnection> Sorted(IEnumerable<RemoteConnection> entries)
            => entries.OrderBy(entry => entry.Group.Length > 0)
                      .ThenBy(entry => entry.Group, StringComparer.CurrentCultureIgnoreCase)
                      .ThenBy(entry => entry.Title, StringComparer.CurrentCultureIgnoreCase);

        /// <summary>Whether every word is somewhere in the entry.</summary>
        internal static bool Matches(RemoteConnection entry, string words)
        {
            string port = entry.Port > 0 ? entry.Port.ToString(CultureInfo.InvariantCulture) : string.Empty;
            string[] parts = [entry.Name, entry.Address, port, entry.User, entry.Group];
            return words.Split([' '], StringSplitOptions.RemoveEmptyEntries)
                        .All(word => parts.Any(part => part.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0));
        }

        // ═══════════════════════════════════════════════════════════
        //  WHAT MAY BE IN AN ENTRY
        // ═══════════════════════════════════════════════════════════
        internal static RemoteField Problem(RemoteConnection entry)
            => !IsText(entry.Name) ? RemoteField.Name
             : !IsAddress(entry.Address) ? RemoteField.Address
             : entry.Port is < 0 or > 65535 ? RemoteField.Port
             : entry.Kind == RemoteKind.Ssh && entry.User.Length > 0 && !IsUser(entry.User) ? RemoteField.User
             : !IsText(entry.Group) ? RemoteField.Group
             : RemoteField.None;

        /// <summary>A port as someone types it. Nothing means the usual one, which is 0 here.</summary>
        internal static bool TryPort(string typed, out int port)
        {
            port = 0;
            typed = typed.Trim(' ');
            if (typed.Length == 0) return true;
            if (typed.Length > 5 || !typed.All(IsDigit)) return false;
            int number = int.Parse(typed, NumberStyles.None, CultureInfo.InvariantCulture);
            if (number is < 1 or > 65535) return false;
            port = number;
            return true;
        }

        // Spelled out, because char.IsLetterOrDigit takes the letters and digits of every alphabet.
        private static bool IsDigit(char c) => c is >= '0' and <= '9';
        private static bool IsWord(char c) => IsDigit(c) || c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or '_';

        /// <summary>A computer's name, an IPv4 address or an IPv6 address without brackets.</summary>
        private static bool IsAddress(string address)
        {
            if (address.Length is 0 or > LongestAddress) return false;
            if (address.IndexOf(':') < 0) return IsWord(address[0]) && address.All(c => IsWord(c) || c is '.' or '-');
            return address.All(c => IsDigit(c) || c is (>= 'a' and <= 'f') or (>= 'A' and <= 'F') or ':' or '.')
                && IPAddress.TryParse(address, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetworkV6;
        }

        /// <summary>A name, DOMAIN\name or name@domain. A backslash at the end would run into what follows it.</summary>
        private static bool IsUser(string user)
            => user.Length <= LongestUser && IsWord(user[0]) && user[user.Length - 1] != '\\'
            && user.All(c => IsWord(c) || c is '.' or '-' or '+' or '@' or '\\');

        /// <summary>A name or a group is only ever shown, so any alphabet will do, but nothing that breaks the line or turns the
        /// text around it.</summary>
        private static bool IsText(string text)
            => text.Length <= LongestText && !text.Any(c => char.IsControl(c)
                || c is '\u2028' or '\u2029' or '\u061C' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069'));

        // ═══════════════════════════════════════════════════════════
        //  WHAT IS STARTED
        // ═══════════════════════════════════════════════════════════
        /// <summary>Windows' own program for a kind of connection, by its full path.</summary>
        internal static string Program(RemoteKind kind) => kind == RemoteKind.Ssh
            ? Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh.exe")
            : Path.Combine(Environment.SystemDirectory, "mstsc.exe");

        /// <summary>Whether a program is there. Windows' OpenSSH Client can be removed, and so can Remote Desktop Connection.</summary>
        internal static Func<string, bool> Installed { get; set; } = File.Exists;

        /// <summary>The key of the text that says why an entry can't be connected to, or null when it can.</summary>
        internal static string? Trouble(RemoteConnection? entry)
            => entry == null ? "Str_Remote_Gone"
             : Problem(entry) != RemoteField.None ? "Str_Remote_Unusable"
             : Installed(Program(entry.Kind)) ? null
             : entry.Kind == RemoteKind.Ssh ? "Str_Remote_NoSsh" : "Str_Remote_NoDesktop";

        /// <summary>What connects to a saved entry. Null when there is none with this number, when a part of it can't be used,
        /// and for the made up ones.</summary>
        /// <param name="wide">The work area of the screen it opens on, in pixels, for a Remote Desktop in a window.</param>
        internal RemoteStart? Command(string id, int wide, int high)
        {
            if (madeUp || Find(id) is not { } entry || Problem(entry) != RemoteField.None) return null;
            string port = entry.Port > 0 ? entry.Port.ToString(CultureInfo.InvariantCulture) : string.Empty;
            if (entry.Kind == RemoteKind.Ssh)
                return new(Program(entry.Kind), (port.Length > 0 ? "-p " + port + " " : string.Empty)
                    + (entry.User.Length > 0 ? "-l " + entry.User + " " : string.Empty) + "-- " + entry.Address);

            string server = (entry.Address.IndexOf(':') >= 0 ? "[" + entry.Address + "]" : entry.Address) + (port.Length > 0 ? ":" + port : string.Empty);
            return new(Program(entry.Kind), "/v:" + server + entry.View switch
            {
                RemoteView.AllMonitors => " /f /multimon",
                RemoteView.Window => string.Format(CultureInfo.InvariantCulture, " /w:{0} /h:{1}", Side(wide, 800), Side(high, 600)),
                _ => " /f",
            });
        }

        // Four fifths of the screen, in steps of 4 pixels. 8192 is the most that Remote Desktop takes.
        private static int Side(int room, int least) => Math.Min(8192, Math.Max(least, room / 5 * 4));

        // ═══════════════════════════════════════════════════════════
        //  STORAGE
        // ═══════════════════════════════════════════════════════════
        internal static string Serialize(IEnumerable<RemoteConnection> entries)
            => new XElement("connections", entries.Select(entry => new XElement("connection",
                new XAttribute("id", entry.Id), new XAttribute("name", entry.Name), new XAttribute("kind", entry.Kind),
                new XAttribute("address", entry.Address), new XAttribute("port", entry.Port), new XAttribute("user", entry.User),
                new XAttribute("group", entry.Group), new XAttribute("view", entry.View)))).ToString(SaveOptions.DisableFormatting);

        // An entry with a part that can't be used stays in the list, where it can be seen, changed and removed. It just doesn't start.
        private static List<RemoteConnection> Deserialize(string? xml)
        {
            var entries = new List<RemoteConnection>();
            if (string.IsNullOrEmpty(xml)) return entries;
            try
            {
                using var text = new StringReader(xml);
                using var reader = XmlReader.Create(text, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                foreach (var node in XElement.Load(reader).Elements("connection"))
                {
                    string Text(string name) => (string?)node.Attribute(name) ?? string.Empty;
                    string id = Text("id"), port = Text("port");
                    // The number goes into the arguments of another KillerShell window, so nothing but a number gets in.
                    if (id.Length != 32 || !Guid.TryParseExact(id, "N", out _) || entries.Any(entry => entry.Id == id) || !TryName(Text("kind"), out RemoteKind kind)) continue;
                    entries.Add(new()
                    {
                        Id = id, Name = Text("name"), Kind = kind, Address = Text("address"), User = Text("user"), Group = Text("group"),
                        Port = port is "" or "0" ? 0 : TryPort(port, out int number) ? number : -1,
                        View = TryName(Text("view"), out RemoteView view) ? view : RemoteView.Full,
                    });
                }
            }
            catch (XmlException) { }
            return entries;
        }

        // Enum.TryParse takes any number as well.
        private static bool TryName<T>(string name, out T value) where T : struct
            => Enum.TryParse(name, out value) && Enum.GetName(typeof(T), value) == name;

        // ═══════════════════════════════════════════════════════════
        //  UNINSTALL
        // ═══════════════════════════════════════════════════════════
        /// <summary>Whether this process should take the list with it after an uninstall. It is the one that the account asked, not the
        /// elevated copy started by it, which may be an administrator's.</summary>
        internal static bool GoWith(int result, string[] arguments) => result == 0 && arguments.Length == 1;

        /// <summary>Removes the list of this account. Uninstalling a copy for all users leaves its other settings, and what other
        /// accounts have.</summary>
        internal static void Forget(RegistryKey? settings) => settings?.DeleteValue(Setting, throwOnMissingValue: false);

        // ═══════════════════════════════════════════════════════════
        //  DEMO
        // ═══════════════════════════════════════════════════════════
        /// <summary>Made up connections for pictures. They live in memory, and none of them starts anything.</summary>
        internal static RemoteConnections Demo()
        {
            string saved = Serialize(
            [
                new() { Name = "Front desk", Address = "fairview-pc07" },
                new() { Name = "Domain controller", Address = "fairview-dc01", Group = "Fairview" },
                new() { Name = "File server", Address = "10.20.4.12", Port = 3390, Group = "Fairview", View = RemoteView.Window },
                new() { Name = "Web server", Kind = RemoteKind.Ssh, Address = "10.20.4.10", User = "deploy", Group = "Fairview" },
                new() { Name = "Backup", Kind = RemoteKind.Ssh, Address = "backup.lab.example", Port = 2222, User = "demo", Group = "Lab" },
            ]);
            return new(() => saved, value => saved = value, madeUp: true);
        }
    }
}
