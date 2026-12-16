using System;
using System.Runtime.InteropServices;

namespace KillerShell.Services
{
    /// <summary>What the Accessibility page shows.</summary>
    /// <param name="Contrast">Windows' high contrast colors.</param>
    /// <param name="Still">Animations are off.</param>
    /// <param name="Sticky">Sticky keys: Shift, Ctrl, Alt and the Windows key stay down until the next key.</param>
    /// <param name="Sonar">Pressing Ctrl shows where the pointer is.</param>
    /// <param name="Vanish">The pointer hides while typing.</param>
    internal sealed record AccessState(bool Contrast, bool Still, bool Sticky, bool Sonar, bool Vanish);

    internal enum AccessSwitch { Contrast, Still, Sticky, Sonar, Vanish }

    internal interface IAccessStore
    {
        AccessState Read();
        bool Set(AccessSwitch which, bool on);
    }

    /// <summary>Windows' accessibility switches, through SystemParametersInfo, saved to the profile and announced.</summary>
    internal sealed class WindowsAccess : IAccessStore
    {
        private const uint Save = 3;
        private const uint ContrastOn = 1, StickyOn = 1;

        public AccessState Read()
        {
            var contrast = new HighContrast { Size = (uint)Marshal.SizeOf<HighContrast>() };
            var sticky = new Flags { Size = (uint)Marshal.SizeOf<Flags>() };
            SystemParametersInfo(0x42, contrast.Size, ref contrast, 0);   // SPI_GETHIGHCONTRAST
            SystemParametersInfo(0x3A, sticky.Size, ref sticky, 0);       // SPI_GETSTICKYKEYS
            return new((contrast.Flags & ContrastOn) != 0, !Bool(0x1042), (sticky.Value & StickyOn) != 0, Bool(0x101C), Bool(0x1020));
        }

        public bool Set(AccessSwitch which, bool on)
        {
            switch (which)
            {
                case AccessSwitch.Contrast:
                    var contrast = new HighContrast { Size = (uint)Marshal.SizeOf<HighContrast>() };
                    if (!SystemParametersInfo(0x42, contrast.Size, ref contrast, 0)) return false;
                    contrast.Flags = on ? contrast.Flags | ContrastOn : contrast.Flags & ~ContrastOn;
                    return SystemParametersInfo(0x43, contrast.Size, ref contrast, Save);
                case AccessSwitch.Sticky:
                    var sticky = new Flags { Size = (uint)Marshal.SizeOf<Flags>() };
                    if (!SystemParametersInfo(0x3A, sticky.Size, ref sticky, 0)) return false;
                    sticky.Value = on ? sticky.Value | StickyOn : sticky.Value & ~StickyOn;
                    return SystemParametersInfo(0x3B, sticky.Size, ref sticky, Save);
                case AccessSwitch.Still: return SystemParametersInfo(0x1043, 0, (IntPtr)(on ? 0 : 1), Save);   // SPI_SETCLIENTAREAANIMATION
                case AccessSwitch.Sonar: return SystemParametersInfo(0x101D, 0, (IntPtr)(on ? 1 : 0), Save);
                default: return SystemParametersInfo(0x1021, 0, (IntPtr)(on ? 1 : 0), Save);                  // SPI_SETMOUSEVANISH
            }
        }

        private static bool Bool(uint what)
        {
            int value = 0;
            return SystemParametersInfo(what, 0, ref value, 0) && value != 0;
        }

        // HIGHCONTRAST keeps the scheme's name where it is, so it goes back unchanged.
        [StructLayout(LayoutKind.Sequential)]
        private struct HighContrast { public uint Size, Flags; public IntPtr Scheme; }

        // STICKYKEYS.
        [StructLayout(LayoutKind.Sequential)]
        private struct Flags { public uint Size, Value; }

        [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint number, IntPtr value, uint save);
        [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint number, ref int value, uint save);
        [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint number, ref HighContrast value, uint save);
        [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint number, ref Flags value, uint save);
    }
}
