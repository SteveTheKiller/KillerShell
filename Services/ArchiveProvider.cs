using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Reading INSIDE an archive as if it were a folder. Pure: no WPF, no window, no UI state -
// paths in, entries out - so the listing, the tree and any future test can all drive it.
//
// FORMATS AND WHY THERE ARE NO NEW DEPENDENCIES:
//   .zip           ZipArchive, part of .NET Framework itself (System.IO.Compression).
//   .tar           parsed here - a tar is 512-byte headers between 512-byte-aligned blobs.
//   .tar.gz .tgz   GZipStream (also in the framework) feeding the same tar reader.
//   .gz            a single gzip-wrapped file, so it lists as one entry.
// KillerShell ships as a single exe with zero runtime dependencies, and that stays true:
// nothing here needs a package. RAR and 7z are deliberately NOT supported - RAR is
// proprietary and unrar's license forbids reimplementing it, so both would mean taking a
// dependency (and then embedding it to keep the one-file promise). They report
// ArchiveSupport.Unsupported rather than pretending.
//
// The model is a FLAT entry list plus a virtual path, not a nested tree: every archive format
// stores a flat list of full-path entries, and folders inside one are usually implied by those
// paths rather than stored. Building a tree up front would mean inventing nodes for folders
// that were never written; deriving one level at a time from the flat list is both simpler and
// exactly what the browse UI asks for.
namespace KillerShell.Services
{
    /// <summary>What this build can do with a given archive.</summary>
    internal enum ArchiveSupport
    {
        /// <summary>Not an archive path at all.</summary>
        None,
        /// <summary>Can be browsed and extracted.</summary>
        Read,
        /// <summary>A real archive, but this build cannot open it (rar, 7z).</summary>
        Unsupported,
    }

    /// <summary>One entry inside an archive, at the level being listed.</summary>
    internal sealed class ArchiveEntryInfo
    {
        /// <summary>Name at this level, no path.</summary>
        internal string Name = "";
        /// <summary>Full path INSIDE the archive, forward-slash separated, no leading slash.
        /// Empty for the archive root.</summary>
        internal string EntryPath = "";
        internal bool IsDirectory;
        /// <summary>Uncompressed bytes. For a folder, the sum of everything beneath it.</summary>
        internal long Size;
        /// <summary>Last write time as recorded in the archive, or default when it carries none.</summary>
        internal DateTime Modified;
    }

    internal static class ArchiveProvider
    {
        // How many times this thread has opened an archive file. Extraction runs on the caller's
        // thread, so a test can see that Extract All does not reopen the archive per entry.
        [ThreadStatic] private static int _archiveOpens;

        internal static int ArchiveOpensOnThisThread => _archiveOpens;

        private static FileStream OpenArchiveFile(string archivePath)
        {
            _archiveOpens++;
            return File.OpenRead(archivePath);
        }

        private static ZipArchive OpenZip(string archivePath)
        {
            _archiveOpens++;
            return ZipFile.OpenRead(archivePath);
        }

        // Kept as a set rather than a switch so the two callers that need "is this openable"
        // and "is this a known archive we refuse" cannot drift apart.
        private static readonly HashSet<string> ReadableExts = new(StringComparer.OrdinalIgnoreCase)
        { ".zip", ".tar", ".gz", ".tgz" };

        private static readonly HashSet<string> KnownUnsupportedExts = new(StringComparer.OrdinalIgnoreCase)
        { ".rar", ".7z", ".bz2", ".xz", ".cab", ".iso" };

        /// <summary>
        /// What can be done with this file. Extension-based on purpose: sniffing magic bytes
        /// means opening every file the listing draws, and a listing draws thousands.
        /// </summary>
        internal static ArchiveSupport Classify(string? path)
        {
            if (string.IsNullOrEmpty(path)) return ArchiveSupport.None;

            // ".tar.gz" is two extensions; GetExtension only ever sees the last one.
            if (path!.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)) return ArchiveSupport.Read;

            string ext = Path.GetExtension(path);
            if (ReadableExts.Contains(ext)) return ArchiveSupport.Read;
            if (KnownUnsupportedExts.Contains(ext)) return ArchiveSupport.Unsupported;
            return ArchiveSupport.None;
        }

        internal static bool IsReadable(string? path) => Classify(path) == ArchiveSupport.Read;

        // ── The virtual path ─────────────────────────────────────
        // A location inside an archive is written as the archive's own path, then the separator,
        // then the entry path: "C:\x\src.zip?docs/img". One string carries the whole location,
        // which is what lets a tab, a bookmark and the address bar keep treating a location as a
        // single string.
        //
        // THE SEPARATOR HAS TO SATISFY TWO OPPOSING RULES, and getting it wrong is not subtle:
        //   1. It must be illegal in a real FILENAME, or a virtual path could collide with an
        //      actual file on disk.
        //   2. It must be LEGAL as far as System.IO.Path is concerned, because row paths flow
        //      into Path.GetExtension and friends all over the app.
        // '>' satisfies (1) and FAILS (2): on .NET Framework - which this app targets - '>' is
        // in Path.GetInvalidPathChars(), so Path.GetExtension THROWS ArgumentException, "Illegal
        // characters in path". That took out the details-pane preview and silently killed every
        // icon inside an archive, because IconCache catches the throw and falls back to no
        // extension (2026-08-09, first build of this feature).
        // '?' satisfies BOTH: Windows forbids it in a filename, but it is NOT in
        // GetInvalidPathChars, so Path parsing accepts it. Better still, the entry path's '/'
        // separators are real directory separators to Windows, so Path.GetExtension on a
        // virtual path returns the ENTRY's extension, which is exactly what the icon lookup and
        // the preview test want.
        // Do NOT "tidy" this back to '>' or '|' - both are invalid path chars and both bring
        // the crash back.
        internal const char ArchiveSep = '?';

