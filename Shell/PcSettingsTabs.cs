using System;
using System.Collections.Generic;
using System.Linq;
using KillerShell.Controls;

// The Windows tabs of the Settings window (Controls/AppSettingsDialog.Windows.cs). Partial of MainWindow.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        /// <summary>The flag that opens them, with the page after a colon: --pcsettings:power.</summary>
        internal const string PcSettingsFlag = "--pcsettings";

        /// <summary>The page a command line asks for, empty for whichever is first, or nothing when it doesn't ask.</summary>
        internal static string? PcSettingsPage(IEnumerable<string> args)
            => args.Where(arg => string.Equals(arg, PcSettingsFlag, StringComparison.OrdinalIgnoreCase)
                    || arg.StartsWith(PcSettingsFlag + ":", StringComparison.OrdinalIgnoreCase))
                .Select(arg => arg.Substring(Math.Min(arg.Length, PcSettingsFlag.Length + 1))).FirstOrDefault();

        /// <summary>The Settings window while it is open.</summary>
        internal static AppSettingsDialog? PcSettingsWindow => _appSettings;

        /// <summary>Opens Settings on a Windows page, or on the one last open in it.</summary>
        internal void OpenPcSettings(string page = "") => OpenSettings(dlg => dlg.OpenWindowsPage(page));   // AppSettings.cs
    }
}
