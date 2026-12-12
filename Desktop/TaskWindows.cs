using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Desktop
{
    /// <summary>What the taskbar asks about a window before giving it a button.</summary>
    internal sealed record WindowFacts
    {
        internal bool Visible { get; init; }
        internal bool Owned { get; init; }
        internal bool ToolWindow { get; init; }
        internal bool NeverActivates { get; init; }

        /// <summary>The program asked for a taskbar button, whatever else the window is.</summary>
        internal bool AppWindow { get; init; }

        /// <summary>Hidden by Windows while still marked visible: a Store app that is suspended, or a
        /// window on another virtual desktop.</summary>
        internal bool Cloaked { get; init; }
        internal string ClassName { get; init; } = "";
        internal string Title { get; init; } = "";
    }

    internal enum TaskClick { Activate, Restore, Minimize }

    /// <summary>The taskbar's rules about windows, free of Windows calls and of WPF.</summary>
    internal static class TaskWindows
    {
        internal static bool GetsButton(WindowFacts window)
        {
            if (!window.Visible || window.Cloaked || window.ToolWindow || window.Title.Length == 0) return false;
            if ((window.Owned || window.NeverActivates) && !window.AppWindow) return false;
            return window.ClassName is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
        }

        /// <summary>The buttons already there keep their places, and new ones go at the end. Windows
        /// lists windows front to back, so of several new ones the last listed has been open longest.</summary>
        internal static IReadOnlyList<IntPtr> Order(IReadOnlyList<IntPtr> shown, IReadOnlyList<IntPtr> frontToBack)
            => [.. shown.Where(frontToBack.Contains), .. frontToBack.Where(window => !shown.Contains(window)).Reverse()];

        internal static TaskClick Click(bool inFront, bool minimized)
            => minimized ? TaskClick.Restore : inFront ? TaskClick.Minimize : TaskClick.Activate;
    }
}
