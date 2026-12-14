using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using KillerShell.Models;
using KillerShell.Tools;

// PC Settings tabs. Partial of MainWindow, the same shape as StorageTabs.cs: one per window, opened in the focused pane.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        private static readonly string PcSettingsGlyph = ((char)0xE7F4).ToString();

        /// <summary>The flag that opens the tab, with the page after a colon: --pcsettings:power.</summary>
        internal const string PcSettingsFlag = "--pcsettings";

        /// <summary>The page a command line asks for, empty for whichever is first, or nothing when it doesn't ask.</summary>
        internal static string? PcSettingsPage(IEnumerable<string> args)
            => args.Where(arg => string.Equals(arg, PcSettingsFlag, StringComparison.OrdinalIgnoreCase)
                    || arg.StartsWith(PcSettingsFlag + ":", StringComparison.OrdinalIgnoreCase))
                .Select(arg => arg.Substring(Math.Min(arg.Length, PcSettingsFlag.Length + 1))).FirstOrDefault();

        internal void OpenPcSettings(string page = "")
        {
            foreach (var pane in LivePanes())
                foreach (var open in pane.Tabs)
                    if (open.PcSettings is { } settings)
                    {
                        FocusPane(pane);
                        SwitchToTab(open);
                        settings.Open(page);
                        return;
                    }

            CaptureTab(_active);
            var tab = CreateTab();
            tab.PcSettings = new PcSettingsControl { ReportStatus = key => SetTabStatusKey(tab, key), OpenFolder = ProcessOpenFileLocation };
            tab.PcSettings.Open(page);
            tab.TabGlyph = PcSettingsGlyph;
            tab.Title = Loc("Str_TabTitle_PcSettings");
            tab.IsBrowsing = false;
            SetTabStatusKey(tab, "Str_Status_Ready");
            ActivateTab(tab);
        }

        private void ApplyPcSettingsView(SearchTab t)
        {
            Pane.PcSettingsHost.Visibility = t.IsPcSettings ? Visibility.Visible : Visibility.Collapsed;
            Pane.PcSettingsSlot.Content = t.PcSettings;
            if (!t.IsPcSettings) return;

            Pane.ResultsList.Visibility = Visibility.Collapsed;
            ApplyPaneToolbarMode(true);       // TerminalTabs.cs: no sort, view or details over a settings page
        }

        private void ClosePcSettings(SearchTab t)
        {
            if (t.PcSettings == null) return;
            if (ReferenceEquals(Pane.PcSettingsSlot.Content, t.PcSettings)) Pane.PcSettingsSlot.Content = null;
            t.PcSettings.Shutdown();
            t.PcSettings = null;
        }

        internal void ShutdownAllPcSettings()
        {
            foreach (var pane in LivePanes())
                foreach (var t in pane.Tabs)
                    t.PcSettings?.Shutdown();
        }

        /// <summary>True while the keyboard is in the tab, where letters pick from its lists.</summary>
        internal static bool PcSettingsHasFocus
        {
            get
            {
                var d = System.Windows.Input.Keyboard.FocusedElement as DependencyObject;
                while (d != null)
                {
                    if (d is PcSettingsControl) return true;
                    d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
                }
                return false;
            }
        }
    }
}
