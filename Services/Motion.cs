using System;
using System.Globalization;
using System.Windows;
using KillerShell.Controls;

namespace KillerShell.Services
{
    /// <summary>
    /// How much KillerShell moves: Full (fades and glides), Subtle (fades only) or Off, and how fast. App Settings
    /// saves the choice; every KillerShell process, the taskbar's and the desktop's included, follows it as soon as
    /// it changes. Windows' own "Animation effects" switch isn't asked.
    /// </summary>
    internal static class Motion
    {
        internal const string LevelSetting = "Motion", SpeedSetting = "MotionSpeed";
        internal const string Full = "full", Subtle = "subtle", Off = "off";
        internal const double SlowestSpeed = 0.5, FastestSpeed = 2;

        internal static string Level => App.GetSetting(LevelSetting) is Subtle or Off ? App.GetSetting(LevelSetting)! : Full;

        internal static double Speed => ParseSpeed(App.GetSetting(SpeedSetting));

        internal static double ParseSpeed(string? saved)
            => double.TryParse(saved, NumberStyles.Float, CultureInfo.InvariantCulture, out double speed) && speed > 0
                ? Math.Max(SlowestSpeed, Math.Min(FastestSpeed, speed)) : 1;

        /// <summary>True while anything may move.</summary>
        internal static bool Allowed => Level != Off;

        /// <summary>True while things may slide as well as fade.</summary>
        internal static bool Slides => Level == Full;

        /// <summary>Hands the choice to the kit's shared timing (Controls/Anim.cs).</summary>
        internal static void Apply()
        {
            Anim.Enabled = Allowed;
            Anim.Travel = Level == Subtle ? 0 : 1;
            Anim.Speed = Speed;
        }

        /// <summary>Menus fade in where they are, at the chosen speed, and are there at once with motion off.</summary>
        internal static void FollowMenus() => Anim.FollowMenus(rise: 0);

        internal static void Start(Application app)
        {
            Apply();
            FollowMenus();
            Desktop.SettingsWatch.Start(App.RegKey, () => app.Dispatcher.BeginInvoke(new Action(Apply)));
        }
    }
}
