using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using KillerFamily.Shell;

namespace KillerShell.Desktop
{
    /// <summary>
    /// KillerShell's icon in the notification area while only the desktop runs. A KillerShell window
    /// brings its own icon, but the taskbar process has none, so with the Windows taskbar hidden there
    /// was nothing left to quit it from. Open starts a KillerShell window; Exit ends the desktop.
    /// While a KillerShell window is open its icon is the one, so this one steps aside and comes back
    /// when the last window closes. Otherwise the tray showed two KillerShell icons.
    /// </summary>
    internal static class BarIcon
    {
        private static CloseToTray? _tray;
        private static Owner? _owner;
        private static DispatcherTimer? _watch;

        internal static void Start(string image)
        {
            _owner = new Owner(image);
            Refresh();
            // Windows open and close in processes of their own, so look again every couple of seconds.
            _watch = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => Refresh(), Dispatcher.CurrentDispatcher);
            _watch.Start();
        }

        private static void Refresh()
        {
            bool windowShowsOne;
            try { windowShowsOne = Services.TrayWake.OtherProcessHasTray(); }
            catch { windowShowsOne = false; }
            if (windowShowsOne)
            {
                _tray?.Dispose();
                _tray = null;
            }
            else if (_tray == null && _owner != null)
            {
                _tray = CloseToTray.Attach(_owner, Services.AppInfo.DisplayName, Shell.MainWindow.LocStatic, () => false,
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
