using System;
using System.Collections.Generic;
using System.Linq;
using KillerShell.Controls;

// The way into the Settings window by a page's name. Partial of MainWindow.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        /// <summary>The flag that opens it, with the page after a colon: --pcsettings:power.</summary>
        internal const string PcSettingsFlag = "--pcsettings";

        /// <summary>The page a command line asks for, empty for whichever is first, or nothing when it doesn't ask.</summary>
        internal static string? PcSettingsPage(IEnumerable<string> args)
            => args.Where(arg => string.Equals(arg, PcSettingsFlag, StringComparison.OrdinalIgnoreCase)
                    || arg.StartsWith(PcSettingsFlag + ":", StringComparison.OrdinalIgnoreCase))
                .Select(arg => arg.Substring(Math.Min(arg.Length, PcSettingsFlag.Length + 1))).FirstOrDefault();

        /// <summary>The Settings window while it is open.</summary>
        internal static AppSettingsDialog? PcSettingsWindow => _appSettings;

        /// <summary>Opens Settings on the page a name stands for (Tools/SettingsMap.cs). Without one it stays where it is while it is
        /// open, and starts on Display otherwise.</summary>
        internal void OpenPcSettings(string page = "") => OpenSettings(dlg => dlg.Open(page, first: "display"));   // AppSettings.cs
    }
}
