using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>What the taskbar shows in place of this account's own connections and copies while a KillerShell window runs in
    /// demo mode, so that no picture ever has a real one in it. Nothing made up is saved.</summary>
    internal static class DemoBar
    {
        private static readonly string Connections = RemoteConnections.MadeUpList();

        internal static bool IsOn => DesktopSession.IsDemo();

        /// <summary>A setting as the KillerShell menu gets it.</summary>
        internal static string? Saved(string name, Func<string, string?> real) => name switch
        {
            RemoteConnections.Setting => Connections,
            RemoteConnections.RecentSetting => string.Join("\n", new RemoteConnections(() => Connections, _ => { }).Load().Take(4).Select(entry => entry.Id)),
            LauncherList.PinsSetting => real(name) is { } pins ? BarConnections.Without(pins) : null,
            _ => real(name),
        };

        /// <summary>What is pinned to the bar, as it shows it. The saved pins stay as they are.</summary>
        internal static IReadOnlyList<TaskApp> Pins(IReadOnlyList<TaskApp> pins, bool isOn)
            => isOn ? [.. pins.Where(pin => BarConnections.NumberIn(pin.Id) == null)] : pins;

        internal static ClipSettings ClipboardSettings { get; } = new(_ => null, () => true);

        /// <summary>A folder that is never made.</summary>
        internal static string Nowhere { get; } = Path.Combine(Path.GetTempPath(), "KillerShell-demo-clipboard");

        /// <summary>Made up copies, the last one a few minutes old.</summary>
        internal static ClipboardHistory Clipboard()
        {
            const string restart = "Get-Service Spooler | Restart-Service -Force";
            (int MinutesAgo, string Text, bool Pinned, bool Formatted)[] copies =
            [
                (2950, "Fairview support desk\n555-0142, option 2\nMonday to Friday, 8 to 5", true, false),
                (1560, "\\\\fairview-fs01\\shared\\scans", false, false),
                (1490, "Printer on the second floor: replaced the fuser, printed three test pages, all clean.", false, true),
                (310, "10.20.4.12", false, false),
                (185, "Get-ChildItem D:\\Backups -Filter *.vhdx |\n    Sort-Object LastWriteTime -Descending |\n    Select-Object -First 5 Name, Length, LastWriteTime", false, false),
                (64, "https://killertools.net", false, false),
                (22, restart, true, false),
                (4, "The new laptop is ready for pickup. It has the same printers and drives as the old one.", false, true),
            ];
            DateTime started = DateTime.UtcNow;
            DateTime? then = null;
            var history = new ClipboardHistory(Nowhere, ClipboardSettings, () => then ?? DateTime.UtcNow, later: _ => { });
            foreach (var (minutes, text, pinned, formatted) in copies)
            {
                then = started.AddMinutes(-minutes);
                string? id = history.Add(new ClipContent(text, formatted ? Encoding.ASCII.GetBytes(@"{\rtf1 " + text + "}") : null));
                if (pinned && id != null) history.Pin(id, true);
            }
            then = null;
            return history;
        }
    }
}
