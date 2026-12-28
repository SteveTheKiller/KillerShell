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

        /// <summary>This one runs as administrator, and the taskbar doesn't.</summary>
        internal bool Escalated { get; init; }

        /// <summary>A window can name an app of its own, as each browser profile does. After that comes the app
        /// Windows started the program as, and after that the program's file. KillerShell goes by its file: only a copy that
        /// has registered its package has that name, and its pin has to stay the same one before and after.</summary>
        internal static string IdFrom(string window, string process, string file)
            => window.Length > 0 ? window
                : process.Length > 0 && !(file.Length > 0 && Services.PackageIdentity.IsPackage(process)) ? process : file.ToLowerInvariant();
    }

    /// <summary>One taskbar button: a window, all of one program's windows, or a pinned program with none open.</summary>
    internal sealed record TaskGroup(string Key, TaskApp App, IReadOnlyList<OpenWindow> Windows)
    {
        internal string Title => Windows.Count == 1 ? Windows[0].Title : App.Name;
        internal bool Flashing => Windows.Any(w => w.Flashing);
        internal bool Escalated => Windows.Any(w => w.App.Escalated);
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
                int own = IndexOf(order, groups[i].Key), known = own >= 0 ? own : IndexOf(order, TaskGroups.KeyOf(groups[i].App));
                if (known >= 0) before = known;
                ranked.Add((known >= 0 ? known : before, known >= 0 ? 0 : 1, i, groups[i]));
            }
            return [.. ranked.OrderBy(r => r.Rank).ThenBy(r => r.New).ThenBy(r => r.At).Select(r => r.Group)];
        }

        /// <summary>The order with one of the buttons shown moved before or after another. A program keeps its own place beside
        /// its first window's, for when that closes, and one that isn't open keeps its place among the others.</summary>
        internal static IReadOnlyList<string> Move(IReadOnlyList<string> order, IReadOnlyList<TaskGroup> groups, string moved, string beside, bool after)
        {
            var shown = groups.Select(group => group.Key).ToList();
            if (moved == beside || !shown.Contains(moved) || !shown.Contains(beside)) return order;
            var rest = shown.Where(key => key != moved).ToList();
            rest.Insert(rest.IndexOf(beside) + (after ? 1 : 0), moved);

            var now = new List<string>();
            foreach (string key in rest)
            {
                now.Add(key);
                var app = groups.First(group => group.Key == key).App;
                if (app.Known && !now.Contains(TaskGroups.KeyOf(app))) now.Add(TaskGroups.KeyOf(app));
            }
            var own = now.Where(key => key == moved || key == TaskGroups.KeyOf(groups.First(group => group.Key == moved).App)).ToList();
            int at = 0;
            foreach (string key in order)
            {
                if (now.Contains(key)) { if (!own.Contains(key)) at = now.IndexOf(key) + 1; }
                else if (key.StartsWith("app ", StringComparison.Ordinal)) now.Insert(at++, key);
            }
            return now;
        }

        /// <summary>A window's place lasts while it is open. A program's is saved.</summary>
        internal static string Save(IEnumerable<string> order) => string.Join("\n", order.Where(key => key.StartsWith("app ", StringComparison.Ordinal)));

        internal static IReadOnlyList<string> Load(string? saved) => [.. (saved ?? "").Split(['\n'], StringSplitOptions.RemoveEmptyEntries)];

        /// <summary>The saved order with KillerShell under its file, as <see cref="TaskPins.Repair"/> has it.</summary>
        internal static string Repair(string? saved, string running)
            => string.Join("\n", Load(saved).Select(key => key.StartsWith("app ", StringComparison.Ordinal) && Services.PackageIdentity.IsPackage(key.Substring(4))
                ? "app " + TaskApp.IdFrom("", "", running) : key).Distinct());

        private static int IndexOf(IReadOnlyList<string> order, string key)
        {
            for (int i = 0; i < order.Count; i++) if (order[i] == key) return i;
            return -1;
        }
    }

    /// <summary>The programs pinned to the bar, as they are saved: one to a line, its name last.</summary>
    internal static class TaskPins
    {
        internal const string Setting = "TaskbarPins";

        /// <summary>The drag format of an app dragged from the KillerShell menu: its pin, saved as Save saves it.</summary>
        internal const string DragFormat = "KillerShell.TaskPin";

        /// <summary>Whether a drag could be pinned. Asked over and over during the drag, so the files are only looked at
        /// once they are dropped.</summary>
        internal static bool CanTake(System.Windows.IDataObject data)
            => data.GetDataPresent(DragFormat) || data.GetDataPresent(System.Windows.DataFormats.FileDrop);

        internal static IReadOnlyList<TaskApp> Load(string? saved)
            => [.. (saved ?? "").Split(['\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split(['|'], 3))
                .Where(parts => parts.Length == 3 && parts[0].Length > 0)
                .Select(parts => new TaskApp(parts[0], parts[2], parts[1]))
                .GroupBy(app => app.Id).Select(same => same.First())];

        // Neither a file's path nor the id Windows gives an app can hold a bar character or a line break.
        internal static string Save(IEnumerable<TaskApp> pins)
            => string.Join("\n", pins.Select(app => app.Id + "|" + app.Path + "|" + app.Name.Replace('\n', ' ')));

        /// <summary>What to save before the bar first shows its pins. KillerShell's own went by the name of its package in
        /// 1.8.2, beside one pinned earlier by its file, and one can name a copy that another has replaced. Those
        /// go by the file again, once. All other pins stay as they are.</summary>
        /// <param name="running">The KillerShell that is running.</param>
        internal static string Repair(string? saved, Func<string, bool> exists, string running)
        {
            TaskApp Today(TaskApp pin)
            {
                bool package = Services.PackageIdentity.IsPackage(pin.Id);
                if (!package && !pin.Id.EndsWith(@"\KillerShell.exe", StringComparison.OrdinalIgnoreCase)) return pin;
                string file = package ? pin.Path : pin.Id;
                bool there = file.Length > 0 && exists(file);
                if (there && !package) return pin;
                if (!there) file = running;
                return pin with { Id = TaskApp.IdFrom("", "", file), Path = pin.Path.Length > 0 && exists(pin.Path) ? pin.Path : file };
            }
            var pins = Load(saved);
            var today = pins.Select(Today).GroupBy(pin => pin.Id).Select(same => same.First()).ToList();
            return today.SequenceEqual(pins) ? saved ?? "" : Save(today);
        }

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
