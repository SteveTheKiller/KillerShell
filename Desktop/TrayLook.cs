using System;
using System.Globalization;

namespace KillerShell.Desktop
{
    /// <summary>The device sound comes out of. An empty name is a PC with none.</summary>
    internal sealed record SoundState(string Device, int Percent, bool Muted)
    {
        internal static readonly SoundState None = new("", 0, false);
    }

    internal enum NetworkKind { None, Wired, Wireless }

    internal sealed record NetworkState(NetworkKind Kind, bool Internet, string Name);

    internal sealed record BatteryState(int Percent, bool PluggedIn, bool Charging, int SecondsLeft)
    {
        internal bool Low => !PluggedIn && Percent <= 10;

        /// <summary>From what Windows answers (SYSTEM_POWER_STATUS), or null without a battery to show.</summary>
        internal static BatteryState? From(byte line, byte flags, byte percent, int seconds)
            => (flags & 128) != 0 || percent > 100 ? null : new(percent, line == 1, (flags & 8) != 0, seconds);
    }

    /// <summary>The symbol and the words for each of the bar's tray buttons.</summary>
    internal static class TrayLook
    {
        /// <summary>"0" hides the buttons.</summary>
        internal const string Setting = "TaskbarTray";

        internal static bool Shown(string? saved) => saved != "0";

        internal static int Glyph(SoundState sound) => sound.Muted || sound.Device.Length == 0 ? 0xE74F
            : sound.Percent == 0 ? 0xE992 : sound.Percent <= 33 ? 0xE993 : sound.Percent <= 66 ? 0xE994 : 0xE995;

        internal static string Words(SoundState sound, Func<string, string> text)
            => sound.Device.Length == 0 ? text("Str_Tray_NoDevice") : sound.Muted ? text("Str_Tray_Muted") : Fill(text("Str_Tray_Volume"), sound.Percent);

        internal static int Glyph(NetworkState network) => network.Kind switch
        {
            NetworkKind.Wired => 0xE839,
            NetworkKind.Wireless => 0xE701,
            _ => 0xF384,
        };

        internal static string Words(NetworkState network, Func<string, string> text)
            => text(network.Kind == NetworkKind.None ? "Str_Tray_Offline" : network.Internet ? "Str_Tray_Online" : "Str_Tray_NoInternet");

        /// <summary>Eleven symbols from empty to full, and eleven more with the charging bolt. The full ones are kept
        /// apart from the rest in the font.</summary>
        internal static int Glyph(BatteryState battery)
        {
            int tenths = (int)Math.Round(battery.Percent / 10.0, MidpointRounding.AwayFromZero);
            return battery.PluggedIn ? tenths >= 9 ? 0xE83E : 0xE85A + tenths : tenths == 10 ? 0xE83F : 0xE850 + tenths;
        }

        internal static string Words(BatteryState battery, Func<string, string> text) => Fill(text("Str_Tray_Battery"), battery.Percent);

        /// <summary>Charging, plugged in, or the time left once Windows has worked one out.</summary>
        internal static string Detail(BatteryState battery, Func<string, string> text)
            => battery.Charging ? text("Str_Tray_Charging") : battery.PluggedIn ? text("Str_Tray_PluggedIn")
             : battery.SecondsLeft <= 0 ? ""
             : Fill(text("Str_Tray_TimeLeft"), battery.SecondsLeft / 3600 + ":" + (battery.SecondsLeft / 60 % 60).ToString("00", CultureInfo.InvariantCulture));

        internal static int Step(int percent, int by) => Math.Max(0, Math.Min(100, percent + by));

        private static string Fill(string format, object value) => string.Format(CultureInfo.InvariantCulture, format, value);
    }
}
