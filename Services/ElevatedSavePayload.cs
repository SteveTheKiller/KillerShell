using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace KillerShell.Services
{
    /// <summary>One local transfer. Only the launched child may receive document bytes.</summary>
    internal sealed class ElevatedSavePayload : IDisposable
    {
        internal string Name { get; } = ElevatedSave.PayloadPrefix + Guid.NewGuid().ToString("N");
        private readonly NamedPipeServerStream _server;

        internal ElevatedSavePayload()
        {
            _server = new NamedPipeServerStream(Name, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous, 4096, 4096, ElevatedSaveResponse.LocalSecurity());
        }

        internal async Task<bool> SendAsync(Process helper, byte[] bytes)
        {
            async Task<bool> Transfer()
            {
                await _server.WaitForConnectionAsync().ConfigureAwait(false);
                if (!GetNamedPipeClientProcessId(_server.SafePipeHandle, out uint clientPid)) return false;
                return await SendFrameAsync(_server, helper, clientPid, bytes).ConfigureAwait(false);
            }

            try
            {
                Task<bool> transfer = Transfer();
                if (await Task.WhenAny(transfer, Task.Delay(ElevatedSave.TimeoutMilliseconds)).ConfigureAwait(false) != transfer)
                    _ = transfer.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                else if (await transfer.ConfigureAwait(false)) return true;
            }
            catch { /* A disconnected or unverified client must leave the editor dirty. */ }
            Dispose();
            return false;
        }

        internal static async Task<bool> SendFrameAsync(Stream output, Process helper, uint clientPid, byte[] bytes)
        {
            if (bytes.Length > ElevatedSave.MaximumBytes || clientPid != helper.Id || helper.HasExited) return false;
            await output.WriteAsync(BitConverter.GetBytes(bytes.Length), 0, 4).ConfigureAwait(false);
            await output.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
            return true;
        }

        public void Dispose() => _server.Dispose();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint clientProcessId);
    }
}
