using System;
using System.Runtime.CompilerServices;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Where KillerShell.exe starts. app.manifest asks for each window to be drawn at its own monitor's scale, and
    /// Windows applies that before any code runs. The taskbar can't work at one scale, so it also asks in code, before
    /// WPF loads. Windows turns that call down when the manifest has already settled it, which changes nothing.
    /// </summary>
    internal static class EntryPoint
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == DesktopSession.BarArgument) DesktopNative.UseEachScreensScaling();
            RunApp();
        }

        // Not inlined: compiling it is what loads WPF.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunApp() => App.Main();
    }
}
