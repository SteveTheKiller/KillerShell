using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using KillerFamily.Shell;

namespace KillerShell.Desktop
{
    /// <summary>
    /// KillerShell's icon in the notification area while only the desktop runs. A KillerShell window
    /// brings its own icon, but the taskbar process has none, so with the Windows taskbar hidden there
    /// was nothing left to quit it from. Open starts a KillerShell window; Exit ends the desktop.
    /// </summary>
    internal static class BarIcon
    {
        private static CloseToTray? _tray;

        internal static void Start(string image)
        {
            var owner = new Owner(image);
            _tray = CloseToTray.Attach(owner, Services.AppInfo.DisplayName, Shell.MainWindow.LocStatic, () => false,
                canExit: () =>
                {
                    // The bar's watch thread sees the exit signal and closes this process with the keeper.
                    new Thread(() => DesktopSession.Stop()) { IsBackground = true, Name = "Desktop exit" }.Start();
                    return false;
                },
                keepIcon: () => true,
                brand: () => CloseToTray.Brand(new Controls.AppIcon(), "Killer", "Shell"));
            _tray.RefreshIcon();
        }

        /// <summary>The card's Open shows its window. This one is never seen: showing it opens a
        /// KillerShell window instead, which a running one answers by coming forward.</summary>
        private sealed class Owner : Window
        {
            internal Owner(string image)
            {
                WindowStyle = WindowStyle.None;
                ShowInTaskbar = false;
                ShowActivated = false;
                Width = Height = 0;
                Left = Top = -32000;
                IsVisibleChanged += (_, e) =>
                {
                    if (!(bool)e.NewValue) return;
                    Hide();
                    try { Process.Start(new ProcessStartInfo(image) { UseShellExecute = false })?.Dispose(); }
                    catch (System.ComponentModel.Win32Exception) { /* the exe moved; the desktop keeps running */ }
                };
            }
        }
    }
}