        /// <summary>Splits a virtual path into the archive file and the path inside it. Returns
        /// false when this is an ordinary filesystem path.</summary>
        internal static bool TrySplit(string? virtualPath, out string archivePath, out string entryPath)
        {
            archivePath = ""; entryPath = "";
            if (string.IsNullOrEmpty(virtualPath) || DevicePath.Is(virtualPath)) return false;   // one on a phone has to be copied off first

            int i = virtualPath!.IndexOf(ArchiveSep);
            if (i < 0)
            {
                // An archive extension can also occur on a real folder name.
                if (!IsReadable(virtualPath) || Directory.Exists(virtualPath)) return false;
                archivePath = virtualPath;
                return true;
            }

            archivePath = virtualPath[..i];
            entryPath = virtualPath[(i + 1)..].Trim('/');
            return IsReadable(archivePath);
        }

        internal static string Combine(string archivePath, string entryPath)
            => entryPath.Length == 0 ? archivePath : archivePath + ArchiveSep + entryPath.Trim('/');

        /// <summary>The virtual path one level up, or null when already at the archive root
        /// (where "up" means the archive file's own folder, which is the caller's business).</summary>
        internal static string? Parent(string virtualPath)
        {
            if (!TrySplit(virtualPath, out string archive, out string entry) || entry.Length == 0) return null;
            int slash = entry.LastIndexOf('/');
            return slash < 0 ? archive : Combine(archive, entry[..slash]);
        }

        // ── Listing ──────────────────────────────────────────────
        /// <summary>
        /// One level of an archive: the entries directly under <paramref name="entryPath"/>,
        /// with implied folders synthesized from deeper entries and their sizes rolled up.
        /// </summary>
        /// <remarks>
        /// Throws nothing for a bad archive - callers get an empty list and the reason in
        /// <paramref name="error"/>, because a corrupt zip in a folder listing must not take
        /// the pane down with it.
        /// </remarks>
        internal static List<ArchiveEntryInfo> List(string archivePath, string entryPath, out string? error,
                                                   CancellationToken ct = default)
        {
            error = null;
            var result = new List<ArchiveEntryInfo>();
            try
            {
                string prefix = entryPath.Length == 0 ? "" : entryPath.Trim('/') + "/";

                // Folder name -> rolled-up size and newest timestamp, so a folder row can show
                // what it holds rather than a blank.
                var dirs = new Dictionary<string, ArchiveEntryInfo>(StringComparer.Ordinal);

                foreach (var raw in ReadEntries(archivePath, ct))
                {
                    ct.ThrowIfCancellationRequested();
                    string full = raw.EntryPath;
                    if (prefix.Length > 0)
                    {
                        if (!full.StartsWith(prefix, StringComparison.Ordinal)) continue;
                        full = full[prefix.Length..];
                    }
                    if (full.Length == 0) continue;

                    int slash = full.IndexOf('/');
                    if (slash < 0)
                    {
                        // Sits directly at this level. A trailing-slash entry arrives here with
                        // its slash already trimmed by ReadEntries and IsDirectory set.
                        if (raw.IsDirectory)
                        {
                            if (!dirs.ContainsKey(full))
                                dirs[full] = new ArchiveEntryInfo
                                { Name = full, EntryPath = prefix + full, IsDirectory = true, Modified = raw.Modified };
                        }
                        else result.Add(new ArchiveEntryInfo
                        {
                            Name = full, EntryPath = prefix + full,
                            Size = raw.Size, Modified = raw.Modified,
                        });
                        continue;
                    }

                    // Deeper: the first segment is a folder at THIS level, whether or not the
                    // archive bothered to store an entry for it. Most zips do not.
                    string dirName = full[..slash];
                    if (!dirs.TryGetValue(dirName, out var d))
                    {
                        d = new ArchiveEntryInfo
                        { Name = dirName, EntryPath = prefix + dirName, IsDirectory = true };
                        dirs[dirName] = d;
                    }
                    d.Size += raw.Size;
                    if (raw.Modified > d.Modified) d.Modified = raw.Modified;
                }

                result.AddRange(dirs.Values);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            return result;
        }

        /// <summary>Every entry in the archive, flat, paths normalized to forward slashes with
        /// no leading slash. Directory entries keep IsDirectory and lose their trailing slash.</summary>
        private static IEnumerable<ArchiveEntryInfo> ReadEntries(string archivePath, CancellationToken ct = default)
        {
            if (archivePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)
                || archivePath.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase))
                return ReadTar(archivePath, gzip: true, ct);

