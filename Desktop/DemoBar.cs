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

        /// <summary>The clipboard card with made up copies. It takes their files for there, and never looks.</summary>
        internal static ClipboardCard Card() => new(Clipboard(), ClipboardSettings, _ => "1", (_, _) => { }, ClipWays.Windows with { IsThere = _ => true });

        /// <summary>Made up copies, the last one a few minutes old.</summary>
        internal static ClipboardHistory Clipboard()
        {
            static ClipContent Formatted(string text) => new(text, Encoding.ASCII.GetBytes(@"{\rtf1 " + text + "}"));
            (int MinutesAgo, ClipContent Copy, bool Pinned)[] copies =
            [
                (2950, new("Fairview support desk\n555-0142, option 2\nMonday to Friday, 8 to 5"), true),
                (1560, new("\\\\fairview-fs01\\shared\\scans"), false),
                (1490, Formatted("Printer on the second floor: replaced the fuser, printed three test pages, all clean."), false),
                (310, new("10.20.4.12"), false),
                (185, new("Get-ChildItem D:\\Backups -Filter *.vhdx |\n    Sort-Object LastWriteTime -Descending |\n    Select-Object -First 5 Name, Length, LastWriteTime"), false),
                (64, new("https://killertools.net"), false),
                (41, new("D:\\Reports\\Backup report.pdf\nD:\\Reports\\Switch ports.xlsx", Kind: ClipKind.Files), false),
                (22, new("Get-Service Spooler | Restart-Service -Force"), true),
                (9, new("C:\\Users\\Demo\\Pictures\\Evening.png", Kind: ClipKind.Picture, Picture: Hills()), false),
                (4, Formatted("The new laptop is ready for pickup. It has the same printers and drives as the old one."), false),
            ];
            DateTime started = DateTime.UtcNow;
            DateTime? then = null;
            var history = new ClipboardHistory(Nowhere, ClipboardSettings, () => then ?? DateTime.UtcNow, later: _ => { });
            foreach (var (minutes, copy, pinned) in copies)
            {
                then = started.AddMinutes(-minutes);
                string? id = history.Add(copy);
                if (pinned && id != null) history.Pin(id, true);
            }
            then = null;
            return history;
        }

        /// <summary>A picture that is nobody's: three rows of hills in front of an evening sky.</summary>
        private static byte[]? Hills()
        {
            const int width = 960, height = 540;
            byte[] picture = ClipPicture.Bitmap(width, height);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    double up = (double)y / height, across = (double)x / width;
                    double near = 0.17 + 0.05 * Math.Sin(across * 7 + 1), middle = 0.31 + 0.06 * Math.Sin(across * 5 + 4), far = 0.43 + 0.05 * Math.Sin(across * 9);
                    bool sun = Math.Pow((x - 690) / 38.0, 2) + Math.Pow((y - 315) / 38.0, 2) < 1;
                    var (red, green, blue) = up < near ? (24, 34, 52) : up < middle ? (52, 60, 88) : up < far ? (104, 88, 118) : sun ? (255, 236, 190)
                        : (250 - 190 * (up - 0.4) / 0.6, 170 - 90 * (up - 0.4) / 0.6, 110 + 30 * (up - 0.4) / 0.6);
                    int at = picture.Length - 4 * width * (height - y) + 4 * x;   // the lowest row stands first
                    (picture[at], picture[at + 1], picture[at + 2]) = ((byte)blue, (byte)green, (byte)red);
                }
            return ClipPicture.FromDib(picture);
        }
    }
}
