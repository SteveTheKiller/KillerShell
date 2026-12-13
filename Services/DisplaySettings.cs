using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Services
{
    /// <summary>What a screen shows. Turn counts quarter turns, as Windows does.</summary>
    internal sealed record DisplayMode(int Width, int Height, int Hertz, int Turn);

    /// <summary>One connected screen: Windows' name for it, where its corner is, and what it shows. The main screen's corner is 0, 0.</summary>
    internal sealed record DisplayScreen(string Id, int X, int Y, DisplayMode Mode)
    {
        internal bool IsMain => X == 0 && Y == 0;
    }

    /// <summary>Where screens are read and changed (WindowsDisplay.cs). Tests put their own here.</summary>
    internal interface IDisplayStore
    {
        IReadOnlyList<DisplayScreen> Screens();
        /// <summary>What the screen can show the way it is turned now.</summary>
        IReadOnlyList<DisplayMode> Modes(string screen);
        /// <summary>Changes the screen without saving it, so signing in again brings back what was saved.</summary>
        bool Show(string screen, DisplayMode mode);
        bool Save(string screen, DisplayMode mode);
        /// <summary>Places every screen at once. The one at 0, 0 is the main one.</summary>
        bool Arrange(IReadOnlyList<(string Screen, int X, int Y)> places);
    }

    /// <summary>
    /// A change is only shown at first. It is saved when the user keeps it and goes back when they don't, because a
    /// screen that can't show a mode leaves nothing to click on.
    /// </summary>
    internal sealed class DisplaySettings(IDisplayStore windows)
    {
        private (string Screen, DisplayMode Before, DisplayMode Now, IReadOnlyList<(string Screen, int X, int Y)> Places)? _waiting;

        /// <summary>True from a change until it is kept or undone.</summary>
        internal bool Waiting => _waiting != null;

        internal IReadOnlyList<DisplayScreen> Screens() => windows.Screens();
        internal IReadOnlyList<DisplayMode> Modes(string screen) => windows.Modes(screen);

        internal bool Try(string screen, DisplayMode mode)
        {
            GoBack();
            var screens = windows.Screens();
            if (screens.FirstOrDefault(found => found.Id == screen)?.Mode is not { } before || !windows.Show(screen, mode)) return false;
            _waiting = (screen, before, mode, Places(screens));
            return true;
        }

        internal bool Keep()
        {
            if (_waiting is not { } change) return true;
            if (!windows.Save(change.Screen, change.Now))
            {
                GoBack();
                return false;
            }
            _waiting = null;
            var places = Places(windows.Screens());
            if (!places.SequenceEqual(change.Places)) windows.Arrange(places);
            return true;
        }

        internal void GoBack()
        {
            if (_waiting is not { } change) return;
            _waiting = null;
            windows.Show(change.Screen, change.Before);
            if (!Places(windows.Screens()).SequenceEqual(change.Places)) windows.Arrange(change.Places);
        }

        // Windows moves the screens beside one that grows or shrinks.
        private static IReadOnlyList<(string Screen, int X, int Y)> Places(IEnumerable<DisplayScreen> screens)
            => [.. screens.Select(screen => (screen.Id, screen.X, screen.Y))];

        internal bool MakeMain(string screen)
        {
            var screens = windows.Screens();
            return screens.FirstOrDefault(found => found.Id == screen) is { } main
                && windows.Arrange([.. screens.Select(found => (found.Id, found.X - main.X, found.Y - main.Y))]);
        }

        /// <summary>The sizes to offer, largest first. Windows itself doesn't offer less than 800 x 600.</summary>
        internal static IReadOnlyList<(int Width, int Height)> Sizes(IEnumerable<DisplayMode> modes, DisplayMode now)
            => [.. modes.Append(now).Where(mode => mode.Width * mode.Height >= 800 * 600 || (mode.Width, mode.Height) == (now.Width, now.Height))
                .Select(mode => (mode.Width, mode.Height)).Distinct()
                .OrderByDescending(size => (long)size.Width * size.Height).ThenByDescending(size => size.Width)];

        internal static IReadOnlyList<int> Rates(IEnumerable<DisplayMode> modes, DisplayMode now)
            => [.. modes.Append(now).Where(mode => (mode.Width, mode.Height) == (now.Width, now.Height))
                .Select(mode => mode.Hertz).Distinct().OrderByDescending(hertz => hertz)];

        /// <summary>The new size at the rate in use, or at the fastest one it has.</summary>
        internal static DisplayMode Resized(IEnumerable<DisplayMode> modes, DisplayMode now, (int Width, int Height) size)
        {
            var resized = now with { Width = size.Width, Height = size.Height };
            int[] rates = [.. modes.Where(mode => (mode.Width, mode.Height) == size).Select(mode => mode.Hertz)];
            return rates.Length == 0 || rates.Contains(now.Hertz) ? resized : resized with { Hertz = rates.Max() };
        }

        internal static DisplayMode Turned(DisplayMode now, int turn)
            => (now.Turn + turn) % 2 == 0 ? now with { Turn = turn } : now with { Turn = turn, Width = now.Height, Height = now.Width };

        /// <summary>The name of a way to turn the screen, by how it would read and not by the number, since a tablet's panel
        /// starts out upright.</summary>
        internal static string TurnName(DisplayMode now, int turn)
        {
            var turned = Turned(now, turn);
            return (turned.Width >= turned.Height, turn < 2) switch
            {
                (true, true) => "Str_Pc_Landscape",
                (true, false) => "Str_Pc_LandscapeFlipped",
                (false, true) => "Str_Pc_Portrait",
                _ => "Str_Pc_PortraitFlipped",
            };
        }
    }
}
