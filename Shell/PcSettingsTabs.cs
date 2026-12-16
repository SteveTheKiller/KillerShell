using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using KillerShell.Controls;

// PC Settings, in a window of its own (Controls/PcSettingsDialog.xaml). Partial of MainWindow.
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

        private static PcSettingsDialog? _pcSettings;

        /// <summary>The PC Settings window while it is open. There is one for the whole program.</summary>
        internal static PcSettingsDialog? PcSettingsWindow => _pcSettings;

        internal void OpenPcSettings(string page = "")
        {
            if (_pcSettings is { } open)
            {
                if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
                open.Activate();
                open.Settings.Open(page);
                return;
            }

            var dialog = new PcSettingsDialog { Icon = Icon };
            if (IsVisible)
            {
                dialog.Owner = this;
                dialog.ShowInTaskbar = false;
                // A tab of its own, so whatever the window was showing stays.
                dialog.Settings.OpenFolder = folder =>
                {
                    CaptureTab(_active);
                    ActivateTab(CreateTab());
                    _ = NavigateTo(folder);
                    Activate();
                };
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                dialog.Settings.OpenFolder = folder => Desktop.BarMenu.Start("--new-window \"" + folder + "\"");
            }
            dialog.Closed += (_, _) => _pcSettings = null;
            _pcSettings = dialog;
            dialog.Settings.Open(page);
            dialog.Show();
        }
    }
}
