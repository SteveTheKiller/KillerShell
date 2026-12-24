using System;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>How long the clipboard history keeps what isn't pinned.</summary>
    internal enum ClipKeep { Restart, Day, Week, Month, Cleared }

    /// <summary>What is chosen for the clipboard history. Nothing is kept here: every KillerShell window is a process of its own,
    /// and a copy made right after someone turned it off must not get in.</summary>
    /// <param name="allowed">Whether the company lets this PC have a clipboard history.</param>
    internal sealed class ClipSettings(Func<string, string?> saved, Func<bool> allowed)
    {
        /// <summary>"0" when it is off. Without a value it is on, and it only runs while the KillerShell taskbar does.</summary>
        internal const string Setting = "ClipboardHistory";
        internal const string KeepSetting = "ClipboardKeep";

        /// <summary>"1" lets in what comes over Remote Desktop.</summary>
        internal const string RemoteSetting = "ClipboardRemote";

        /// <summary>"1" takes Win+V, which opens Windows' own history otherwise.</summary>
        internal const string WinVSetting = "ClipboardWinV";

        internal static ClipSettings Account { get; } = new(App.GetSetting, PolicyAllows);

        internal bool Allowed => allowed();
        internal bool On => saved(Setting) != "0" && allowed();
        internal bool Remote => saved(RemoteSetting) == "1";
        internal bool WinV => saved(WinVSetting) == "1";
        internal ClipKeep Keep => KeepOf(saved(KeepSetting));

        internal static ClipKeep KeepOf(string? value) => value switch
        {
            "restart" => ClipKeep.Restart,
            "1" => ClipKeep.Day,
            "30" => ClipKeep.Month,
            "clear" => ClipKeep.Cleared,
            _ => ClipKeep.Week,
        };

        internal static string ValueOf(ClipKeep keep) => keep switch
        {
            ClipKeep.Restart => "restart",
            ClipKeep.Day => "1",
            ClipKeep.Month => "30",
            ClipKeep.Cleared => "clear",
            _ => "7",
        };

        /// <summary>The age at which an entry is deleted, or null when age doesn't matter.</summary>
        internal static TimeSpan? Span(ClipKeep keep) => keep switch
        {
            ClipKeep.Day => TimeSpan.FromDays(1),
            ClipKeep.Week => TimeSpan.FromDays(7),
            ClipKeep.Month => TimeSpan.FromDays(30),
            _ => null,
        };

        /// <summary>The policy that turns off Windows' own history counts for this one too.</summary>
        private static bool PolicyAllows()
        {
            try { return Registry.GetValue(@"HKEY_LOCAL_MACHINE\Software\Policies\Microsoft\Windows\System", "AllowClipboardHistory", null) is not 0; }
            catch (Exception error) when (error is System.IO.IOException or System.Security.SecurityException) { return true; }
        }
    }
}