            string ext = Path.GetExtension(archivePath);
            if (ext.Equals(".tar", StringComparison.OrdinalIgnoreCase)) return ReadTar(archivePath, gzip: false, ct);
            if (ext.Equals(".gz", StringComparison.OrdinalIgnoreCase))  return ReadSingleGzip(archivePath);
            return ReadZip(archivePath);
        }

        private static List<ArchiveEntryInfo> ReadZip(string archivePath)
        {
            var list = new List<ArchiveEntryInfo>();
            using var zip = OpenZip(archivePath);
            foreach (var e in zip.Entries)
            {
                string p = Normalize(e.FullName);
                if (p.Length == 0) continue;

                // A zip marks a folder by ending the name in '/' AND having no content. Both
                // halves matter: some writers store a zero-length FILE with a normal name.
                bool isDir = e.FullName.EndsWith("/", StringComparison.Ordinal);
                list.Add(new ArchiveEntryInfo
                {
                    EntryPath = p,
                    IsDirectory = isDir,
                    Size = isDir ? 0 : e.Length,
                    // DateTimeOffset because a zip stores local DOS time with no zone; taking
                    // .DateTime keeps what was written rather than shifting it.
                    Modified = SafeTime(e),
                });
            }
            return list;
        }

        private static DateTime SafeTime(ZipArchiveEntry e)
        {
            // A zip with a zeroed or out-of-range DOS timestamp throws from LastWriteTime
            // rather than returning a default, and one bad entry must not fail the listing.
            try { return e.LastWriteTime.DateTime; }
            catch { return default; }
        }

        /// <summary>A lone .gz holds exactly one file and does not record its name, so the
        /// convention is the archive's own name minus the .gz.</summary>
        private static IEnumerable<ArchiveEntryInfo> ReadSingleGzip(string archivePath)
        {
            string inner = Path.GetFileNameWithoutExtension(archivePath);
            long size = 0;
            try
            {
                // gzip stores the uncompressed size mod 2^32 in the last four bytes. That is
                // exact for anything under 4GB and the only way to know without inflating the
                // whole stream, which a folder listing must never do.
                using var fs = OpenArchiveFile(archivePath);
                if (fs.Length >= 4)
                {
                    fs.Seek(-4, SeekOrigin.End);
                    var b = new byte[4];
                    if (fs.Read(b, 0, 4) == 4) size = BitConverter.ToUInt32(b, 0);
                }
            }
            catch { /* unreadable tail - the row just shows no size */ }

            return
            [
                new ArchiveEntryInfo
                {
                    Name = inner, EntryPath = Normalize(inner), Size = size,
                    Modified = SafeFileTime(archivePath),
                }
            ];
        }

        private static DateTime SafeFileTime(string path)
        {
            try { return File.GetLastWriteTime(path); } catch { return default; }
        }

        // ── tar ──────────────────────────────────────────────────
        // Written directly rather than taken from a package: System.Formats.Tar is .NET 7+ and
        // this app is net48, and the format is small enough that a reader is cheaper than a
        // dependency. Layout: a 512-byte header per member, then its content padded up to the
        // next 512-byte boundary. Two zeroed headers end the archive.
        private const int TarBlock = 512;
        private const long MaxTarMetadataSize = 8L * 1024 * 1024;

        private static List<ArchiveEntryInfo> ReadTar(string archivePath, bool gzip, CancellationToken ct = default)
        {
            var list = new List<ArchiveEntryInfo>();

            using FileStream file = OpenArchiveFile(archivePath);
            using Stream s = gzip ? new GZipStream(file, CompressionMode.Decompress) : file;

            var header = new byte[TarBlock];
            // A GZipStream is not seekable, so skipping content means reading it away.
            var skip = new byte[81920];
            var metadata = new TarMetadata();

            while (true)
            {
                if (!ReadExactly(s, header, TarBlock, ct)) break;

                // Two consecutive zero blocks mark the end; one is enough to stop on.
                bool allZero = true;
                for (int i = 0; i < TarBlock && allZero; i++) if (header[i] != 0) allZero = false;
                if (allZero) break;

                string name = TarString(header, 0, 100);
                string prefix = TarString(header, 345, 155);   // ustar splits long names in two
                if (prefix.Length > 0) name = prefix + "/" + name;

                long size = TarOctal(header, 124, 12);
                char type = (char)header[156];
                long mtime = TarOctal(header, 136, 12);

                // A long name arrives one of two ways, and BOTH have to be handled - a reader
                // that only knows GNU silently truncates every long path written by anything
                // modern (caught by test, 2026-08-09):
                //   'L'  GNU long name - the record's content IS the next entry's name.
                //   'x'  pax extended header - the content is "path=..." among other records,
                //        and the ustar header that follows carries a TRUNCATED name. pax is
                //        the default for bsdtar, macOS tar and Python's tarfile, so this is
                //        the common case, not the exotic one.
                // Global path/size overrides are refused explicitly. Other global metadata
                // does not affect the paths or payloads this reader exposes.
                if (type == 'L' || type == 'x' || type == 'X' || type == 'g')
                {
                    if (size < 0 || size > MaxTarMetadataSize)
                        throw new InvalidDataException("tar metadata size exceeds the supported limit");
                    var metaBuf = new byte[size];
                    if (!ReadExactly(s, metaBuf, (int)size, ct))
                        throw new InvalidDataException("truncated tar metadata");
                    metadata.Read(metaBuf, type);
                    SkipPadding(s, size, skip, ct);
                    continue;
                }

                metadata.Apply(ref name, ref size);

                // '0'/'\0' regular file, '5' directory. Everything else (links, devices, the
                // pax 'x' records) is skipped rather than shown as a file it is not.
                bool isDir = type == '5' || name.EndsWith("/", StringComparison.Ordinal);
                bool isFile = type == '0' || type == '\0';

                if (isDir || isFile)
                {
                    string p = Normalize(name);
                    if (p.Length > 0)
                        list.Add(new ArchiveEntryInfo
                        {
                            EntryPath = p,
                            IsDirectory = isDir,
                            Size = isDir ? 0 : size,
                            Modified = mtime > 0
                                ? DateTimeOffset.FromUnixTimeSeconds(mtime).LocalDateTime
                                : default,
                        });
                }

                // Content always follows for a file record, whether or not it was listed.
                long remaining = size;
                while (remaining > 0)
                {
                    int want = (int)Math.Min(skip.Length, remaining);
                    if (!ReadExactly(s, skip, want, ct)) throw new InvalidDataException("truncated tar payload");
                    remaining -= want;
                }
                SkipPadding(s, size, skip, ct);
            }
            return list;
        }

        private static void SkipPadding(Stream s, long size, byte[] scratch, CancellationToken ct = default)
        {
            int pad = (int)(size % TarBlock);
            if (pad == 0) return;
            if (!ReadExactly(s, scratch, TarBlock - pad, ct))
                throw new InvalidDataException("truncated tar padding");
        }

        /// <summary>Reads exactly <paramref name="count"/> bytes, looping because a GZipStream
        /// returns short reads freely. False means the stream ended early.</summary>
        private static bool ReadExactly(Stream s, byte[] buffer, int count, CancellationToken ct = default)
        {
            int got = 0;
            while (got < count)
            {
                ct.ThrowIfCancellationRequested();
                int n = s.Read(buffer, got, count - got);
                ct.ThrowIfCancellationRequested();
                if (n <= 0) return false;
                got += n;
            }
            return true;
        }

        /// <summary>
        /// Values from a PAX extended header, bounded by each record's declared byte length.
        /// </summary>
        /// <remarks>
        /// A pax header is a run of records, each "&lt;length&gt; key=value\n" where length counts
        /// the WHOLE record including its own digits and the newline. Records are walked by
        /// that length rather than split on newlines, because a value is allowed to contain
        /// one. Both the effective path and size can override the following ustar header.
        /// </remarks>
        private static Dictionary<string, string> PaxFields(byte[] content)
        {
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            int i = 0;
            while (i < content.Length)
            {
                // Leading decimal length.
                int start = i;
                int len = 0;
                while (i < content.Length && content[i] >= '0' && content[i] <= '9')
                {
                    if (len > (int.MaxValue - (content[i] - '0')) / 10)
                        throw new InvalidDataException("invalid PAX record length");
                    len = (len * 10) + (content[i] - '0');
                    i++;
                }
                if (len <= 0 || len > content.Length - start || i >= start + len
                    || content[i] != ' ' || content[start + len - 1] != '\n')
                    throw new InvalidDataException("invalid PAX record length");
                i++;   // the space after the length

                int keyStart = i;
                while (i < start + len - 1 && content[i] != '=') i++;
                if (i == keyStart || i >= start + len - 1)
                    throw new InvalidDataException("invalid PAX record field");

                string key = Encoding.UTF8.GetString(content, keyStart, i - keyStart);
                int valueStart = i + 1;
                int valueLen = (start + len) - valueStart - 1;   // minus the trailing newline
                fields[key] = Encoding.UTF8.GetString(content, valueStart, valueLen);

                i = start + len;   // next record
            }
            return fields;
        }

        private sealed class TarMetadata
        {
            private string? _path;
            private long? _size;

            internal void Read(byte[] content, char type)
            {
                if (type == 'L') { _path = Encoding.UTF8.GetString(content).TrimEnd('\0'); return; }
                var fields = PaxFields(content);
                if (fields.Keys.Any(key => key.StartsWith("GNU.sparse.", StringComparison.Ordinal)
                                           || key == "SCHILY.realsize"))
                    throw new InvalidDataException("sparse PAX metadata is not supported");
                if (type == 'g')
                {
                    if (fields.ContainsKey("path") || fields.ContainsKey("size"))
                        throw new InvalidDataException("global PAX path and size overrides are not supported");
                    return;
                }
                if (fields.TryGetValue("path", out string path)) _path = path;
                if (fields.TryGetValue("size", out string size))
                {
                    if (!long.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out long value))
                        throw new InvalidDataException("invalid PAX size");
                    _size = value;
                }
            }

            internal void Apply(ref string path, ref long size)
            {
                if (!string.IsNullOrEmpty(_path)) path = _path!;
                if (_size.HasValue) size = _size.Value;
                _path = null;
                _size = null;
            }
        }

        private static string TarString(byte[] b, int offset, int length)
        {
            int end = offset;
            int limit = offset + length;
            while (end < limit && b[end] != 0) end++;
            return Encoding.UTF8.GetString(b, offset, end - offset).Trim();
        }

        /// <summary>Tar numbers are octal ASCII. Some writers use a binary form flagged by the
        /// high bit, which is honored here rather than read as a garbage size.</summary>
        private static long TarOctal(byte[] b, int offset, int length)
        {
            if ((b[offset] & 0x80) != 0)
            {
                long big = 0;
                for (int i = offset + 1; i < offset + length; i++) big = (big << 8) | b[i];
                return big;
            }

            long value = 0;
            for (int i = offset; i < offset + length; i++)
            {
                byte c = b[i];
                if (c == 0 || c == ' ') { if (value > 0) break; else continue; }
                if (c < '0' || c > '7') break;
                value = (value * 8) + (c - '0');
            }
            return value;
        }

        // ── Extraction ───────────────────────────────────────────
        /// <summary>
        /// Extracts one entry to a temp file and returns its path, so an entry can be opened,
        /// previewed or copied out with ordinary file code. Returns null when the entry is not
        /// found or cannot be read.
        /// </summary>
        /// <remarks>
        /// The temp file keeps the entry's own name inside a per-extraction folder rather than
        /// getting a random one: the name is what the opening app shows in its title bar, and
        /// what its "save as" starts from. The folder makes two entries of the same name from
        /// different archives impossible to collide.
        /// </remarks>
        internal static string? ExtractToTemp(string archivePath, string entryPath, out string? error)
        {
            error = null;
            string? dir = null;
            try
            {
                string safeName = Path.GetFileName(entryPath.Replace('/', Path.DirectorySeparatorChar));
                if (string.IsNullOrEmpty(safeName)) { error = "no file name"; return null; }

                dir = Path.Combine(AppTemp.Root(), "KillerShell", "archive",
                                   Guid.NewGuid().ToString("N")[..8]);
                Directory.CreateDirectory(dir);
                string dest = Path.Combine(dir, safeName);
                if (ExtractEntryTo(archivePath, entryPath, dest, out error)) return dest;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            try { if (dir != null && Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
            return null;
        }

        /// <summary>
        /// Writes one file entry to <paramref name="dest"/>. Extract All uses this directly so
        /// each file lands at its destination without a staging copy left in temp.
        /// </summary>
        private static bool ExtractEntryTo(string archivePath, string entryPath, string dest, out string? error,
                                            Func<string, Stream>? outputFactory = null, CancellationToken ct = default)
        {
            try
            {
                if (!ExtractEntryCore(archivePath, entryPath, dest, out error, outputFactory, ct)) return false;
                ct.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException)
            {
                try { File.Delete(dest); } catch { }
                throw;
            }
            CopyDownloadMark(archivePath, dest);
            return true;
        }

        /// <summary>
        /// Carries the archive's Mark of the Web (its Zone.Identifier stream) onto an extracted
        /// file, as Explorer does, so an exe inside a downloaded zip still gets SmartScreen and
        /// the download warning when it is opened. An unmarked archive leaves the file unmarked.
        /// Best-effort: a volume without alternate streams (FAT, some shares) just has no mark.
        /// </summary>
        private static void CopyDownloadMark(string archivePath, string dest)
        {
            if (DownloadMark(archivePath) is { } mark) WriteDownloadMark(dest, mark);
        }

        /// <summary>A file's mark, or null when it has none or it can't be read.</summary>
        internal static byte[]? DownloadMark(string path)
        {
            try { return ReadStream(path + ":Zone.Identifier") is { Length: > 0 } mark ? mark : null; }
            catch { return null; }
        }

        internal static void WriteDownloadMark(string dest, byte[] mark)
        {
            try
            {
                using var handle = CreateFileW(dest + ":Zone.Identifier", GENERIC_WRITE, 0, IntPtr.Zero,
                                               CREATE_ALWAYS, 0, IntPtr.Zero);
                if (handle.IsInvalid) return;
                using var fs = new FileStream(handle, FileAccess.Write);
                fs.Write(mark, 0, mark.Length);
            }
            catch { }
        }

        private static byte[]? ReadStream(string streamPath)
        {
            using var handle = CreateFileW(streamPath, GENERIC_READ, FILE_SHARE_READ, IntPtr.Zero,
                                           OPEN_EXISTING, 0, IntPtr.Zero);
            if (handle.IsInvalid) return null;
            using var fs = new FileStream(handle, FileAccess.Read);
            if (fs.Length > 64 * 1024) return null;   // a zone record is a few lines
            var data = new byte[fs.Length];
            int read = 0;
            while (read < data.Length)
            {
                int n = fs.Read(data, read, data.Length - read);
                if (n <= 0) break;
                read += n;
            }
            return data;
        }

        // .NET Framework rejects ':' in paths, so the named stream is opened natively.
        private const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 0x1, OPEN_EXISTING = 3, CREATE_ALWAYS = 2;

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(
            string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        private static bool ExtractEntryCore(string archivePath, string entryPath, string dest, out string? error,
                                              Func<string, Stream>? outputFactory = null, CancellationToken ct = default)
        {
            error = null;
            var budget = new ExtractionBudget(archivePath, ExtractionLimits.Default);
            try
            {
                if (archivePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)
                    || archivePath.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase)
                    || archivePath.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
                {
                    if (!ExtractFromTar(archivePath, entryPath, dest, budget, outputFactory, ct)) { error = "entry not found"; return false; }
                    return true;
                }

                if (archivePath.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
                {
                    using var fs = OpenArchiveFile(archivePath);
                    using var gz = new GZipStream(fs, CompressionMode.Decompress);
                    using var outFs = (outputFactory ?? CreateExtractionOutput)(dest);
                    CopyExtraction(gz, outFs, ct, budget);
                    return true;
                }

                using (var zip = OpenZip(archivePath))
                {
                    var entry = zip.Entries.FirstOrDefault(
                        x => string.Equals(Normalize(x.FullName), entryPath.Trim('/'), StringComparison.Ordinal));
                    if (entry == null) { error = "entry not found"; return false; }
                    using var input = entry.Open();
                    using var output = (outputFactory ?? CreateExtractionOutput)(dest);
                    CopyExtraction(input, output, ct, budget);
                }
                return true;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static Stream CreateExtractionOutput(string path) => File.Create(path);

        private static void CopyExtraction(Stream input, Stream output, CancellationToken ct, ExtractionBudget budget)
        {
            var buffer = new byte[81920];
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                int count = input.Read(buffer, 0, buffer.Length);
                ct.ThrowIfCancellationRequested();
                if (count == 0) break;
                budget.Spend(count);
                output.Write(buffer, 0, count);
            }
            ct.ThrowIfCancellationRequested();
        }

        /// <summary>How far one extraction may expand before it is stopped.</summary>
        /// <remarks>
        /// The ratio only applies past <see cref="RatioFloorBytes"/>, so a small text file that
        /// compresses a thousandfold still opens, and the total cap is high enough for any real
        /// backup. A decompression bomb trips the ratio long before it fills a drive.
        /// </remarks>
        internal sealed class ExtractionLimits
        {
            internal static readonly ExtractionLimits Default =
                new(maxTotalBytes: 256L << 30, maxRatio: 200, ratioFloorBytes: 1L << 30);

            internal ExtractionLimits(long maxTotalBytes, long maxRatio, long ratioFloorBytes)
            {
                MaxTotalBytes = maxTotalBytes;
                MaxRatio = maxRatio;
                RatioFloorBytes = ratioFloorBytes;
            }

            internal long MaxTotalBytes { get; }
            internal long MaxRatio { get; }
            internal long RatioFloorBytes { get; }
        }

        internal sealed class ExtractionLimitException : IOException
        {
            internal ExtractionLimitException() : base("archive expands beyond the extraction limit") { }
        }

        /// <summary>Bytes written so far by one extraction, against its limits.</summary>
        internal sealed class ExtractionBudget
        {
            private readonly ExtractionLimits _limits;
            private readonly long _archiveBytes;
            private long _written;

            internal ExtractionBudget(string archivePath, ExtractionLimits limits)
            {
                _limits = limits;
                try { _archiveBytes = Math.Max(1, new FileInfo(archivePath).Length); } catch { _archiveBytes = 1; }
            }

            internal void Spend(int count)
            {
                _written += count;
                if (_written > _limits.MaxTotalBytes) throw new ExtractionLimitException();
                if (_written > _limits.RatioFloorBytes && _written / _archiveBytes >= _limits.MaxRatio)
                    throw new ExtractionLimitException();
            }
        }

        /// <summary>Recreates one archive subtree under a private temp directory for CF_HDROP
        /// drag-out. Listing supplies only normalized child paths, and every destination is
        /// containment-checked before it is created.</summary>
        internal static string? ExtractFolderToTemp(string archivePath, string entryPath,
                                                    out string? error)
        {
            error = null;
            string rootEntry = Normalize(entryPath);
            string leaf = Path.GetFileName(rootEntry.Replace('/', Path.DirectorySeparatorChar));
            if (rootEntry.Length == 0 || leaf.Length == 0) { error = "no folder name"; return null; }

            string stage = Path.Combine(AppTemp.Root(), "KillerShell", "archive",
                                        Guid.NewGuid().ToString("N")[..8]);
            string root = Path.Combine(stage, leaf);
            try
            {
                Directory.CreateDirectory(root);
                if (!ExtractFolderChildren(archivePath, rootEntry, root, out error))
                    throw new IOException(error ?? "could not extract folder");
                return root;
            }
            catch (Exception ex)
            {
                error ??= ex.Message;
                try { if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true); } catch { }
                return null;
            }
        }

        /// <summary>Extracts to a private sibling directory and gives the caller ownership until
        /// it publishes the completed extraction or disposes of it.</summary>
        internal static PendingExtraction? StageExtraction(string archivePath, string parent, string? folderName,
                                                           CancellationToken ct, out string? error,
                                                           Func<string, Stream>? outputFactory = null)
        {
            error = null;
            string? stage = null;
            try
            {
                stage = CreateExtractionStage(parent, ct);
                File.SetAttributes(stage, File.GetAttributes(stage) | FileAttributes.Hidden);
                // The contents keep their ordinary attributes when moved out of the hidden stage.
                string contents = Path.Combine(stage, "contents");
                if (!ExtractAll(archivePath, contents, ct, out error, outputFactory)) return null;
                ct.ThrowIfCancellationRequested();
                var pending = new PendingExtraction(stage, contents, parent, folderName);
                stage = null;
                return pending;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { error ??= ex.Message; return null; }
            finally
            {
                if (stage != null) DeleteExtractionStage(stage);
            }
        }

        private static string CreateExtractionStage(string parent, CancellationToken ct)
        {
            const int ErrorFileExists = 80;
            const int ErrorAlreadyExists = 183;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                string stage = Path.GetFullPath(Path.Combine(parent, ".ksextract-" + Guid.NewGuid().ToString("N")[..8]));
                string nativePath = stage;
                if (stage.Length >= 248 && !stage.StartsWith(@"\\?\", StringComparison.Ordinal))
                    nativePath = stage.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + stage[2..] : @"\\?\" + stage;

                // Unlike Directory.CreateDirectory, CreateDirectoryW fails if the name is taken.
                if (CreateDirectoryW(nativePath, IntPtr.Zero)) return stage;
                int error = Marshal.GetLastWin32Error();
                if (error != ErrorFileExists && error != ErrorAlreadyExists) throw new Win32Exception(error);
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateDirectoryW(string path, IntPtr securityAttributes);

        private static void DeleteExtractionStage(string stage)
        {
            try { Directory.Delete(stage, recursive: true); } catch { }
        }

        internal sealed class PendingExtraction : IDisposable
        {
            private string? _stage;
            private readonly string _contents;
            private readonly string _parent;
            private readonly string? _folderName;

            internal PendingExtraction(string stage, string contents, string parent, string? folderName)
            {
                _stage = stage;
                _contents = contents;
                _parent = parent;
                _folderName = folderName;
            }

            internal string Publish()
            {
                if (_stage == null) throw new ObjectDisposedException(nameof(PendingExtraction));
                if (_folderName != null)
                    return Path.GetFileName(MoveToFreeName(_contents, Path.Combine(_parent, _folderName), folder: true));

                foreach (string item in Directory.GetFileSystemEntries(_contents))
                    MoveToFreeName(item, Path.Combine(_parent, Path.GetFileName(item)), Directory.Exists(item));
                return _parent;
            }

            public void Dispose()
            {
                string? stage = _stage;
                _stage = null;
                if (stage != null) DeleteExtractionStage(stage);
            }
        }

        private static string MoveToFreeName(string source, string proposed, bool folder)
        {
            while (true)
            {
                string target = FreeName(proposed, folder);
                try
                {
                    if (folder) Directory.Move(source, target);
                    else File.Move(source, target);
                    return target;
                }
                catch (IOException) when (File.Exists(target) || Directory.Exists(target))
                {
                    // A concurrent creator won this name. Pick another without touching it.
                }
            }
        }

        /// <summary>Chooses an unused numbered name. A folder keeps its whole name, dots included.</summary>
        internal static string FreeName(string path, bool folder = false)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path) ?? string.Empty;
            string stem = folder ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
            string ext = folder ? string.Empty : path.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)
                ? ".tar.gz" : Path.GetExtension(path);
            if (!folder && ext == ".tar.gz") stem = Path.GetFileName(path)[..^7];
            int n = 2;
            string candidate;
            do { candidate = Path.Combine(dir, stem + " (" + n++ + ")" + ext); }
            while (File.Exists(candidate) || Directory.Exists(candidate));
            return candidate;
        }

        /// <summary>Extracts the whole archive into <paramref name="destination"/>, which is
        /// created if needed. Every target is containment-checked the same way the drag-out
        /// extraction is, so a traversing entry name cannot write outside it.</summary>
        internal static bool ExtractAll(string archivePath, string destination,
                                        System.Threading.CancellationToken ct, out string? error,
                                        Func<string, Stream>? outputFactory = null,
                                        ExtractionLimits? limits = null)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(destination);
                return ExtractAllSinglePass(archivePath, destination, out error, ct, outputFactory,
                                            new ExtractionBudget(archivePath, limits ?? ExtractionLimits.Default));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                error ??= ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Extract All in two reads of the archive however many entries it holds: one to list
        /// and check every target, one to write them. Reopening per entry (the folder-by-folder
        /// path the drag-out still uses) made a large tgz decompress from the start once per file.
        /// </summary>
        /// <remarks>
        /// Every destination is checked before anything is written, as before: a name that
        /// escapes the destination, or two archive paths (files or folders) that differ only in
        /// case and so land on one Windows path, refuses the whole extraction.
        /// </remarks>
        private static bool ExtractAllSinglePass(string archivePath, string destination, out string? error,
                                                 CancellationToken ct, Func<string, Stream>? outputFactory,
                                                 ExtractionBudget budget)
        {
            error = null;
            var entries = ReadEntries(archivePath, ct).ToList();

            string root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar)
                          + Path.DirectorySeparatorChar;
            // Windows path -> the archive path that claims it. Folders are claimed both by their
            // own entries and as the parents of every file, since most zips store no folder entries.
            var claims = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var folders = new List<string>();
            var files = new Dictionary<string, string>(StringComparer.Ordinal);   // archive path -> target

            bool Claim(string archive, string target)
            {
                if (claims.TryGetValue(target, out string? owner))
                    return string.Equals(owner, archive, StringComparison.Ordinal);
                claims[target] = archive;
                return true;
            }

            foreach (var e in entries)
            {
                ct.ThrowIfCancellationRequested();
                string[] parts = e.EntryPath.Split('/');

                // One segment at a time, as Windows resolves each folder it creates: a name
                // such as "docs " loses its trailing space only when it is the last segment.
                var levels = new string[parts.Length];
                string at = destination;
                bool escaped = false;
                for (int i = 0; i < parts.Length; i++)
                {
                    at = Path.GetFullPath(Path.Combine(at, parts[i]));
                    if (!at.StartsWith(root, StringComparison.OrdinalIgnoreCase)) { escaped = true; break; }
                    levels[i] = at;
                }
                if (escaped)
                {
                    error = "entry escaped extraction folder";
                    return false;
                }
                string target = levels[parts.Length - 1];

                int folderParts = e.IsDirectory ? parts.Length : parts.Length - 1;
                for (int i = 1; i <= folderParts; i++)
                {
                    string archiveFolder = string.Join("/", parts, 0, i) + "/";
                    string folderTarget = levels[i - 1];
                    if (claims.TryGetValue(folderTarget, out string? seen) && string.Equals(seen, archiveFolder, StringComparison.Ordinal)) continue;
                    if (!Claim(archiveFolder, folderTarget)) { error = "archive entries map to the same output path"; return false; }
                    folders.Add(folderTarget);
                }
                if (e.IsDirectory) continue;

                if (files.ContainsKey(e.EntryPath) || !Claim(e.EntryPath, target))
                {
                    error = "archive entries map to the same output path";
                    return false;
                }
                files[e.EntryPath] = target;
            }

            foreach (string folder in folders)
            {
                ct.ThrowIfCancellationRequested();
                Directory.CreateDirectory(folder);
            }

            void Write(string target, Stream input)
            {
                try
                {
                    using (var output = (outputFactory ?? CreateExtractionOutput)(target)) CopyExtraction(input, output, ct, budget);
                    ct.ThrowIfCancellationRequested();
                }
                catch (Exception ex) when (ex is OperationCanceledException || ex is ExtractionLimitException)
                {
                    try { File.Delete(target); } catch { }
                    throw;
                }
                CopyDownloadMark(archivePath, target);
            }

            if (files.Count == 0) return true;

            bool tar = archivePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)
                       || archivePath.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase)
                       || archivePath.EndsWith(".tar", StringComparison.OrdinalIgnoreCase);
            if (tar)
            {
                try { return ExtractTarFiles(archivePath, files, Write, ct); }
                catch (InvalidDataException ex) when (ex.Message == "entry not found") { error = ex.Message; return false; }
            }

            if (archivePath.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
            {
                using var fs = OpenArchiveFile(archivePath);
                using var gz = new GZipStream(fs, CompressionMode.Decompress);
                Write(files.Values.First(), gz);
                return true;
            }

            using (var zip = OpenZip(archivePath))
            {
                var written = new HashSet<string>(StringComparer.Ordinal);
                foreach (var entry in zip.Entries)
                {
                    ct.ThrowIfCancellationRequested();
                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                    string p = Normalize(entry.FullName);
                    if (!files.TryGetValue(p, out string? target) || !written.Add(p)) continue;
                    using var input = entry.Open();
                    Write(target, input);
                }
                if (written.Count < files.Count) { error = "entry not found"; return false; }
            }
            return true;
        }

        /// <summary>One sequential read of a tar or tgz, writing every listed file as it passes.</summary>
        private static bool ExtractTarFiles(string archivePath, Dictionary<string, string> files,
                                            Action<string, Stream> write, CancellationToken ct)
        {
            using FileStream file = OpenArchiveFile(archivePath);
            using Stream s = archivePath.EndsWith(".tar", StringComparison.OrdinalIgnoreCase)
                ? file
                : new GZipStream(file, CompressionMode.Decompress);

            var header = new byte[TarBlock];
            var buf = new byte[81920];
            var metadata = new TarMetadata();
            var written = new HashSet<string>(StringComparer.Ordinal);

            while (ReadExactly(s, header, TarBlock, ct))
            {
                bool allZero = true;
                for (int i = 0; i < TarBlock && allZero; i++) if (header[i] != 0) allZero = false;
                if (allZero) break;

                string name = TarString(header, 0, 100);
                string prefix = TarString(header, 345, 155);
                if (prefix.Length > 0) name = prefix + "/" + name;

                long size = TarOctal(header, 124, 12);
                char type = (char)header[156];

                if (type == 'L' || type == 'x' || type == 'X' || type == 'g')
                {
                    if (size < 0 || size > MaxTarMetadataSize)
                        throw new InvalidDataException("tar metadata size exceeds the supported limit");
                    var metaBuf = new byte[size];
                    if (!ReadExactly(s, metaBuf, (int)size, ct))
                        throw new InvalidDataException("truncated tar metadata");
                    metadata.Read(metaBuf, type);
                    SkipPadding(s, size, buf, ct);
                    continue;
                }

                metadata.Apply(ref name, ref size);
                string p = Normalize(name);
                if ((type == '0' || type == '\0') && files.TryGetValue(p, out string? target) && written.Add(p))
                {
                    using var payload = new TarPayload(s, size, ct);
                    write(target, payload);
                    if (payload.Remaining > 0) throw new InvalidDataException("truncated tar payload");
                }
                else
                {
                    long skipLeft = size;
                    while (skipLeft > 0)
                    {
                        int n = (int)Math.Min(buf.Length, skipLeft);
                        if (!ReadExactly(s, buf, n, ct)) throw new InvalidDataException("truncated tar payload");
                        skipLeft -= n;
                    }
                }
                SkipPadding(s, size, buf, ct);
            }
            if (written.Count < files.Count) throw new InvalidDataException("entry not found");
            return true;
        }

        /// <summary>A read-only window of exactly one tar entry's bytes over the archive stream.</summary>
        private sealed class TarPayload : Stream
        {
            private readonly Stream inner;
            private readonly long size;
            private readonly CancellationToken ct;

            internal TarPayload(Stream inner, long size, CancellationToken ct)
            {
                this.inner = inner;
                this.size = size;
                this.ct = ct;
                Remaining = size;
            }

            internal long Remaining { get; private set; }

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (Remaining <= 0) return 0;
                ct.ThrowIfCancellationRequested();
                int n = inner.Read(buffer, offset, (int)Math.Min(count, Remaining));
                if (n <= 0) throw new InvalidDataException("truncated tar payload");
                Remaining -= n;
                return n;
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => size;
            public override long Position { get => size - Remaining; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            // Never closes the archive stream under the reader.
            protected override void Dispose(bool disposing) { }
        }

        private static bool ExtractFolderChildren(string archivePath, string entryPath,
                                                  string destination, out string? error,
                                                  System.Threading.CancellationToken ct = default,
                                                  Func<string, Stream>? outputFactory = null)
        {
            ct.ThrowIfCancellationRequested();
            var children = List(archivePath, entryPath, out error, ct);
            if (error != null) return false;

            string root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar)
                          + Path.DirectorySeparatorChar;
            // Archive names are case-sensitive, but Windows output paths can collide.
            // Validate every sibling destination before writing any of them.
            var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var child in children)
            {
                ct.ThrowIfCancellationRequested();
                string target = Path.GetFullPath(Path.Combine(destination, child.Name));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    error = "entry escaped extraction folder";
                    return false;
                }
                if (!targets.Add(target))
                {
                    error = "archive entries map to the same output path";
                    return false;
                }
            }

            foreach (var child in children)
            {
                ct.ThrowIfCancellationRequested();
                string target = Path.GetFullPath(Path.Combine(destination, child.Name));
                if (child.IsDirectory)
                {
                    Directory.CreateDirectory(target);
                    if (!ExtractFolderChildren(archivePath, child.EntryPath, target, out error, ct, outputFactory))
                        return false;
                }
                else
                {
                    if (!ExtractEntryTo(archivePath, child.EntryPath, target, out error, outputFactory, ct)) return false;
                }
            }
            ct.ThrowIfCancellationRequested();
            return true;
        }

        private static bool ExtractFromTar(string archivePath, string entryPath, string dest,
                                            ExtractionBudget budget,
                                            Func<string, Stream>? outputFactory = null, CancellationToken ct = default)
        {
            string want = entryPath.Trim('/');
            using FileStream file = OpenArchiveFile(archivePath);
            using Stream s = archivePath.EndsWith(".tar", StringComparison.OrdinalIgnoreCase)
                ? file
                : new GZipStream(file, CompressionMode.Decompress);

            var header = new byte[TarBlock];
            var buf = new byte[81920];
            var metadata = new TarMetadata();

            while (ReadExactly(s, header, TarBlock, ct))
            {
                bool allZero = true;
                for (int i = 0; i < TarBlock && allZero; i++) if (header[i] != 0) allZero = false;
                if (allZero) return false;

                string name = TarString(header, 0, 100);
                string prefix = TarString(header, 345, 155);
                if (prefix.Length > 0) name = prefix + "/" + name;

                long size = TarOctal(header, 124, 12);
                char type = (char)header[156];

                if (type == 'L' || type == 'x' || type == 'X' || type == 'g')
                {
                    if (size < 0 || size > MaxTarMetadataSize)
                        throw new InvalidDataException("tar metadata size exceeds the supported limit");
                    var metaBuf = new byte[size];
                    if (!ReadExactly(s, metaBuf, (int)size, ct))
                        throw new InvalidDataException("truncated tar metadata");
                    metadata.Read(metaBuf, type);
                    SkipPadding(s, size, buf, ct);
                    continue;
                }

                metadata.Apply(ref name, ref size);
                bool match = string.Equals(Normalize(name), want, StringComparison.Ordinal)
                             && (type == '0' || type == '\0');

                if (match)
                {
                    using var outFs = (outputFactory ?? CreateExtractionOutput)(dest);
                    long remaining = size;
                    while (remaining > 0)
                    {
                        int n = (int)Math.Min(buf.Length, remaining);
                        if (!ReadExactly(s, buf, n, ct)) return false;
                        budget.Spend(n);
                        outFs.Write(buf, 0, n);
                        ct.ThrowIfCancellationRequested();
                        remaining -= n;
                    }
                    return true;
                }

                long skipLeft = size;
                while (skipLeft > 0)
                {
                    int n = (int)Math.Min(buf.Length, skipLeft);
                    if (!ReadExactly(s, buf, n, ct)) return false;
                    skipLeft -= n;
                }
                SkipPadding(s, size, buf, ct);
            }
            return false;
        }

        // ── Path hygiene ─────────────────────────────────────────
        /// <summary>
        /// Archive-internal path: forward slashes, no leading or trailing slash, no "." or ".."
        /// segments.
        /// </summary>
        /// <remarks>
        /// Dropping ".." is a security measure, not tidiness. A crafted archive with entries
        /// like "../../windows/system32/x.dll" is the Zip Slip attack: extract that name
        /// relative to a destination folder and it writes OUTSIDE it. Normalizing here means
        /// no caller can be handed a traversing path in the first place, and ExtractToTemp
        /// takes only the leaf name on top of that.
        /// </remarks>
        private static string Normalize(string entryName)
        {
            string p = entryName.Replace('\\', '/').Trim('/');
            if (p.Length == 0) return "";
            // "//" too: an empty segment names the same place as none, and left in it splits the
            // path into a blank folder name that Extract All cannot write.
            if (p.IndexOf("..", StringComparison.Ordinal) < 0 && p.IndexOf("./", StringComparison.Ordinal) < 0
                && p.IndexOf("//", StringComparison.Ordinal) < 0)
                return p;

            var parts = p.Split('/')
                         .Where(seg => seg.Length > 0 && seg != "." && seg != "..");
            return string.Join("/", parts);
        }
    }
}
