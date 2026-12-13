using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Opens Windows' own hidden icons. Programs only hand their tray icons to Explorer, so the real ones, with their
    /// real menus, are its to show.
    /// </summary>
    internal static class HiddenIcons
    {
        /// <summary>On a thread of its own, because it waits for Explorer's answers.</summary>
        /// <param name="closed">Called on that thread once they close. The Windows taskbar may be lying over the bar.</param>
        internal static void Show(Action closed) => Task.Run(() =>
        {
            using var lent = WindowsTaskbarWindows.Lend();
            try
            {
                IntPtr before = DesktopNative.GetForegroundWindow();
                var arrow = Arrow();
                if (arrow == null)
                {
                    // Tucked away, the Windows taskbar has no buttons to find. This brings it out with the keyboard on
                    // the arrow, which is also as far as it gets on a Windows without one to press.
                    DesktopNative.PressWindowsKey(0x42);   // Win+B
                    Until(() => (arrow = Arrow()) != null);
                    if (arrow == null)
                    {
                        lent.Reveal();
                        while (DesktopNative.GetForegroundWindow() == WindowsTaskbar.Tray()) Thread.Sleep(100);   // in use, from the keyboard
                        return;
                    }
                    Thread.Sleep(200);   // it takes no press while it slides out
                }
                if (arrow.TryGetCurrentPattern(InvokePattern.Pattern, out object press)) ((InvokePattern)press).Invoke();

                // It stays out for as long as it has the keyboard, so that goes back to where it was.
                if (!Until(AreOpen)) return;
                while (AreOpen()) Thread.Sleep(100);
                if (DesktopNative.GetForegroundWindow() == WindowsTaskbar.Tray()) DesktopNative.GiveKeyboardTo(before);
                closed();
            }
            catch (Exception error) when (error is ElementNotAvailableException or InvalidOperationException or COMException or TimeoutException)
            { /* Explorer is restarting */ }
        });

        private static bool Until(Func<bool> done)
        {
            for (int tries = 0; tries < 40; tries++)
            {
                Thread.Sleep(50);
                if (done()) return true;
            }
            return false;
        }

        /// <summary>Pinned icons are the same kind of button, so it is known by its symbol. The raw view is the only one with that in it.</summary>
        private static AutomationElement? Arrow()
        {
            IntPtr tray = WindowsTaskbar.Tray();
            if (tray == IntPtr.Zero) return null;
            return AutomationElement.FromHandle(tray)
                .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.NormalButton"))
                .Cast<AutomationElement>().FirstOrDefault(button =>
                {
                    for (var part = TreeWalker.RawViewWalker.GetFirstChild(button); part != null; part = TreeWalker.RawViewWalker.GetNextSibling(part))
                        if (IsArrow(part.Current.Name)) return true;
                    return false;
                });
        }

        internal static bool IsArrow(string symbol) => symbol is "" or "";

        private static bool AreOpen() => IsWindowVisible(FindWindow("TopLevelWindowForOverflowXamlIsland", null));

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? title);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    }
}
