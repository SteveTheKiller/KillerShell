using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Threading.Tasks;
using KillerFamily.Deployment;
using Microsoft.Win32.SafeHandles;

namespace KillerShell.Services
{
    /// <summary>What came of something that needs an administrator. Declined: the user said no to Windows' question.</summary>
    internal enum AdminAnswer { Done, Failed, Declined }

    /// <summary>
    /// The administrator's rights for the Windows Update page. The first job asks for them, in KillerShell's own name, and
    /// they last until Settings closes. They belong to a second KillerShell without a window (<see cref="UpdateHelper"/>).
    /// </summary>
    /// <remarks>
    /// <see cref="ProgressPipe"/> only listens, so that nothing can tell an administrator's side what to do. This pipe can,
    /// because otherwise Windows would ask for every single update. What keeps it safe is how little can be said: install the
    /// updates with these ids, out of the ones Windows itself offers, or turn other Microsoft products on or off. An order is a
    /// number and ids in 16 bytes each. No text goes that way, so no script, path or command can. Each side also checks that the
    /// other is the KillerShell it belongs to, but a program that already runs as the user can steer KillerShell's own window,
    /// so that check alone would not be enough.
    /// </remarks>
    /// <param name="start">Starts KillerShell as administrator with these arguments. Tests put their own here.</param>
    internal sealed class UpdateRights(Func<string, Process?> start) : IDisposable
    {
        internal const string Prefix = "KillerShell-updates-";
        internal const byte InstallThese = 1, ProductsOn = 2, ProductsOff = 3;   // the orders
        internal const byte Step = 1, Did = 2, DidNot = 3;                       // the answers
        private const int StartLimit = 60_000;   // counted from the user's yes

        private volatile NamedPipeServerStream? _pipe;
        private volatile bool _closed;

        internal static Process? AsAdministrator(string arguments)
        {
            using var self = Process.GetCurrentProcess();
            return Process.Start(ElevatedRelaunch.Info(self.MainModule!.FileName, arguments));
        }

        /// <summary>Waits for the user and then for Windows, so call these off the window's thread, one after the other.</summary>
        internal AdminAnswer Install(IReadOnlyList<string> ids, Action<UpdateStep> told)
        {
            byte[][] these = [.. ids.Take(byte.MaxValue).Select(id => Guid.Parse(id).ToByteArray())];
            return these.Length == 0 ? AdminAnswer.Failed : Ask([InstallThese, (byte)these.Length, .. these.SelectMany(id => id)], told);
        }

        internal AdminAnswer SetOtherProducts(bool on) => Ask([on ? ProductsOn : ProductsOff], _ => { });

        private AdminAnswer Ask(byte[] order, Action<UpdateStep> told)
        {
            try
            {
                if (_pipe == null) Open();
                var pipe = _pipe!;
                pipe.Write(order, 0, order.Length);
                while (true)
                    switch (pipe.ReadByte())
                    {
                        case Step:
                            byte[] step = Bytes(pipe, 18);
                            told(new(new Guid([.. step.Take(16)]).ToString("D"), step[16] == 1, Math.Min(step[17], (byte)100)));
                            break;
                        case Did: return AdminAnswer.Done;
                        case DidNot: return AdminAnswer.Failed;
                        default: throw new EndOfStreamException();   // the helper is gone
                    }
            }
            catch (Win32Exception error) when (error.NativeErrorCode == InstallerExitCodes.Cancelled) { HangUp(); return AdminAnswer.Declined; }
            catch (Exception error) when (error is Win32Exception or SecurityException or InvalidOperationException or IOException or TimeoutException)
            {
                HangUp();   // the next job asks again
                return AdminAnswer.Failed;
            }
        }

        private void Open()
        {
            string name = Prefix + Guid.NewGuid().ToString("N");
            var (id, started) = UpdateProcess.Current();
            var pipe = _pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, ProgressPipe.OnlyUs());
            if (_closed) throw new ObjectDisposedException(nameof(UpdateRights));
            using var helper = start(string.Join(" ", UpdateHelper.Argument, name, id, started)) ?? throw new InvalidOperationException();
            if (_closed) throw new ObjectDisposedException(nameof(UpdateRights));   // Settings closed while Windows was still asking

