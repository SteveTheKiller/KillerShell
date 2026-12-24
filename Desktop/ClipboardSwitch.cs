using System;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>How the clipboard history stands, as Settings shows it.</summary>
    /// <param name="Allowed">False when a company's policy has turned it off.</param>
    /// <param name="WinV">Win+V is to open it, in place of Windows' own.</param>
    /// <param name="BarIsOn">It only takes copies in while the KillerShell taskbar is on.</param>
    /// <param name="ShortcutWorks">Win+Alt+V opens it, and isn't another program's.</param>
    internal sealed record ClipboardState(bool Allowed, bool On, ClipKeep Keep, bool Remote, bool WinV, bool BarIsOn, bool ShortcutWorks);

    /// <summary>What Settings can do about the clipboard history.</summary>
    internal interface IClipboardStore
    {
        ClipboardState Read();
        void Turn(bool on);
        void KeepFor(ClipKeep keep);
        void TakeRemote(bool on);
        void TakeWinV(bool on);
        void Clear();
    }

    /// <summary>The taskbar, seen from another process of KillerShell.</summary>
    /// <param name="IsOn">Whether it is turned on.</param>
    /// <param name="Runs">Whether it runs right now, and takes care of the history itself.</param>
    /// <param name="Forget">Has it let go of everything it holds in memory.</param>
    /// <param name="ShortcutWorks">Asked with whether the taskbar should have the shortcut by now.</param>
    internal sealed record ClipboardBar(Func<bool> IsOn, Func<bool> Runs, Action Forget, Func<bool, bool> ShortcutWorks);

    /// <summary>Changes the clipboard history from outside of the taskbar: from Settings, Clear all Data, an uninstall and each
    /// start of KillerShell.</summary>
    internal sealed class ClipboardSwitch(string folder, ClipSettings settings, Action<string, string> save, Func<DateTime> now, ClipboardBar bar) : IClipboardStore
    {
        /// <summary>This account's.</summary>
        internal static ClipboardSwitch Account { get; } = new(ClipboardHistory.AccountFolder, ClipSettings.Account, App.SetSetting, () => DateTime.UtcNow,
            new ClipboardBar(() => TaskbarSwitch.IsOn, DesktopSession.KeepsClipboard, () => DesktopSession.DropClipboard(), BarShortcut.Clipboard.Works));

        public ClipboardState Read()
        {
            bool on = settings.On, isOn = bar.IsOn();
            return new(settings.Allowed, on, settings.Keep, settings.Remote, settings.WinV, isOn, on && bar.ShortcutWorks(bar.Runs()));
        }

        public void Turn(bool on)
        {
            save(ClipSettings.Setting, on ? "1" : "0");
            if (!on) Clear();
        }

        public void KeepFor(ClipKeep keep)
        {
            save(ClipSettings.KeepSetting, ClipSettings.ValueOf(keep));
            Sweep();
        }

        public void TakeRemote(bool on) => save(ClipSettings.RemoteSetting, on ? "1" : "0");

        /// <summary>The taskbar follows it, as it does every setting.</summary>
        public void TakeWinV(bool on) => save(ClipSettings.WinVSetting, on ? "1" : "0");

        /// <summary>Deletes everything, pins included. The taskbar comes last, or it could write again what was just deleted.</summary>
        public void Clear()
        {
            ClipboardHistory.Erase(folder);
            bar.Forget();
        }

        /// <summary>Deletes what is too old or no longer wanted. A running taskbar does that itself, and has to: what it is to
        /// keep in memory from now on, it first reads from the disk.</summary>
        internal void Sweep()
        {
            if (!bar.Runs()) new ClipboardHistory(folder, settings, now).Sweep();
        }
    }
}
