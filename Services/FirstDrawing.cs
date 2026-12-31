using System;
using KillerFamily.Shell;

namespace KillerShell.Services
{
    /// <summary>What KillerShell does when the graphics driver hangs in the first drawing. The watching itself is shared by
    /// the Killer apps (Shell/DrawingGuard.cs).</summary>
    internal static class FirstDrawing
    {
        /// <summary>Everything but the jobs that end by themselves. Whoever started one of those waits for its answer.</summary>
        internal static bool StartsAgain(string[] args)
            => args.Length == 0 || !(args[0].StartsWith("/", StringComparison.Ordinal)
                || args[0] == ProcessRestart.ElevatedArgument
                || UpdateHelper.Is(args)
                || string.Equals(args[0], "--recycle", StringComparison.OrdinalIgnoreCase)
                || string.Equals(args[0], "--elevated-save", StringComparison.OrdinalIgnoreCase));

        /// <summary>The keeper ends a taskbar that hangs and starts another one (Desktop/Keeper.cs). True when that one
        /// should leave the graphics card alone.</summary>
        internal static bool BarGoesWithout(bool oneBefore, bool drew, bool memoryIsTight) => oneBefore && !drew && !memoryIsTight;

        /// <summary>The first drawing of a start with these arguments. A start that opens a window is tried once more when
        /// the driver hangs. One that doesn't is only ended, after a minute, because nobody would see it hang.</summary>
        internal static void Run(Action draw, string[] args)
        {
            if (DrawingGuard.Again) App.WriteCrashLog("drawing", new TimeoutException(
                "The graphics driver didn't answer, so KillerShell was started again and draws without the graphics card."));
            bool drawn = false;
            if (DrawingGuard.Again || StartsAgain(args))
                DrawingGuard.Watch(args, null, args.Length > 0 ? [args[0]] : [], () => { draw(); drawn = true; });
            else DrawingGuard.TryOut();
            if (!drawn) draw();   // the guard leaves a start under a debugger alone, its drawing too
        }
    }
}
