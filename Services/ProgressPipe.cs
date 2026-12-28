using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading.Tasks;

namespace KillerShell.Services
{
    /// <summary>
    /// Hears how far a script run as administrator is (AdminTask), line by line. The script only writes, and KillerShell only
    /// listens, so nothing here can tell the administrator's side to do anything. A script that can't reach it goes on without it.
    /// </summary>
    internal sealed class ProgressPipe : IDisposable
    {
        private readonly NamedPipeServerStream _server;

        internal string Name { get; } = "KillerShell-progress-" + Guid.NewGuid().ToString("N");

        /// <param name="told">Hears each line, on a thread of its own.</param>
        internal ProgressPipe(Action<string> told)
        {
            _server = new NamedPipeServerStream(Name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, OnlyUs());
            _ = Listen(told);
        }

        /// <summary>This account and the administrators, on this PC only.</summary>
        internal static PipeSecurity OnlyUs()
        {
            var security = new PipeSecurity();
            using var identity = WindowsIdentity.GetCurrent();
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            security.AddAccessRule(new PipeAccessRule(identity.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
            return security;
        }

        private async Task Listen(Action<string> told)
        {
            try
            {
                await _server.WaitForConnectionAsync().ConfigureAwait(false);
                using var lines = new StreamReader(_server);
                while (await lines.ReadLineAsync().ConfigureAwait(false) is { } line) told(line);
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException) { /* the script is done */ }
        }

        /// <summary>What a script starts with, to have a Say that writes to this pipe.</summary>
        internal static string Open(string name, int wait = 5000)
            => "$out=$null;try{$pipe=[IO.Pipes.NamedPipeClientStream]::new('.','" + name + "',[IO.Pipes.PipeDirection]::Out,[IO.Pipes.PipeOptions]::None,[Security.Principal.TokenImpersonationLevel]::Anonymous);"
                + "$pipe.Connect(" + wait + ");$out=[IO.StreamWriter]::new($pipe);$out.AutoFlush=$true}catch{$out=$null};"
                + "function Say($line){if($out){try{$out.WriteLine($line)}catch{}}};";

        public void Dispose() => _server.Dispose();
    }
}
