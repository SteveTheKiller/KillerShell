using System;
using System.Runtime.CompilerServices;

namespace KillerShell.Tests
{
    internal static class TestSetup
    {
        // ThemeManager builds pack:// URIs in its static fields. WPF registers the pack scheme
        // only when an Application starts, so the test host registers it before any test runs.
        // Loading from such an address needs Application's own setup too, or a test that does it
        // passes only after another one has used Application.
        [ModuleInitializer]
        internal static void RegisterPackUriScheme()
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            RuntimeHelpers.RunClassConstructor(typeof(System.Windows.Application).TypeHandle);
            // KillerShell's own theme values, as the app and the taskbar set them up before their first theme.
            global::KillerShell.Services.AppTheme.Configure();
        }

        // Tests that hand bytes through a pipe in this one host (the elevated save transfer) need a free I/O thread
        // for each end, while other tests in the run hold some for seconds. Above the minimum, the pool adds I/O
        // threads slowly enough that a transfer timed out at 10 s, so the host starts with room for both.
        // Reading a child's redirected output holds a worker thread for each stream as long as the child runs.
        // One test runs per processor, so on a busy run the readers alone used up the workers, and the terminal
        // test's own output was not read within its 5 s.
        [ModuleInitializer]
        internal static void RoomForPipeTransfers()
        {
            System.Threading.ThreadPool.GetMinThreads(out int workers, out int io);
            System.Threading.ThreadPool.SetMinThreads(Math.Max(workers, Environment.ProcessorCount * 4), Math.Max(io, 256));
        }
    }
}

namespace System.Runtime.CompilerServices
{
    // net48 does not ship this attribute; the compiler only needs it to exist.
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    internal sealed class ModuleInitializerAttribute : Attribute { }
}
