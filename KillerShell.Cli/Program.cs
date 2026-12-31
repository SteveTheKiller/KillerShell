using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using KillerShell.Models;
using KillerShell.Services;
using Microsoft.Win32;

namespace KillerShell.Cli
{
    internal static class Program
    {
        private const int DefaultLimit = 100;
        private const int MaximumLimit = 500;
        private const int DefaultReadCharacters = 32768;
        private const int MaximumReadCharacters = 65536;
        private const int MaximumEventScan = 20000;
        private const int MaximumScanSeconds = 3600;

        internal static int Main(string[] args)
        {
            args = DropJsonSwitch(args);
            try { Console.OutputEncoding = new UTF8Encoding(false); }
            catch (IOException) { /* A GUI process with redirected output can lack a console handle. */ }
            if (args.Length == 1 && (args[0] == "--version" || args[0] == "-v" || args[0] == "/version" || args[0] == "version"))
            {
                Console.WriteLine(typeof(SearchEngine).Assembly.GetName().Version);
                return 0;
            }
            if (args.Length == 1 && args[0] == "--help")
            {
                PrintUsage();
                return 0;
            }
            if (args.Length == 0)
            {
                PrintUsage();
                return 2;
            }

            try
            {
                switch (args[0])
                {
                    case "search": return Search(args);
                    case "list": return ListDirectory(args);
                    case "info": return FileInfo(args);
                    case "read": return ReadText(args);
                    case "processes": return Processes(args);
                    case "services": return Services(args);
                    case "events": return Events(args);
                    case "registry": return Registry(args);
                    case "drives": return Drives(args);
                    case "hash": return HashFile(args);
                    case "storage": return Storage(args);
                    default:
                        PrintUsage();
                        return 2;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                Console.Error.WriteLine(ex.Message);
                return 2;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }

        // Where each verb's options begin and which of them take a value. The optional --json
        // switch is accepted only where an option can stand, so a path, a pattern or any other
        // option's value that is spelled --json stays what it is.
        private static readonly Dictionary<string, (int Start, string[] ValueOptions)> VerbLayouts = new(StringComparer.Ordinal)
        {
            ["search"] = (2, ["--name", "--content", "--limit", "--csv", "--html", "--max-seconds"]),
            ["list"] = (2, ["--limit"]),
            ["info"] = (2, []),
            ["read"] = (2, ["--max-chars"]),
            ["processes"] = (1, ["--limit", "--filter"]),
            ["services"] = (1, ["--limit", "--filter"]),
            ["events"] = (2, ["--limit", "--filter", "--level"]),
            ["registry"] = (2, ["--limit"]),
            ["drives"] = (1, []),
            ["hash"] = (2, []),
            ["storage"] = (2, ["--limit", "--html", "--max-seconds"]),
        };

        private static string[] DropJsonSwitch(string[] args)
        {
            if (args.Length == 2 && args[1] == "--json"
                && (args[0] == "--version" || args[0] == "-v" || args[0] == "/version" || args[0] == "version" || args[0] == "--help"))
                return new[] { args[0] };
            if (args.Length < 2 || !VerbLayouts.TryGetValue(args[0], out var layout)) return args;
            var kept = new List<string>(args.Length);
            for (int i = 0; i < args.Length; i++)
            {
                if (i >= layout.Start && args[i] == "--json") continue;
                kept.Add(args[i]);
                if (i >= layout.Start && Array.IndexOf(layout.ValueOptions, args[i]) >= 0 && i + 1 < args.Length)
                    kept.Add(args[++i]);
            }
            return kept.ToArray();
        }

        private static int ListDirectory(string[] args)
        {
            if (args.Length < 2) throw new ArgumentException("List needs one directory path");
            string root = Path.GetFullPath(args[1]);
            if (!Directory.Exists(root))
                throw new ArgumentException("List path is not a directory");

            int limit = ReadSingleIntegerOption(args, "--limit", DefaultLimit, 1, MaximumLimit);
            var entries = new DirectoryInfo(root).EnumerateFileSystemInfos()
                .OrderByDescending(item => (item.Attributes & FileAttributes.Directory) != 0)
                .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                .Take(limit + 1)
                .ToList();
            bool limitReached = entries.Count > limit;
            if (limitReached) entries.RemoveAt(entries.Count - 1);

            var output = new StringBuilder("{\"path\":").Append(JsonString(root)).Append(",\"entries\":[");
            bool first = true;
            foreach (var item in entries)
            {
                if (!first) output.Append(',');
                first = false;
                bool isDirectory = (item.Attributes & FileAttributes.Directory) != 0;
                output.Append("{\"name\":").Append(JsonString(item.Name));
                output.Append(",\"path\":").Append(JsonString(item.FullName));
                output.Append(",\"isDirectory\":").Append(isDirectory ? "true" : "false");
                output.Append(",\"sizeBytes\":");
                if (isDirectory) output.Append("null");
                else output.Append(((System.IO.FileInfo)item).Length.ToString(CultureInfo.InvariantCulture));
                output.Append(",\"modifiedUtc\":").Append(JsonString(item.LastWriteTimeUtc.ToString("O", CultureInfo.InvariantCulture)));
                output.Append('}');
            }
            output.Append("],\"limitReached\":").Append(limitReached ? "true" : "false").Append('}');
            Console.WriteLine(output.ToString());
            return 0;
        }

        private static int FileInfo(string[] args)
        {
            if (args.Length != 2)
                throw new ArgumentException("File details accept one path");

            string path = Path.GetFullPath(args[1]);
            bool isDirectory = Directory.Exists(path);
            if (!isDirectory && !File.Exists(path))
                throw new ArgumentException("Path does not exist");

            FileSystemInfo item = isDirectory ? (FileSystemInfo)new DirectoryInfo(path) : new System.IO.FileInfo(path);
            var output = new StringBuilder("{\"name\":").Append(JsonString(item.Name));
            output.Append(",\"path\":").Append(JsonString(item.FullName));
            output.Append(",\"isDirectory\":").Append(isDirectory ? "true" : "false");
            output.Append(",\"sizeBytes\":");
            if (isDirectory) output.Append("null");
            else output.Append(((System.IO.FileInfo)item).Length.ToString(CultureInfo.InvariantCulture));
            output.Append(",\"createdUtc\":").Append(JsonString(item.CreationTimeUtc.ToString("O", CultureInfo.InvariantCulture)));
            output.Append(",\"modifiedUtc\":").Append(JsonString(item.LastWriteTimeUtc.ToString("O", CultureInfo.InvariantCulture)));
            output.Append(",\"attributes\":").Append(JsonString(item.Attributes.ToString())).Append('}');
            Console.WriteLine(output.ToString());
            return 0;
        }

        private static int ReadText(string[] args)
        {
            if (args.Length < 2) throw new ArgumentException("Read needs one file path");
            string path = Path.GetFullPath(args[1]);
            if (!File.Exists(path))
                throw new ArgumentException("Read path is not a file");

            int maximum = ReadSingleIntegerOption(args, "--max-chars", DefaultReadCharacters, 1, MaximumReadCharacters);
            var buffer = new char[maximum + 1];
            int count;
            using (var reader = new StreamReader(path, Encoding.UTF8, true))
                count = reader.ReadBlock(buffer, 0, buffer.Length);
            int keep = Math.Min(count, maximum);
            // Never end on half of a surrogate pair: the lone half is not valid UTF-8 output.
            if (count > maximum && keep > 0 && char.IsHighSurrogate(buffer[keep - 1])) keep--;
            string text = new(buffer, 0, keep);
            if (text.IndexOf('\0') >= 0)
                throw new ArgumentException("File does not appear to contain text");

            var info = new System.IO.FileInfo(path);
            var output = new StringBuilder("{\"path\":").Append(JsonString(path));
            output.Append(",\"sizeBytes\":").Append(info.Length.ToString(CultureInfo.InvariantCulture));
            output.Append(",\"text\":").Append(JsonString(text));
            output.Append(",\"truncated\":").Append(count > maximum ? "true" : "false").Append('}');
            Console.WriteLine(output.ToString());
            return 0;
        }

        private static int Processes(string[] args)
        {
            var options = ParseOptions(args, 1, ["--limit", "--filter"], ["--detail"]);
            int limit = LimitOption(options, DefaultLimit, 1, MaximumLimit);
            bool detail = options.Flags.Contains("--detail");
            string? filter = options.Values.TryGetValue("--filter", out var filterText) ? filterText : null;
            // The WMI read is the slow part, so it runs only with --detail, which adds the extra
            // columns and lets --filter also match the path and command line. Without --detail the
            // filter matches the process name or the exact PID and WMI is never asked.
            var details = new Dictionary<int, (string Name, string CommandLine, string Path, string ParentPid, long? CreatedUtcTicks)>();
            bool detailAvailable = !detail || ProcessListQueryService.TryQueryProcesses(out details);
            var all = Process.GetProcesses().OrderBy(item => item.ProcessName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Id).ToList();
            var rows = new List<Process>();
            foreach (var candidate in all)
            {
                bool keep = rows.Count <= limit && (filter == null
                    || Contains(candidate.ProcessName, filter)
                    || candidate.Id.ToString(CultureInfo.InvariantCulture).Equals(filter, StringComparison.Ordinal)
                    || (detail && details.TryGetValue(candidate.Id, out var info)
                        && (Contains(info.CommandLine, filter) || Contains(info.Path, filter))));
                if (keep) rows.Add(candidate); else candidate.Dispose();
            }
            bool limitReached = rows.Count > limit;
            if (limitReached) { rows[rows.Count - 1].Dispose(); rows.RemoveAt(rows.Count - 1); }
            var output = new StringBuilder("{\"processes\":[");
            for (int i = 0; i < rows.Count; i++)
            {
                using var process = rows[i];
                if (i > 0) output.Append(',');
                output.Append("{\"name\":").Append(JsonString(process.ProcessName));
                output.Append(",\"pid\":").Append(process.Id.ToString(CultureInfo.InvariantCulture));
                try { output.Append(",\"memoryBytes\":").Append(process.WorkingSet64.ToString(CultureInfo.InvariantCulture)); }
                catch { output.Append(",\"memoryBytes\":null"); }
                if (detail)
                {
                    details.TryGetValue(process.Id, out var info);
                    output.Append(",\"parentPid\":").Append(int.TryParse(info.ParentPid, NumberStyles.None, CultureInfo.InvariantCulture, out int parent)
                        ? parent.ToString(CultureInfo.InvariantCulture) : "null");
                    output.Append(",\"path\":").Append(JsonString(info.Path ?? string.Empty));
                    output.Append(",\"commandLine\":").Append(JsonString(info.CommandLine ?? string.Empty));
                    output.Append(",\"startedUtc\":").Append(info.CreatedUtcTicks.HasValue
                        ? JsonString(new DateTime(info.CreatedUtcTicks.Value, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture)) : "null");
                }
                output.Append('}');
            }
            output.Append("],\"limitReached\":").Append(limitReached ? "true" : "false");
            if (detail) output.Append(",\"detailAvailable\":").Append(detailAvailable ? "true" : "false");
            Console.WriteLine(output.Append('}').ToString());
            return 0;
        }

        private static int Services(string[] args)
        {
            var options = ParseOptions(args, 1, ["--limit", "--filter"], ["--detail"]);
            int limit = LimitOption(options, DefaultLimit, 1, MaximumLimit);
            bool detail = options.Flags.Contains("--detail");
            string? filter = options.Values.TryGetValue("--filter", out var filterText) ? filterText : null;
            var details = new Dictionary<string, (string StartMode, string Path, string LogOnAs, string Description)>();
            bool detailAvailable = !detail || ProcessListQueryService.TryQueryServices(out details);
            using var services = new DisposableList<ServiceController>(ServiceController.GetServices());
            var rows = services.Items.OrderBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
                .Where(item => filter == null || Contains(item.ServiceName, filter) || Contains(item.DisplayName, filter))
                .Take(limit + 1).ToList();
            bool limitReached = rows.Count > limit;
            if (limitReached) rows.RemoveAt(rows.Count - 1);
            var output = new StringBuilder("{\"services\":[");
            for (int i = 0; i < rows.Count; i++)
            {
                if (i > 0) output.Append(',');
                var service = rows[i];
                output.Append("{\"name\":").Append(JsonString(service.ServiceName));
                output.Append(",\"displayName\":").Append(JsonString(service.DisplayName));
                output.Append(",\"status\":").Append(JsonString(service.Status.ToString()));
                if (detail)
                {
                    details.TryGetValue(service.ServiceName, out var info);
                    output.Append(",\"startMode\":").Append(JsonString(info.StartMode ?? string.Empty));
                    output.Append(",\"path\":").Append(JsonString(info.Path ?? string.Empty));
                    output.Append(",\"logOnAs\":").Append(JsonString(info.LogOnAs ?? string.Empty));
                    output.Append(",\"description\":").Append(JsonString(info.Description ?? string.Empty));
                }
                output.Append('}');
            }
            output.Append("],\"limitReached\":").Append(limitReached ? "true" : "false");
            if (detail) output.Append(",\"detailAvailable\":").Append(detailAvailable ? "true" : "false");
            Console.WriteLine(output.Append('}').ToString());
            return 0;
        }

        private static int Events(string[] args)
        {
            if (args.Length < 2) throw new ArgumentException("Events need a log name and optional limit");
            string log = args[1];
            if (log != "Application" && log != "System" && log != "Security")
                throw new ArgumentException("Log must be Application, System, or Security");
            var options = ParseOptions(args, 2, ["--limit", "--filter", "--level"], []);
            int limit = LimitOption(options, 50, 1, 100);
            string? filter = options.Values.TryGetValue("--filter", out var filterText) ? filterText : null;
            string queryText = "*";
            if (options.Values.TryGetValue("--level", out var levelText))
            {
                int level = levelText.ToLowerInvariant() switch
                {
                    "critical" => 1,
                    "error" => 2,
                    "warning" => 3,
                    "information" or "info" => 4,
                    "verbose" => 5,
                    _ => throw new ArgumentException("--level must be Critical, Error, Warning, Information, or Verbose"),
                };
                queryText = EventLevelQuery.For(level);
            }
            var query = new EventLogQuery(log, PathType.LogName, queryText) { ReverseDirection = true };
            using var reader = OpenEvents(query, log);
            Console.WriteLine(EventList(log, reader.ReadEvent, filter, limit));
            return 0;
        }

        /// <param name="next">The log's next entry, newest first, or null after the last one.</param>
        internal static string EventList(string log, Func<EventRecord?> next, string? filter, int limit)
        {
            var output = new StringBuilder("{\"log\":").Append(JsonString(log)).Append(",\"events\":[");
            int count = 0;
            int scanned = 0;
            // One match past the limit is read so the flag says whether more exist, not just that the limit was met.
            bool more = false;
            while (scanned < MaximumEventScan)
            {
                using EventRecord? record = next();
                if (record == null) break;
                scanned++;
                // An entry of a program that is gone can't be asked for its words, and one entry must not stop the list.
                string message = Read(record.FormatDescription) ?? string.Empty, provider = Read(() => record.ProviderName) ?? string.Empty;
                string id = Read(() => (int?)record.Id).GetValueOrDefault().ToString(CultureInfo.InvariantCulture);
                if (filter != null && !(Contains(provider, filter) || Contains(message, filter) || id.Equals(filter, StringComparison.Ordinal)))
                    continue;
                if (count == limit) { more = true; break; }
                if (count > 0) output.Append(',');
                var time = Read(() => record.TimeCreated);
                output.Append("{\"id\":").Append(id);
                output.Append(",\"level\":").Append(JsonString(Read(() => record.LevelDisplayName) is { Length: > 0 } level ? level : LevelName(Read(() => record.Level))));
                output.Append(",\"provider\":").Append(JsonString(provider));
                output.Append(",\"timeUtc\":").Append(time.HasValue ? JsonString(time.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)) : "null");
                output.Append(",\"message\":").Append(JsonString(message.Length <= 2000 ? message : message[..2000])).Append('}');
                count++;
            }
            output.Append("],\"limitReached\":").Append(more ? "true" : "false");
            output.Append(",\"scanLimitReached\":").Append(!more && scanned >= MaximumEventScan ? "true" : "false").Append('}');
            return output.ToString();
        }

        /// <summary>One thing an entry says, or null when Windows can't tell.</summary>
        private static T? Read<T>(Func<T?> what)
        {
            try { return what(); }
            catch { return default; }   // whatever is wrong with it, the entries after it are still wanted
        }

        /// <summary>A level by its number, for an entry whose program can't name it. Level 0 counts as Information, as in <see cref="EventLevelQuery"/>.</summary>
        private static string LevelName(byte? level) => level switch
        {
            null => string.Empty,
            1 => "Critical",
            2 => "Error",
            3 => "Warning",
            0 or 4 => "Information",
            5 => "Verbose",
            _ => level.Value.ToString(CultureInfo.InvariantCulture),
        };

        private static EventLogReader OpenEvents(EventLogQuery query, string log)
        {
            try { return new EventLogReader(query); }
            catch (UnauthorizedAccessException error)
            {
                throw new UnauthorizedAccessException("The " + log + " log needs administrator rights. Run this command as administrator to read it.", error);
            }
        }

        private static int Registry(string[] args)
        {
            if (args.Length < 2 || args.Length > 4) throw new ArgumentException("Registry inspection needs one key path and optional limit");
            int limit = ReadSingleIntegerOption(args, "--limit", DefaultLimit, 1, 100, 2);
            using var key = OpenRegistryKey(args[1]) ?? throw new ArgumentException("Registry key does not exist or cannot be read");
            var subkeys = key.GetSubKeyNames().OrderBy(value => value, StringComparer.OrdinalIgnoreCase).Take(limit).ToArray();
            var names = key.GetValueNames().OrderBy(value => value, StringComparer.OrdinalIgnoreCase).Take(limit).ToArray();
            var output = new StringBuilder("{\"path\":").Append(JsonString(args[1])).Append(",\"subkeys\":[");
            for (int i = 0; i < subkeys.Length; i++) { if (i > 0) output.Append(','); output.Append(JsonString(subkeys[i])); }
            output.Append("],\"values\":[");
            for (int i = 0; i < names.Length; i++)
            {
                if (i > 0) output.Append(',');
                output.Append(RegistryEntry(names[i], key.GetValueKind(names[i]),
                    key.GetValue(names[i], null, RegistryValueOptions.DoNotExpandEnvironmentNames), key.Name));
            }
            bool limited = key.SubKeyCount > subkeys.Length || key.ValueCount > names.Length;
            output.Append("],\"limitReached\":").Append(limited ? "true" : "false").Append('}');
            Console.WriteLine(output.ToString());
            return 0;
        }

        /// <summary>One value. A product key or a password is named but never shown, wherever it is kept, because this output is read by
        /// scripts and other programs. The Registry Editor in the window shows it.</summary>
        /// <param name="path">The key's full name.</param>
        internal static string RegistryEntry(string name, RegistryValueKind kind, object? value, string path = "")
        {
            bool Named(string part) => name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
            bool number = kind is RegistryValueKind.DWord or RegistryValueKind.QWord;   // a setting about passwords, and not one of them
            // Windows' two stores of account secrets, where the names say nothing.
            bool vault = (path + "\\").StartsWith(@"HKEY_LOCAL_MACHINE\SECURITY\", StringComparison.OrdinalIgnoreCase)
                || (path + "\\").StartsWith(@"HKEY_LOCAL_MACHINE\SAM\", StringComparison.OrdinalIgnoreCase);
            bool secret = vault || name.StartsWith("DigitalProductId", StringComparison.OrdinalIgnoreCase) || Named("ProductKey")
                || !number && (Named("Password") || Named("Passphrase"));
            return "{\"name\":" + JsonString(name) + ",\"kind\":" + JsonString(kind.ToString())
                + (secret ? ",\"data\":null,\"hidden\":true}" : ",\"data\":" + JsonString(RegistryData(value)) + "}");
        }

        private static int Drives(string[] args)
        {
            if (args.Length != 1) throw new ArgumentException("Drives does not accept arguments");
            var output = new StringBuilder("{\"drives\":[");
            bool first = true;
            foreach (var drive in DriveInfo.GetDrives().OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (!first) output.Append(',');
                first = false;
                output.Append("{\"name\":").Append(JsonString(drive.Name));
                output.Append(",\"type\":").Append(JsonString(drive.DriveType.ToString()));
                output.Append(",\"ready\":").Append(drive.IsReady ? "true" : "false");
                if (drive.IsReady)
                {
                    output.Append(",\"format\":").Append(JsonString(drive.DriveFormat));
                    output.Append(",\"totalBytes\":").Append(drive.TotalSize.ToString(CultureInfo.InvariantCulture));
                    output.Append(",\"freeBytes\":").Append(drive.AvailableFreeSpace.ToString(CultureInfo.InvariantCulture));
                }
                output.Append('}');
            }
            Console.WriteLine(output.Append("]}").ToString());
            return 0;
        }

        private static int HashFile(string[] args)
        {
            if (args.Length != 2) throw new ArgumentException("Hash accepts one file path");
            string path = Path.GetFullPath(args[1]);
            if (!File.Exists(path)) throw new ArgumentException("Hash path is not a file");
            using var stream = File.OpenRead(path);
            using var algorithm = SHA256.Create();
            string hash = BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
            Console.WriteLine("{\"path\":" + JsonString(path) + ",\"algorithm\":\"SHA-256\",\"hash\":" + JsonString(hash) + "}");
            return 0;
        }

        private static RegistryKey OpenRegistryKey(string path)
        {
            int separator = path.IndexOf('\\');
            string hive = separator < 0 ? path : path[..separator];
            string subkey = separator < 0 ? string.Empty : path[(separator + 1)..];
            RegistryKey root = hive.ToUpperInvariant() switch
            {
                "HKEY_CLASSES_ROOT" or "HKCR" => Microsoft.Win32.Registry.ClassesRoot,
                "HKEY_CURRENT_USER" or "HKCU" => Microsoft.Win32.Registry.CurrentUser,
                "HKEY_LOCAL_MACHINE" or "HKLM" => Microsoft.Win32.Registry.LocalMachine,
                "HKEY_USERS" or "HKU" => Microsoft.Win32.Registry.Users,
                "HKEY_CURRENT_CONFIG" or "HKCC" => Microsoft.Win32.Registry.CurrentConfig,
                _ => throw new ArgumentException("Registry path must begin with a supported hive name"),
            };
            return subkey.Length == 0 ? root : root.OpenSubKey(subkey, false);
        }

        private static string RegistryData(object? value)
        {
            string text = value switch
            {
                null => string.Empty,
                byte[] bytes => BitConverter.ToString(bytes).Replace("-", " "),
                string[] strings => string.Join(" | ", strings),
                _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
            };
            return text.Length <= 4000 ? text : text[..4000];
        }

        private static int ReadSingleIntegerOption(string[] args, string option, int defaultValue, int minimum, int maximum, int valueCount = 2)
        {
            if (args.Length == valueCount) return defaultValue;
            if (args.Length != valueCount + 2 || args[valueCount] != option
                || !int.TryParse(args[valueCount + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                || value < minimum || value > maximum)
                throw new ArgumentException(option + " must be between " + minimum.ToString(CultureInfo.InvariantCulture)
                    + " and " + maximum.ToString(CultureInfo.InvariantCulture));
            return value;
        }

        private static int Search(string[] args)
        {
            if (args.Length < 2) throw new ArgumentException("Search needs one directory path");
            string root = Path.GetFullPath(args[1]);
            if (!Directory.Exists(root))
                throw new ArgumentException("Search root is not a directory");

            string? name = null;
            string? content = null;
            string? csvPath = null;
            string? htmlPath = null;
            int limit = DefaultLimit;
            int maximumSeconds = 0;
            for (int i = 2; i < args.Length; i += 2)
            {
                if (i + 1 >= args.Length)
                    throw new ArgumentException("Each search option needs a value");
                switch (args[i])
                {
                    case "--name": name = args[i + 1]; break;
                    case "--content": content = args[i + 1]; break;
                    case "--max-seconds":
                        if (!int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out maximumSeconds)
                            || maximumSeconds < 1 || maximumSeconds > MaximumScanSeconds)
                            throw new ArgumentException("--max-seconds must be between 1 and " + MaximumScanSeconds);
                        break;
                    case "--limit":
                        if (!int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out limit)
                            || limit < 1 || limit > MaximumLimit)
                            throw new ArgumentException("Limit must be between 1 and 500");
                        break;
                    case "--csv": csvPath = ValidateNewOutput(args[i + 1], csvPath, "--csv"); break;
                    case "--html": htmlPath = ValidateNewOutput(args[i + 1], htmlPath, "--html"); break;
                    default: throw new ArgumentException("Unknown search option: " + args[i]);
                }
            }
            if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(content))
                throw new ArgumentException("Provide --name or --content");
            if (csvPath != null && htmlPath != null && string.Equals(csvPath, htmlPath, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("--csv and --html need different files");

            var group = new TermGroup { Mode = TermGroup.GroupMode.And };
            if (!string.IsNullOrWhiteSpace(name))
                group.Terms.Add(new SearchTerm { Mode = SearchTerm.SearchMode.FileName, Pattern = name! });
            if (!string.IsNullOrWhiteSpace(content))
                group.Terms.Add(new SearchTerm { Mode = SearchTerm.SearchMode.Content, Pattern = content! });

            var found = new List<SearchResult>();
            using var cancellation = new CancellationTokenSource();
            using var timeLimit = new CancellationTokenSource();
            using var deadlineRegistration = timeLimit.Token.Register(cancellation.Cancel);
            if (maximumSeconds > 0) timeLimit.CancelAfter(TimeSpan.FromSeconds(maximumSeconds));
            var engine = new SearchEngine();
            // One past the limit is collected, so "the limit was reached" means a match was left
            // out, not merely that exactly limit matches existed.
            engine.ResultsBatch += batch =>
            {
                foreach (var item in batch)
                {
                    if (found.Count > limit) break;
                    found.Add(item);
                }
                if (found.Count > limit) cancellation.Cancel();
            };
            System.Threading.Tasks.Task.Run(() => engine.SearchAsync(root, [group], Array.Empty<SearchFilter>(),
                string.Empty, string.Empty, false, cancellation.Token)).GetAwaiter().GetResult();

            bool stoppedEarly = timeLimit.IsCancellationRequested;
            timeLimit.CancelAfter(Timeout.Infinite);
            bool limitReached = found.Count > limit;
            var ordered = found.OrderBy(item => item.FilePath, StringComparer.OrdinalIgnoreCase).Take(limit).ToList();
            // Both names are claimed before either report is written, so a refusal on the second
            // leaves nothing behind. Whatever this run created is removed if anything fails.
            using (var claims = new OutputClaims())
            {
                FileStream? csvStream = csvPath != null ? claims.Claim(csvPath) : null;
                FileStream? htmlStream = htmlPath != null ? claims.Claim(htmlPath) : null;
                if (csvStream != null)
                {
                    byte[] bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(CsvExport.Build(ordered))).ToArray();
                    csvStream.Write(bytes, 0, bytes.Length);
                    csvStream.Dispose();
                }
                if (htmlStream != null)
                {
                    htmlStream.Dispose();   // the name is ours; the exporter now fills it
                    HtmlExporter.Export(htmlPath!, ordered, group.Terms.ToList(), root);
                }
                claims.Keep();
            }

            var output = new StringBuilder("{\"results\":[");
            bool first = true;
            foreach (var item in ordered)
            {
                if (!first) output.Append(',');
                first = false;
                output.Append("{\"path\":").Append(JsonString(item.FilePath));
                output.Append(",\"sizeBytes\":").Append(item.SizeBytes.ToString(CultureInfo.InvariantCulture));
                output.Append(",\"modifiedUtc\":").Append(JsonString(item.Modified.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)));
                output.Append('}');
            }
            output.Append("],\"limitReached\":").Append(limitReached ? "true" : "false");
            output.Append(",\"stoppedEarly\":").Append(stoppedEarly ? "true" : "false");
            output.Append(",\"incompletePaths\":").Append(engine.IncompletePaths.ToString(CultureInfo.InvariantCulture));
            output.Append(",\"skippedDirectoryLinks\":").Append(engine.SkippedDirectoryLinks.ToString(CultureInfo.InvariantCulture));
            if (csvPath != null) output.Append(",\"csv\":").Append(JsonString(csvPath));
            if (htmlPath != null) output.Append(",\"html\":").Append(JsonString(htmlPath));
            Console.WriteLine(output.Append('}').ToString());
            return 0;
        }

        private static int Storage(string[] args)
        {
            if (args.Length < 2) throw new ArgumentException("Storage needs one directory path");
            string root = Path.GetFullPath(args[1]);
            if (!Directory.Exists(root))
                throw new ArgumentException("Storage path is not a directory");
            var options = ParseOptions(args, 2, ["--limit", "--html", "--max-seconds"], []);
            int limit = LimitOption(options, 20, 1, MaximumLimit);
            string? htmlPath = options.Values.TryGetValue("--html", out var htmlText) ? ValidateNewOutput(htmlText, null, "--html") : null;
            int? maxSeconds = null;
            if (options.Values.TryGetValue("--max-seconds", out var secondsText))
            {
                if (!int.TryParse(secondsText, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds)
                    || seconds < 1 || seconds > MaximumScanSeconds)
                    throw new ArgumentException("--max-seconds must be between 1 and "
                        + MaximumScanSeconds.ToString(CultureInfo.InvariantCulture));
                maxSeconds = seconds;
            }

            using var timeLimit = new CancellationTokenSource();
            if (maxSeconds.HasValue) timeLimit.CancelAfter(TimeSpan.FromSeconds(maxSeconds.Value));
            var scan = StorageScan.Scan(root, limit, htmlPath != null, timeLimit.Token);
            // Nothing is claimed on disk for a folder that could not be read at all.
            if (scan.RootUnreadable)
                throw new IOException("Storage folder cannot be read");
            if (htmlPath != null)
            {
                using var claims = new OutputClaims();
                claims.Claim(htmlPath).Dispose();   // claims the name; the exporter then fills it
                StorageHtmlExporter.Export(htmlPath, new KillerShell.Tools.StorageReport(root, root, scan.TotalBytes, 0,
                    scan.PruneThresholdBytes, false,
                    scan.Tree ?? new KillerShell.Tools.StorageReportNode(root, root, scan.TotalBytes, true),
                    scan.Truncated, scan.SkippedDirectories, kindBytes: scan.KindBytes));
                claims.Keep();
            }

            var output = new StringBuilder("{\"path\":").Append(JsonString(root));
            output.Append(",\"totalBytes\":").Append(scan.TotalBytes.ToString(CultureInfo.InvariantCulture));
            output.Append(",\"files\":").Append(scan.Files.ToString(CultureInfo.InvariantCulture));
            output.Append(",\"directories\":").Append(scan.Directories.ToString(CultureInfo.InvariantCulture));
            output.Append(",\"skippedDirectories\":").Append(scan.SkippedDirectories.ToString(CultureInfo.InvariantCulture));
            output.Append(",\"skippedReparsePoints\":").Append(scan.SkippedReparsePoints.ToString(CultureInfo.InvariantCulture));
            AppendStorageList(output, "topFolders", scan.TopFolders, scan.TotalBytes, false);
            AppendStorageList(output, "topFiles", scan.TopFiles, scan.TotalBytes, true);
            output.Append(",\"limitReached\":").Append(scan.LimitReached(limit) ? "true" : "false");
            output.Append(",\"truncated\":").Append(scan.Truncated ? "true" : "false");
            if (htmlPath != null) output.Append(",\"html\":").Append(JsonString(htmlPath));
            Console.WriteLine(output.Append('}').ToString());
            return 0;
        }

        private static void AppendStorageList(StringBuilder output, string name, List<StorageScanEntry> entries, long total, bool files)
        {
            output.Append(",\"").Append(name).Append("\":[");
            for (int i = 0; i < entries.Count; i++)
            {
                if (i > 0) output.Append(',');
                output.Append("{\"path\":").Append(JsonString(entries[i].Path));
                output.Append(",\"sizeBytes\":").Append(entries[i].Size.ToString(CultureInfo.InvariantCulture));
                output.Append(",\"size\":").Append(JsonString(StorageAnalysisLogic.FormatSize(entries[i].Size)));
                output.Append(",\"percent\":").Append((total > 0 ? 100.0 * entries[i].Size / total : 0).ToString("0.0", CultureInfo.InvariantCulture));
                if (files) output.Append(",\"category\":").Append(JsonString(StorageAnalysisLogic.CategoryFor(Path.GetFileName(entries[i].Path))));
                output.Append('}');
            }
            output.Append(']');
        }

        /// <summary>An export target must be a new file in an existing folder, so a command can
        /// never replace or change something already on disk. A failure is a usage error (exit 2).</summary>
        private static string ValidateNewOutput(string value, string? already, string option)
        {
            if (already != null) throw new ArgumentException(option + " was given twice");
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException(option + " needs a file path");
            string full = Path.GetFullPath(value);
            if (File.Exists(full) || Directory.Exists(full))
                throw new ArgumentException(option + " file already exists; choose a path that does not exist");
            string? folder = Path.GetDirectoryName(full);
            if (folder == null || !Directory.Exists(folder))
                throw new ArgumentException(option + " folder does not exist");
            return full;
        }

        // CreateNew fails if anything appeared at the path since the check above.
        private static FileStream CreateNewOutput(string path)
        {
            try { return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
            catch (IOException) when (File.Exists(path)) { throw new ArgumentException("Output file already exists"); }
        }

        /// <summary>The export files this run created. Disposed without Keep, it removes them, so a
        /// failed run never leaves a half-made report and never touches a file that was not its own.</summary>
        private sealed class OutputClaims : IDisposable
        {
            private readonly List<(string Path, FileStream Stream)> _claimed = [];
            private bool _keep;

            internal FileStream Claim(string path)
            {
                var stream = CreateNewOutput(path);
                _claimed.Add((path, stream));
                return stream;
            }

            internal void Keep() => _keep = true;

            public void Dispose()
            {
                foreach (var item in _claimed)
                {
                    try { item.Stream.Dispose(); } catch (IOException) { /* already closed or unwritable */ }
                    if (!_keep)
                    {
                        try { File.Delete(item.Path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    }
                }
            }
        }

        private static bool Contains(string? value, string text)
            => value != null && value.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;

        private sealed class Options
        {
            internal Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
            internal HashSet<string> Flags { get; } = new(StringComparer.Ordinal);
        }

        private static Options ParseOptions(string[] args, int start, string[] valueOptions, string[] flagOptions)
        {
            var options = new Options();
            for (int i = start; i < args.Length; i++)
            {
                string arg = args[i];
                if (Array.IndexOf(flagOptions, arg) >= 0)
                {
                    if (!options.Flags.Add(arg)) throw new ArgumentException(arg + " was given twice");
                }
                else if (Array.IndexOf(valueOptions, arg) >= 0)
                {
                    if (i + 1 >= args.Length) throw new ArgumentException(arg + " needs a value");
                    if (options.Values.ContainsKey(arg)) throw new ArgumentException(arg + " was given twice");
                    options.Values[arg] = args[++i];
                }
                else throw new ArgumentException("Unknown option: " + arg);
            }
            return options;
        }

        private static int LimitOption(Options options, int defaultValue, int minimum, int maximum)
        {
            if (!options.Values.TryGetValue("--limit", out var text)) return defaultValue;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value < minimum || value > maximum)
                throw new ArgumentException("--limit must be between " + minimum.ToString(CultureInfo.InvariantCulture)
                    + " and " + maximum.ToString(CultureInfo.InvariantCulture));
            return value;
        }

        private static string JsonString(string value)
        {
            var output = new StringBuilder("\"");
            for (int i = 0; i < value.Length; i++)
            {
                char character = value[i];
                if (character == '"' || character == '\\') output.Append('\\').Append(character);
                else if (character < 0x20) output.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                else if (char.IsHighSurrogate(character) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                    output.Append(character).Append(value[++i]);
                // A lone surrogate (legal in NTFS names and registry strings) has no UTF-8 form,
                // so it goes out as a \u escape instead of a replacement character.
                else if (char.IsSurrogate(character)) output.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                else output.Append(character);
            }
            return output.Append('"').ToString();
        }

        private static void PrintUsage()
        {
            Console.WriteLine("killershell search <folder> --name <pattern> [--content <text>] [--limit 1..500] [--max-seconds 1..3600] [--csv <new file>] [--html <new file>]");
            Console.WriteLine("killershell search <folder> --content <text> [--limit 1..500] [--max-seconds 1..3600] [--csv <new file>] [--html <new file>]");
            Console.WriteLine("killershell list <folder> [--limit 1..500]");
            Console.WriteLine("killershell info <path>");
            Console.WriteLine("killershell read <file> [--max-chars 1..65536]");
            Console.WriteLine("killershell processes [--limit 1..500] [--detail] [--filter <text>]");
            Console.WriteLine("killershell services [--limit 1..500] [--detail] [--filter <text>]");
            Console.WriteLine("killershell events <Application|System|Security> [--limit 1..100] [--filter <text>] [--level Critical|Error|Warning|Information|Verbose]");
            Console.WriteLine("killershell registry <hive\\key> [--limit 1..100]");
            Console.WriteLine("killershell drives");
            Console.WriteLine("killershell hash <file>");
            Console.WriteLine("killershell storage <folder> [--limit 1..500] [--max-seconds 1..3600] [--html <new file>]");
            Console.WriteLine("killershell --version (also -v and /version)");
            Console.WriteLine("killershell --help");
            Console.WriteLine("Data commands print JSON; --help and --version print plain text. An optional --json after a command's options is accepted.");
            Console.WriteLine("--filter matches a process name or exact PID (with --detail also its path or command line), a service name or display name, or an event provider, ID or message text.");
            Console.WriteLine("--max-seconds stops a storage scan after that many seconds; the report then says \"truncated\":true.");
            Console.WriteLine("For search, --max-seconds returns collected matches and says \"stoppedEarly\":true when time runs out.");
            Console.WriteLine("Export files (--csv, --html) must not exist yet; an existing file is refused with exit code 2.");
            Console.WriteLine("Exit codes: 0 succeeded (--help included), 1 the command failed, 2 bad or missing arguments.");
        }

        private sealed class DisposableList<T> : IDisposable where T : IDisposable
        {
            internal IReadOnlyList<T> Items { get; }
            internal DisposableList(IEnumerable<T> items) => Items = [.. items];
            public void Dispose() { foreach (var item in Items) item.Dispose(); }
        }
    }
}