            var connected = pipe.WaitForConnectionAsync();
            _ = connected.ContinueWith(late => _ = late.Exception, TaskContinuationOptions.OnlyOnFaulted);
            for (int waited = 0; !connected.IsCompleted && waited < StartLimit && !helper.HasExited; waited += 200) Task.WaitAny([connected], 200);
            if (connected.Status != TaskStatus.RanToCompletion) throw new TimeoutException();
            if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out uint other) || other != helper.Id) throw new SecurityException("Another program answered in the helper's place.");
        }

        private void HangUp()
        {
            _pipe?.Dispose();
            _pipe = null;
        }

        /// <summary>Gives the rights back. An install that is running goes on to its end, since one cut off halfway would be worse.</summary>
        public void Dispose()
        {
            _closed = true;
            _pipe?.Dispose();
        }

        internal static byte[] Bytes(Stream from, int count)
        {
            byte[] bytes = new byte[count];
            for (int at = 0, read; at < count; at += read)
                if ((read = from.Read(bytes, at, count - at)) == 0) throw new EndOfStreamException();
            return bytes;
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint process);
    }

    /// <summary>
    /// The administrator's side of <see cref="UpdateRights"/>. It takes one order after the other from the KillerShell that
    /// started it, and ends when that one hangs up or ends, or says anything but the two jobs.
    /// </summary>
    internal static class UpdateHelper
    {
        internal const string Argument = "--update-helper";

        internal static bool Is(string[] args) => args.Length > 0 && string.Equals(args[0], Argument, StringComparison.OrdinalIgnoreCase);

        internal static int Run(string[] args)
        {
            try
            {
                ElevatedStart.Enter();
                if (!InstallerExitCodes.IsElevated()) return InstallerExitCodes.AccessDenied;
                var (id, started) = UpdateProcess.Current();
                using var self = UpdateProcess.Find(id, started)!;
                Serve(args, self.Path, WindowsUpdates.InstallNow, WindowsUpdates.SetOtherProductsNow);
                return InstallerExitCodes.Success;
            }
            catch (Exception error) { return InstallerExitCodes.FromException(error); }
        }

        /// <param name="program">The file both sides run from.</param>
        internal static void Serve(string[] args, string program, Func<IReadOnlyList<string>, Action<UpdateStep>, bool> install, Func<bool, bool> otherProducts)
        {
            if (args.Length != 4 || !args[1].StartsWith(UpdateRights.Prefix, StringComparison.Ordinal) || !Guid.TryParseExact(args[1].Substring(UpdateRights.Prefix.Length), "N", out _)
                || !int.TryParse(args[2], out int id) || !long.TryParse(args[3], out long started)) return;

            // Anonymous: whoever is at the other end can't borrow the administrator's name.
            using var pipe = new NamedPipeClientStream(".", args[1], PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
            try
            {
                pipe.Connect(10_000);
                if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint other) || other != id || !Runs(program, id, started)) return;
                while (true)
                {
                    Func<Action<UpdateStep>, bool> job;
                    switch (pipe.ReadByte())
                    {
                        case UpdateRights.InstallThese when pipe.ReadByte() is > 0 and int count:
                            byte[] ids = UpdateRights.Bytes(pipe, count * 16);
                            string[] these = [.. Enumerable.Range(0, count).Select(n => new Guid([.. ids.Skip(n * 16).Take(16)]).ToString("D"))];
                            job = told => install(these, told);
                            break;
                        case UpdateRights.ProductsOn: job = _ => otherProducts(true); break;
                        case UpdateRights.ProductsOff: job = _ => otherProducts(false); break;
                        default: return;
                    }
                    Do(pipe, job);
                }
            }
            catch (Exception error) when (error is IOException or TimeoutException or InvalidOperationException) { /* nobody is there any more */ }
        }

        private static void Do(Stream pipe, Func<Action<UpdateStep>, bool> job)
        {
            bool over = false;
            bool did = job(step =>
            {
                lock (pipe)
                {
                    if (over) return;   // it was still on its way
                    // Settings may have closed. The job goes on without telling anybody.
                    try { pipe.Write([UpdateRights.Step, .. Guid.Parse(step.Id).ToByteArray(), (byte)(step.Installing ? 1 : 0), (byte)step.Percent], 0, 19); }
                    catch (Exception error) when (error is IOException or InvalidOperationException) { over = true; }
                }
            });
            lock (pipe)
            {
                over = true;
                pipe.WriteByte(did ? UpdateRights.Did : UpdateRights.DidNot);
            }
        }

        private static bool Runs(string program, int id, long started)
        {
            bool Same()
            {
                using var process = UpdateProcess.Find(id, started);
                return process != null && string.Equals(process.Path, program, StringComparison.OrdinalIgnoreCase);
            }

            try { return Same(); }
            catch (Win32Exception) { /* another account's, when the user typed an administrator's name and password */ }
            try
            {
                Process.EnterDebugMode();   // an administrator may look at it all the same
                try { return Same(); }
                finally { Process.LeaveDebugMode(); }
            }
            catch (Win32Exception) { return false; }
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint process);
    }
}
