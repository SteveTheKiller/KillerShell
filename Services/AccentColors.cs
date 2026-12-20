using System;
using System.Windows.Media;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>The color Windows picks things out in, whether title bars take it, and whether Windows' own surfaces let the desktop through.</summary>
    internal sealed record AccentState(Color Accent, bool OnTitleBars, bool Transparent);

    internal interface IAccentStore
    {
        AccentState Read();
        bool SetAccent(Color color);
        bool SetOnTitleBars(bool on);
        bool SetTransparent(bool on);
    }

    /// <summary>The values Windows' own Colors page writes. Windows reads them again at the message that also announces dark mode.</summary>
    internal sealed class WindowsAccent : IAccentStore
    {
        private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            Explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", Frames = @"Software\Microsoft\Windows\DWM";
        private static readonly Color First = Color.FromRgb(0x00, 0x78, 0xD4);   // Windows' own blue, until one is chosen

        public AccentState Read()
        {
            using var personalize = Registry.CurrentUser.OpenSubKey(Personalize);
            using var explorer = Registry.CurrentUser.OpenSubKey(Explorer);
            using var frames = Registry.CurrentUser.OpenSubKey(Frames);
            var accent = (explorer?.GetValue("AccentColorMenu") ?? frames?.GetValue("AccentColor")) is int stored
                ? Color.FromRgb((byte)stored, (byte)(stored >> 8), (byte)(stored >> 16)) : First;
            return new(accent, frames?.GetValue("ColorPrevalence") is 1, personalize?.GetValue("EnableTransparency") is not 0);
        }

        public bool SetAccent(Color color)
        {
            using (var explorer = Registry.CurrentUser.CreateSubKey(Explorer))
            using (var frames = Registry.CurrentUser.CreateSubKey(Frames))
            using (var desktop = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop"))
            {
                if (explorer == null || frames == null || desktop == null) return false;
                var palette = Palette(color, explorer.GetValue("AccentPalette") as byte[]);
                desktop.SetValue("AutoColorization", 0, RegistryValueKind.DWord);   // or the next wallpaper picks another
                explorer.SetValue("AccentPalette", palette, RegistryValueKind.Binary);
                explorer.SetValue("StartColorMenu", Stored(Color.FromRgb(palette[16], palette[17], palette[18])), RegistryValueKind.DWord);
                explorer.SetValue("AccentColorMenu", Stored(color), RegistryValueKind.DWord);
                frames.SetValue("AccentColor", Stored(color), RegistryValueKind.DWord);
                int frame = unchecked((int)0xC4000000) | color.R << 16 | color.G << 8 | color.B;
                frames.SetValue("ColorizationColor", frame, RegistryValueKind.DWord);
                frames.SetValue("ColorizationAfterglow", frame, RegistryValueKind.DWord);
            }
            WindowsColorMode.Announce();
            return true;
        }

        public bool SetOnTitleBars(bool on) => Switch(Frames, "ColorPrevalence", on);
        public bool SetTransparent(bool on) => Switch(Personalize, "EnableTransparency", on);

        private static bool Switch(string path, string name, bool on)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(path))
            {
                if (key == null) return false;
                key.SetValue(name, on ? 1 : 0, RegistryValueKind.DWord);
            }
            WindowsColorMode.Announce();
            return true;
        }

        /// <summary>A color as Windows keeps these, with blue in front.</summary>
        internal static int Stored(Color color) => unchecked((int)0xFF000000) | color.B << 16 | color.G << 8 | color.R;

        /// <summary>
        /// Eight colors of four bytes: three lighter than the accent, the accent, three darker, and one Windows picks to
        /// stand out against them, which is kept. The steps are the ones between the shades of Windows' own blue.
        /// </summary>
        internal static byte[] Palette(Color accent, byte[]? before)
        {
            var palette = new byte[32];
            double[] lighter = [0.65, 0.46, 0.26], darker = [0.75, 0.55, 0.31];
            for (int i = 0; i < 3; i++)
            {
                double light = lighter[i], dark = darker[i];
                Put(i, channel => channel + (255 - channel) * light);
                Put(4 + i, channel => channel * dark);
            }
            Put(3, channel => channel);
            if (before is { Length: 32 }) Array.Copy(before, 28, palette, 28, 4);
            else (palette[28], palette[29], palette[30]) = (0xF7, 0x63, 0x0C);
            return palette;

            void Put(int at, Func<byte, double> shade)
            {
                (palette[at * 4], palette[at * 4 + 1], palette[at * 4 + 2]) = ((byte)Math.Round(shade(accent.R)), (byte)Math.Round(shade(accent.G)), (byte)Math.Round(shade(accent.B)));
            }
        }
    }
}
