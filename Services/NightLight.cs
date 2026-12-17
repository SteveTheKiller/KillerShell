using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>What night light is set to: on or off, how warm, and the hours it covers.</summary>
    internal sealed record NightLightPlan(bool On, int Warmth, int From, int To)
    {
        internal const string OnSetting = "NightLight", WarmthSetting = "NightLightWarmth", FromSetting = "NightLightFrom", ToSetting = "NightLightTo";

        /// <summary>Kelvin at the warm end. Warmer than this needs more than Windows lets a gamma ramp change.</summary>
        internal const int Warmest = 2700, Daylight = 6500;

        internal static NightLightPlan Read(Func<string, string?> saved) => new(
            saved(OnSetting) == "1",
            Number(saved(WarmthSetting), 3400, Warmest, Daylight),
            Number(saved(FromSetting), 21, 0, 23),
            Number(saved(ToSetting), 7, 0, 23));

        private static int Number(string? text, int fallback, int min, int max)
            => int.TryParse(text, out int value) && value >= min && value <= max ? value : fallback;

        /// <summary>True when <paramref name="hour"/> falls in the hours, which may run past midnight.</summary>
        internal bool Covers(int hour) => From == To || (From < To ? hour >= From && hour < To : hour >= From || hour < To);

        internal bool WarmAt(DateTime now) => On && Covers(now.Hour);
    }

    /// <summary>
    /// KillerShell's own night light. It warms every screen through its gamma ramp, which is all a desktop program has, so
    /// it is undefined on HDR screens and Windows clamps how far it can go. Windows resets the ramp when displays change, so
    /// every KillerShell process puts it back then, on the hour, and when the setting changes. The last one out restores it.
    /// </summary>
    internal static class NightLight
    {
        private static DispatcherTimer? _timer;
        private static int _applied = NightLightPlan.Daylight;

        private static System.Threading.Mutex? _here;

        internal static void Start(Application app)
        {
            if (_timer != null) return;
            // Each process keeping the light holds a mutex named for it, so the last one out can tell it is last.
            using (var me = Process.GetCurrentProcess()) _here = new System.Threading.Mutex(true, Marker(me.Id));
            _timer = new DispatcherTimer(DispatcherPriority.Background, app.Dispatcher) { Interval = TimeSpan.FromMinutes(1) };
            _timer.Tick += (_, _) => Apply(force: true);   // also wins back a ramp something else reset
            _timer.Start();
            SystemEvents.DisplaySettingsChanged += (_, _) => app.Dispatcher.BeginInvoke(new Action(() => Apply(force: true)));
            SystemEvents.PowerModeChanged += (_, e) => { if (e.Mode == PowerModes.Resume) app.Dispatcher.BeginInvoke(new Action(() => Apply(force: true))); };
            Desktop.SettingsWatch.Start(App.RegKey, () => app.Dispatcher.BeginInvoke(new Action(() => Apply(force: false))));
            app.Exit += (_, _) =>
            {
                _here?.ReleaseMutex();
                _here?.Dispose();
                if (_applied != NightLightPlan.Daylight && LastOneOut()) Paint(NightLightPlan.Daylight);
            };
            Apply(force: false);
        }

        /// <summary>Called by the settings page so a change shows at once.</summary>
        internal static void Apply(bool force)
        {
            if (Next(NightLightPlan.Read(App.GetSetting), DateTime.Now, _applied, force) is { } kelvin) Paint(kelvin);
        }

        /// <summary>What to paint, if anything. A screen night light never warmed is left alone, calibration and all.</summary>
        internal static int? Next(NightLightPlan plan, DateTime now, int applied, bool force)
        {
            if (plan.WarmAt(now)) return force || applied != plan.Warmth ? plan.Warmth : null;
            return applied != NightLightPlan.Daylight ? NightLightPlan.Daylight : null;
        }

        private static string Marker(int process) => @"Local\KillerShell.NightLight." + process;

        // Each screen's own curve, kept from before night light first warmed it, so a calibrated screen gets its
        // calibration back. Null is the straight line.
        private static readonly System.Collections.Generic.Dictionary<string, ushort[]?> _original = new(StringComparer.OrdinalIgnoreCase);

        private static void Paint(int kelvin)
        {
            bool painted = false;
            var device = new DisplayDevice { cb = Marshal.SizeOf<DisplayDevice>() };
            for (uint i = 0; EnumDisplayDevices(null, i, ref device, 0); i++, device.cb = Marshal.SizeOf<DisplayDevice>())
            {
                if ((device.StateFlags & 1) == 0) continue;   // attached to the desktop
                IntPtr dc = CreateDC(null, device.DeviceName, null, IntPtr.Zero);
                if (dc == IntPtr.Zero) continue;
                try
                {
                    if (kelvin != NightLightPlan.Daylight && !_original.ContainsKey(device.DeviceName))
                    {
                        var captured = new ushort[768];
                        _original[device.DeviceName] = GetDeviceGammaRamp(dc, captured) ? Original(captured, kelvin) : null;
                    }
                    _original.TryGetValue(device.DeviceName, out var own);
                    painted |= SetDeviceGammaRamp(dc, Ramp(kelvin, own));
                }
                finally { DeleteDC(dc); }
            }
            // A ramp Windows refused leaves the screen as it was, so the next tick tries again.
            if (!painted) return;
            _applied = kelvin;
            if (kelvin == NightLightPlan.Daylight) _original.Clear();   // calibration may change by tomorrow night
        }

        /// <summary>The screen's own curve, or null when it is the warm one another KillerShell already painted.</summary>
        internal static ushort[]? Original(ushort[] captured, int kelvin)
            => System.Linq.Enumerable.SequenceEqual(captured, Ramp(kelvin)) ? null : captured;

        private static bool LastOneOut()
        {
            using var me = Process.GetCurrentProcess();
            bool alone = true;
            foreach (var process in Process.GetProcessesByName(me.ProcessName))
            {
                using (process)
                {
                    if (process.Id == me.Id || !alone) continue;
                    // Helpers and windows that never kept the light hold no marker, so they don't count.
                    if (System.Threading.Mutex.TryOpenExisting(Marker(process.Id), out var marker)) { marker.Dispose(); alone = false; }
                }
            }
            return alone;
        }

        /// <summary>Red, green and blue ramps for a color temperature on top of the screen's own curve (the straight line
        /// without one), kept inside what Windows accepts.</summary>
        internal static ushort[] Ramp(int kelvin, ushort[]? own = null)
        {
            var (red, green, blue) = Tint(kelvin);
            var ramp = new ushort[768];
            for (int i = 0; i < 256; i++)
            {
                int identity = i * 257;
                ramp[i] = Clamp(identity, own?[i] ?? identity, red);
                ramp[256 + i] = Clamp(identity, own?[256 + i] ?? identity, green);
                ramp[512 + i] = Clamp(identity, own?[512 + i] ?? identity, blue);
            }
            return ramp;
        }

        private static ushort Clamp(int identity, int own, double scale)
            => (ushort)Math.Max(identity - 32000, Math.Min(own, (int)Math.Round(own * scale)));

        /// <summary>How much of each channel a white lit at <paramref name="kelvin"/> has, from 0 to 1.</summary>
        internal static (double Red, double Green, double Blue) Tint(int kelvin)
        {
            if (kelvin >= NightLightPlan.Daylight) return (1, 1, 1);
            double t = kelvin / 100.0;
            double green = (99.4708025861 * Math.Log(t) - 161.1195681661) / 255;
            double blue = t <= 19 ? 0 : (138.5177312231 * Math.Log(t - 10) - 305.0447927307) / 255;
            return (1, Math.Max(0, Math.Min(1, green)), Math.Max(0, Math.Min(1, blue)));
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DisplayDevice
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplayDevices(string? device, uint index, ref DisplayDevice info, uint flags);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateDC(string? driver, string device, string? output, IntPtr mode);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern bool SetDeviceGammaRamp(IntPtr dc, ushort[] ramp);

        [DllImport("gdi32.dll")]
        private static extern bool GetDeviceGammaRamp(IntPtr dc, [Out] ushort[] ramp);
    }
}
