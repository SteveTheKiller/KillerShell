using System;
using System.Runtime.CompilerServices;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Where KillerShell.exe starts. Windows lets a process choose its scaling once, and WPF chooses as
    /// soon as it loads, so the taskbar has to choose before any of WPF is touched. Every other start
    /// goes straight on and keeps the scaling it has always had.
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
