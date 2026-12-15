using System;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace KillerShell.Services
{
    internal static class ElevatedSave
    {
        internal const string PayloadPrefix = "KillerShell-save-v2-";
        internal const int MaximumBytes = 32 * 1024 * 1024; // EditorTabs.MaxEditBytes
        internal const int TimeoutMilliseconds = 10000;

        private static bool ValidPipe(string name) => name.Length == PayloadPrefix.Length + 32
            && name.StartsWith(PayloadPrefix, StringComparison.Ordinal)
            && Guid.TryParseExact(name.Substring(PayloadPrefix.Length), "N", out _);

        internal static int Run(string[] args)
        {
            if (args.Length != 6 || !ValidPipe(args[1]) || !ElevatedSaveResponse.ValidName(args[4])) return 1;

            try
            {
                ElevatedStart.Enter();
                using var identity = WindowsIdentity.GetCurrent();
                if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)
                    || !GetTokenInformation(identity.Token, 20 /* TokenElevation */, out int elevated, 4, out _)
                    || elevated == 0) throw new UnauthorizedAccessException();
                ReviewAndSave(args[1], args[2], args[3], args[5], message =>
                    MessageBox.Show(message, "KillerShell | " + LocaleManager.Loc("Str_Card_AsAdmin"),
                        MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes);
                ElevatedSaveResponse.Send(args[4], string.Empty);
                return 0;
            }
            catch (Exception error)
            {
                ElevatedSaveResponse.Send(args[4], error.Message);
                return error is DiskChangedException ? VerifiedFile.ChangedOnDiskExit : 1;
            }
        }

        internal static void ReviewAndSave(string pipeName, string target, string hash, string baseline,
            Func<string, bool> confirm)
        {
            if (!ValidPipe(pipeName)) throw new InvalidDataException();
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.In,
                PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
            client.Connect(2000);
            ReviewAndSave(client, target, hash, baseline, confirm);
        }

        // The caller controls both the bytes and their digest. Only the administrator's
        // decision on this exact open file and this in-memory copy authorizes the write.
        internal static void ReviewAndSave(Stream input, string target, string hash, string baseline,
            Func<string, bool> confirm)
        {
            if (!IsHash(hash) || (baseline != "-" && !IsHash(baseline))) throw new InvalidDataException();
            Task<byte[]> transfer = ReadFrameAsync(input);
            if (Task.WhenAny(transfer, Task.Delay(TimeoutMilliseconds)).GetAwaiter().GetResult() != transfer)
            {
                _ = transfer.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                throw new TimeoutException();
            }
            byte[] data = transfer.GetAwaiter().GetResult();
            string digest = VerifiedFile.Sha256(data);
            if (!string.Equals(digest, hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();

            using var destination = ElevatedSaveTarget.Open(target);
            string resolved = destination.Verify();
            string prompt = LocaleManager.Loc("Str_Btn_Replace") + "?\n" + resolved
                + "\n\n" + LocaleManager.Loc("Str_Sys_Size") + "  " + data.Length.ToString(CultureInfo.InvariantCulture)
                + " B\nSHA-256  " + digest + "\n\n" + LocaleManager.Loc("Str_Preview_Name")
                + "\n" + Preview(data);
            if (!confirm(prompt)) throw new OperationCanceledException(LocaleManager.Loc("Str_Status_ElevationDeclined"));
            if (destination.Verify() != resolved) throw new IOException();
            SafeFileWrite.WriteInPlaceCore(resolved, data, destination.Stream, baseline == "-" ? null : baseline);
        }

        private static bool IsHash(string value) => value.Length == 64 && Array.TrueForAll(value.ToCharArray(), Uri.IsHexDigit);

        private static string Preview(byte[] bytes)
        {
            // Keep control codes, line breaks and directional formatting out of the prompt.
            // An ASCII byte preview also preserves malformed and non-UTF-8 input unambiguously.
            var text = new StringBuilder();
            int count = Math.Min(bytes.Length, 96);
            for (int i = 0; i < count; i++)
            {
                byte b = bytes[i];
                if (b >= 32 && b <= 126 && b != '\\') text.Append((char)b);
                else text.Append(@"\x").Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
            if (count < bytes.Length) text.Append("\n").Append(LocaleManager.Loc("Str_Preview_Partial"));
            return text.ToString();
        }

        private static async Task<byte[]> ReadFrameAsync(Stream source)
        {
            async Task<byte[]> ReadExactly(int length)
            {
                var buffer = new byte[length];
                int offset = 0;
                while (offset < length)
                {
                    int count = await source.ReadAsync(buffer, offset, length - offset).ConfigureAwait(false);
                    if (count == 0) throw new EndOfStreamException();
                    offset += count;
                }
                return buffer;
            }

            int length = BitConverter.ToInt32(await ReadExactly(4).ConfigureAwait(false), 0);
            if (length < 0 || length > MaximumBytes) throw new InvalidDataException();
            return await ReadExactly(length).ConfigureAwait(false);
        }

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr token, int informationClass,
            out int elevation, int size, out int returned);
    }
}
