using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace KillerShell.Services
{
    /// <summary>
    /// The clipboard history on disk: a folder with one file for each entry, under a random name. Both parts of a file are
    /// encrypted for the Windows account. The first has what the list shows, so listing and deleting never need the second,
    /// which has the content.
    /// </summary>
    /// <remarks>The taskbar writes here, and every KillerShell window deletes here when it starts and when the history is cleared
    /// or turned off. They take turns, so nothing that was deleted is written again.</remarks>
    internal sealed class ClipFiles(string folder)
    {
        private const string Ending = ".clip", Half = ".new";
        private static readonly byte[] Mark = Encoding.ASCII.GetBytes("KSC1");

        private readonly string _turn = TurnOf(folder);

        /// <summary>An entry as its file has it, with the print of its text.</summary>
        internal sealed record Head(ClipEntry Entry, byte[] Print);

        private string PathOf(string id) => Path.Combine(folder, id + Ending);

        /// <summary>Writes an entry. Without a content only its first part, and the content stays as it is.</summary>
        /// <param name="wanted">Asked once nobody else can write or delete here.</param>
        /// <returns>False when the disk refused it, and true when it is there or isn't wanted any more.</returns>
        internal bool Write(Head head, ClipContent? content, Func<bool> wanted)
        {
            string id = head.Entry.Id, path = PathOf(id), half = Path.Combine(folder, id + Half);
            byte[] first = Seal(PackHead(head), id, 0);
            byte[]? second = content == null ? null : Seal(PackContent(content), id, 1);
            return InTurn(() =>
            {
                if (!wanted()) return true;
                try
                {
                    Directory.CreateDirectory(folder);
                    if (second == null)
                    {
                        byte[] whole = File.ReadAllBytes(path);
                        int from = ContentAt(whole);
                        second = new byte[whole.Length - from];
                        Buffer.BlockCopy(whole, from, second, 0, second.Length);
                    }
                    using (var file = new FileStream(half, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        file.Write(Mark, 0, Mark.Length);
                        file.Write(BitConverter.GetBytes(first.Length), 0, 4);
                        file.Write(first, 0, first.Length);
                        file.Write(second, 0, second.Length);
                    }
                    if (File.Exists(path)) File.Replace(half, path, null);
                    else File.Move(half, path);
                    return true;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    Delete(half);
                    return false;
                }
            }, late: () => false);
        }

        /// <summary>What an entry holds. Null when its file is gone or can't be read right now.</summary>
        /// <exception cref="CryptographicException">The file is damaged (<see cref="IsDamage"/>), or Windows has no key for it.</exception>
        /// <exception cref="InvalidDataException">The file is damaged.</exception>
        internal ClipContent? Read(string id)
        {
            byte[] whole;
            try { whole = InTurn(() => File.ReadAllBytes(PathOf(id))); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
            int from = ContentAt(whole);
            byte[] sealedContent = new byte[whole.Length - from];
            Buffer.BlockCopy(whole, from, sealedContent, 0, sealedContent.Length);
            return UnpackContent(Open(sealedContent, id, 1));
        }

        /// <summary>Whether a file that couldn't be read never can be. Any other answer of Windows is about the account's key, which
        /// can come back: after a password reset, for example, once the company's network can be reached.</summary>
        internal static bool IsDamage(Exception error)
            => error is InvalidDataException || error is CryptographicException { HResult: unchecked((int)0x8007000D) or unchecked((int)0x80070057) };   // invalid data, invalid parameter

        internal bool Exists(string id) => File.Exists(PathOf(id));

        /// <summary>Everything in the folder that isn't known yet, and the names of all that is there. What is damaged is deleted, and
        /// so are files that were never finished.</summary>
        internal (IReadOnlyList<Head> Found, HashSet<string> There) Look(HashSet<string> known, IReadOnlyCollection<string> unwanted) => InTurn(() =>
        {
            var found = new List<Head>();
            var there = new HashSet<string>();
            string[] files;
            try { files = Directory.Exists(folder) ? Directory.GetFiles(folder) : []; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return (found, known); }
            foreach (string file in files.Where(IsOurs))
            {
                string id = Path.GetFileNameWithoutExtension(file);
                bool half = file.EndsWith(Half, StringComparison.OrdinalIgnoreCase);
                if (half || unwanted.Contains(id))
                {
                    if (!Delete(file) && !half) there.Add(id);
                    continue;
                }
                there.Add(id);
                if (known.Contains(id)) continue;
                try { found.Add(ReadHead(file, id)); }
                catch (Exception error) when (IsDamage(error))
                {
                    there.Remove(id);
                    Delete(file);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException) { }   // in use, or without its key right now
            }
            return (found, there);
        });

        /// <returns>The ones that are still there, because something has them open.</returns>
        internal IReadOnlyList<string> Delete(IReadOnlyCollection<string> ids)
            => ids.Count == 0 ? [] : InTurn(() => (IReadOnlyList<string>)[.. ids.Where(id => !Delete(PathOf(id)))]);

        /// <summary>Deletes all of it, and the folder unless something else is in there.</summary>
        /// <returns>The ones that are still there, because something has them open.</returns>
        internal IReadOnlyList<string> Erase() => InTurn(() =>
        {
            var left = new List<string>();
            try
            {
                if (!Directory.Exists(folder)) return left;
                foreach (string file in Directory.GetFiles(folder).Where(IsOurs))
                    if (!Delete(file)) left.Add(Path.GetFileNameWithoutExtension(file));
                if (Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return left;
        });

        private static bool IsOurs(string file)
            => Path.GetExtension(file).ToLowerInvariant() is Ending or Half && Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out _);

        private static bool Delete(string file)
        {
            for (int tries = 0; ; tries++)
            {
                try { File.Delete(file); return true; }
                catch (DirectoryNotFoundException) { return true; }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    if (tries == 5) return false;
                    Thread.Sleep(40);   // a virus scanner looks at a new file for a moment
                }
            }
        }

        // ── Taking turns ────────────────────────────────────────────────────────────────────────

        private static string TurnOf(string folder)
        {
            using var sha = SHA256.Create();
            return @"Local\KillerShell.Clipboard." + BitConverter.ToString(sha.ComputeHash(Encoding.Unicode.GetBytes(folder.ToLowerInvariant())), 0, 16).Replace("-", "");
        }

        /// <param name="late">What to do instead when another process doesn't finish. Without it the work is done anyway, which is right
        /// for reading and deleting.</param>
        private T InTurn<T>(Func<T> work, Func<T>? late = null)
        {
            // An administrator's window makes it for its ordinary half too, which Windows would otherwise keep out.
            using var identity = WindowsIdentity.GetCurrent();
            var open = new MutexSecurity();
            open.AddAccessRule(new MutexAccessRule(identity.User!, MutexRights.FullControl, AccessControlType.Allow));
            using var turn = new Mutex(false, _turn, out _, open);
            bool mine = false;
            try
            {
                try { mine = turn.WaitOne(10000); }
                catch (AbandonedMutexException) { mine = true; }   // its owner crashed
                return mine || late == null ? work() : late();
            }
            finally { if (mine) turn.ReleaseMutex(); }
        }

        // ── Inside a file ───────────────────────────────────────────────────────────────────────

        // The name goes in too, so a part can't stand in another entry's file.
        private static byte[] Salt(string id, byte part) => [.. Encoding.ASCII.GetBytes(id), part];
        private static byte[] Seal(byte[] plain, string id, byte part) => ProtectedData.Protect(plain, Salt(id, part), DataProtectionScope.CurrentUser);
        private static byte[] Open(byte[] closed, string id, byte part) => ProtectedData.Unprotect(closed, Salt(id, part), DataProtectionScope.CurrentUser);

        private static int ContentAt(byte[] whole)
        {
            int head = whole.Length < 8 || !whole.Take(4).SequenceEqual(Mark) ? -1 : BitConverter.ToInt32(whole, 4);
            return head <= 0 || head > whole.Length - 8 ? throw new InvalidDataException() : 8 + head;
        }

        private static Head ReadHead(string path, string id)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var reader = new BinaryReader(file);
            byte[] start = reader.ReadBytes(8);
            int length = start.Length < 8 || !start.Take(4).SequenceEqual(Mark) ? -1 : BitConverter.ToInt32(start, 4);
            if (length <= 0 || length > file.Length - 8) throw new InvalidDataException();
            return UnpackHead(Open(reader.ReadBytes(length), id, 0), id);
        }

        private static byte[] PackHead(Head head)
        {
            using var memory = new MemoryStream();
            using var writer = new BinaryWriter(memory);
            writer.Write(head.Entry.Time.Ticks);
            writer.Write(head.Entry.Pinned);
            writer.Write(head.Entry.Length);
            writer.Write(head.Entry.Bytes);
            writer.Write(head.Entry.Formatted);
            writer.Write((byte)head.Entry.Kind);
            writer.Write(head.Entry.Look?.Width ?? 0);
            writer.Write(head.Entry.Look?.Height ?? 0);
            Write(writer, head.Entry.Look?.Preview);
            Write(writer, head.Print);
            Write(writer, Raw(head.Entry.Start));
            writer.Flush();
            return memory.ToArray();
        }

        private static Head UnpackHead(byte[] plain, string id)
        {
            using var reader = new BinaryReader(new MemoryStream(plain));
            try
            {
                var time = new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
                bool pinned = reader.ReadBoolean();
                int length = reader.ReadInt32();
                long bytes = reader.ReadInt64();
                bool formatted = reader.ReadBoolean();
                var kind = Kind(reader);
                var (width, height) = (reader.ReadInt32(), reader.ReadInt32());
                var look = Bytes(reader) is { } preview ? new ClipLook(width, height, preview) : null;
                byte[] print = Bytes(reader) ?? throw new InvalidDataException();
                return new Head(new ClipEntry(id, time, pinned, Text(Bytes(reader)), length, bytes, formatted, kind, look), print);
            }
            catch (Exception error) when (error is EndOfStreamException or ArgumentOutOfRangeException) { throw new InvalidDataException(error.Message, error); }
        }

        private static byte[] PackContent(ClipContent content)
        {
            using var memory = new MemoryStream();
            using var writer = new BinaryWriter(memory);
            writer.Write((byte)content.Kind);
            Write(writer, Raw(content.Text));
            Write(writer, content.Rich);
            Write(writer, content.Html);
            Write(writer, content.Picture);
            writer.Flush();
            return memory.ToArray();
        }

        private static ClipContent UnpackContent(byte[] plain)
        {
            using var reader = new BinaryReader(new MemoryStream(plain));
            try
            {
                var kind = Kind(reader);
                return new ClipContent(Text(Bytes(reader)), Bytes(reader), Bytes(reader), kind, Bytes(reader));
            }
            catch (EndOfStreamException error) { throw new InvalidDataException(error.Message, error); }
        }

        private static ClipKind Kind(BinaryReader reader) => reader.ReadByte() is var kind and <= (byte)ClipKind.Picture ? (ClipKind)kind : throw new InvalidDataException();

        private static void Write(BinaryWriter writer, byte[]? bytes)
        {
            writer.Write(bytes?.Length ?? -1);
            if (bytes != null) writer.Write(bytes);
        }

        private static byte[]? Bytes(BinaryReader reader)
        {
            int length = reader.ReadInt32();
            if (length < 0) return null;
            byte[] bytes = reader.ReadBytes(length);
            return bytes.Length == length ? bytes : throw new InvalidDataException();
        }

        // Letter by letter as it was copied. An encoding would change half a character, which a program can put on the clipboard.
        internal static byte[] Raw(string text)
        {
            byte[] bytes = new byte[2 * text.Length];
            Buffer.BlockCopy(text.ToCharArray(), 0, bytes, 0, bytes.Length);
            return bytes;
        }

        private static string Text(byte[]? bytes) => bytes == null ? "" : Text(bytes, bytes.Length);

        internal static string Text(byte[] bytes, int length)
        {
            char[] letters = new char[length / 2];
            Buffer.BlockCopy(bytes, 0, letters, 0, 2 * letters.Length);
            return new string(letters);
        }
    }
}
