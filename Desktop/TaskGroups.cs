using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Desktop
{
    /// <summary>The program a window belongs to. Id is what tells one from another, Name is for people, and
    /// Path is the file it runs from, when Windows will say.</summary>
    internal sealed record TaskApp(string Id, string Name, string Path)
    {
        /// <summary>A window nobody has answered for yet.</summary>
        internal static readonly TaskApp Unknown = new("", "", "");

        internal bool Known => Id.Length > 0;

        /// <summary>A window can name an app of its own, as each browser profile does. After that comes the app
        /// Windows started the program as, and after that the program's file.</summary>
        internal static string IdFrom(string window, string process, string file)
            => window.Length > 0 ? window : process.Length > 0 ? process : file.ToLowerInvariant();
    }

    /// <summary>One taskbar button: a window, all of one program's windows, or a pinned program with none open.</summary>
    internal sealed record TaskGroup(string Key, TaskApp App, IReadOnlyList<OpenWindow> Windows)
    {
        internal string Title => Windows.Count == 1 ? Windows[0].Title : App.Name;
        internal bool Flashing => Windows.Any(w => w.Flashing);
    }

    /// <summary>Shares the windows out over buttons. Free of Windows calls and of WPF, like TaskWindows.</summary>
    internal static class TaskGroups
    {
        internal const string Setting = "TaskbarGroup";

        /// <summary>The pinned programs first, each with its windows, then the rest in the order they opened.
        /// Grouped, a program's button sits where its first window is.</summary>
        internal static IReadOnlyList<TaskGroup> Of(IReadOnlyList<OpenWindow> windows, bool grouped, IReadOnlyList<TaskApp> pins)
        {
            var buttons = new List<TaskGroup>();
            foreach (var pin in pins)
            {
                var own = windows.Where(w => w.App.Id == pin.Id).ToList();
                if (own.Count == 0) buttons.Add(new TaskGroup(KeyOf(pin), pin, []));
                else buttons.AddRange(Share(own, grouped));
            }
            buttons.AddRange(Share(windows.Where(w => pins.All(pin => pin.Id != w.App.Id)), grouped));
            return buttons;
        }

        private static IEnumerable<TaskGroup> Share(IEnumerable<OpenWindow> windows, bool grouped)
            => windows.GroupBy(w => grouped && w.App.Known ? KeyOf(w.App) : "window " + w.Handle)
                .Select(same => new TaskGroup(same.Key, same.First().App, [.. same]));

        internal static string KeyOf(TaskApp app) => "app " + app.Id;
    }

    /// <summary>The order the user dragged the buttons into, pinned and open alike. A button it doesn't know yet stays
    /// beside the one it came after.</summary>
    internal static class TaskOrder
    {
        internal const string Setting = "TaskbarOrder";

        internal static IReadOnlyList<TaskGroup> Apply(IReadOnlyList<TaskGroup> groups, IReadOnlyList<string> order)
        {
            if (order.Count == 0) return groups;
            int before = -1;
            var ranked = new List<(int Rank, int New, int At, TaskGroup Group)>();
            for (int i = 0; i < groups.Count; i++)
            {
                int known = IndexOf(order, groups[i].Key);
                if (known >= 0) before = known;
                ranked.Add((known >= 0 ? known : before, known >= 0 ? 0 : 1, i, groups[i]));
            }
            return [.. ranked.OrderBy(r => r.Rank).ThenBy(r => r.New).ThenBy(r => r.At).Select(r => r.Group)];
        }

        /// <summary>The buttons shown, with one moved before or after another.</summary>
        internal static IReadOnlyList<string> Move(IReadOnlyList<string> shown, string moved, string beside, bool after)
        {
            if (moved == beside || !shown.Contains(moved) || !shown.Contains(beside)) return shown;
            var rest = shown.Where(key => key != moved).ToList();
            rest.Insert(rest.IndexOf(beside) + (after ? 1 : 0), moved);
            return rest;
        }

        /// <summary>A window's place lasts while it is open. A program's is saved.</summary>
        internal static string Save(IEnumerable<string> order) => string.Join("\n", order.Where(key => key.StartsWith("app ", StringComparison.Ordinal)));

        internal static IReadOnlyList<string> Load(string? saved) => [.. (saved ?? "").Split(['\n'], StringSplitOptions.RemoveEmptyEntries)];

        private static int IndexOf(IReadOnlyList<string> order, string key)
        {
            for (int i = 0; i < order.Count; i++) if (order[i] == key) return i;
            return -1;
        }
    }

    /// <summary>Where a dragged button goes.</summary>
    internal static class TaskMoves
    {
        /// <summary>The open windows with a button's own put before or after another button's.</summary>
        internal static IReadOnlyList<IntPtr> Windows(IReadOnlyList<IntPtr> order, TaskGroup moved, TaskGroup beside, bool after)
        {
            var own = moved.Windows.Select(w => w.Handle).ToList();
            var others = beside.Windows.Select(w => w.Handle).Except(own).ToList();
            if (own.Count == 0 || others.Count == 0) return order;
            var rest = order.Except(own).ToList();
            int at = after ? others.Max(w => rest.IndexOf(w)) + 1 : others.Min(w => rest.IndexOf(w));
            rest.InsertRange(Math.Max(0, at), own);
            return rest;
        }

        /// <summary>The pinned programs in their new order, or null when either button isn't one of them.</summary>
        internal static IReadOnlyList<TaskApp>? Pins(IReadOnlyList<TaskApp> pins, TaskApp moved, TaskApp beside, bool after)
        {
            if (moved.Id == beside.Id || pins.All(pin => pin.Id != beside.Id) || pins.FirstOrDefault(pin => pin.Id == moved.Id) is not { } own) return null;
            var rest = pins.Where(pin => pin.Id != moved.Id).ToList();
            rest.Insert(rest.FindIndex(pin => pin.Id == beside.Id) + (after ? 1 : 0), own);
            return rest;
        }
    }

    /// <summary>The programs pinned to the bar, as they are saved: one to a line, its name last.</summary>
    internal static class TaskPins
    {
        internal const string Setting = "TaskbarPins";

        /// <summary>The drag format of an app dragged from the KillerShell menu: its pin, saved as Save saves it.</summary>
        internal const string DragFormat = "KillerShell.TaskPin";

        internal static IReadOnlyList<TaskApp> Load(string? saved)
            => [.. (saved ?? "").Split(['\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split(['|'], 3))
                .Where(parts => parts.Length == 3 && parts[0].Length > 0)
                .Select(parts => new TaskApp(parts[0], parts[2], parts[1]))
                .GroupBy(app => app.Id).Select(same => same.First())];

        // Neither a file's path nor the id Windows gives an app can hold a bar character or a line break.
        internal static string Save(IEnumerable<TaskApp> pins)
            => string.Join("\n", pins.Select(app => app.Id + "|" + app.Path + "|" + app.Name.Replace('\n', ' ')));

        /// <summary>What to save after a program is pinned, or taken off.</summary>
        internal static string Toggle(string? saved, TaskApp app)
        {
            var pins = Load(saved);
            return Save(pins.Any(pin => pin.Id == app.Id) ? pins.Where(pin => pin.Id != app.Id) : pins.Append(app));
        }

        /// <summary>What to save after programs are dropped on the bar: each new one goes at the end.</summary>
        internal static string Add(string? saved, IEnumerable<TaskApp> apps)
        {
            var pins = Load(saved).ToList();
            foreach (var app in apps)
                if (pins.All(pin => pin.Id != app.Id)) pins.Add(app);
            return Save(pins);
        }

        /// <summary>A file, folder or shortcut dropped on the bar, as a pin. A program, or a shortcut to one, goes by
        /// the program's file, so its windows join the button. A shortcut still starts itself, with its own settings.</summary>
        /// <param name="link">A shortcut's target, or null when the file isn't one.</param>
        /// <param name="described">A program's description, or empty.</param>
        internal static TaskApp FromFile(string path, bool isFolder, Func<string, string?> link, Func<string, string> described)
        {
            string ext = System.IO.Path.GetExtension(path);
            string name = isFolder ? (System.IO.Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } folder ? folder : path) : System.IO.Path.GetFileName(path);
            if (!isFolder && ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
                return new TaskApp(TaskApp.IdFrom("", "", link(path) is { Length: > 0 } target ? target : path), System.IO.Path.GetFileNameWithoutExtension(path), path);
            if (!isFolder && ext.Equals(".exe", StringComparison.OrdinalIgnoreCase))
                name = described(path) is { Length: > 0 } own ? own : System.IO.Path.GetFileNameWithoutExtension(path);
            return new TaskApp(TaskApp.IdFrom("", "", path), name, path);
        }
    }
}
