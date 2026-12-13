using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace KillerShell.Desktop
{
    /// <summary>Named as their texts are: Str_Launcher_Lock and so on.</summary>
    internal enum PowerAction { Lock, SignOut, Sleep, Restart, ShutDown }

    /// <summary>Leaving the computer. None of these force a program to close, so one with unsaved work still gets to
    /// ask about it, on the screen Windows has for that.</summary>
    internal static class Power
    {
        /// <summary>What shutdown.exe is told, or nothing for what it isn't used for. A wait of zero seconds is the one
        /// that doesn't force programs to close.</summary>
        internal static string Arguments(PowerAction action) => action switch
        {
            PowerAction.Restart => "/r /t 0",
            PowerAction.ShutDown => "/s /t 0",
            _ => "",
        };

        internal static void Do(PowerAction action)
        {
            switch (action)
            {
                case PowerAction.Lock: LockWorkStation(); break;
                case PowerAction.SignOut: ExitWindowsEx(0, 0x80000000); break;   // log off, and the person asked for it
                case PowerAction.Sleep: SetSuspendState(false, false, false); break;
                default:
                    try
                    {
                        using var started = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), Arguments(action))
                            { UseShellExecute = false, CreateNoWindow = true });
                    }
                    catch (Win32Exception) { /* policy blocks it */ }
                    break;
            }
        }

        [DllImport("user32.dll")] private static extern bool LockWorkStation();
        [DllImport("user32.dll")] private static extern bool ExitWindowsEx(int how, uint reason);
        [DllImport("powrprof.dll")] private static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate, [MarshalAs(UnmanagedType.U1)] bool force, [MarshalAs(UnmanagedType.U1)] bool noWakeEvents);
    }
}
