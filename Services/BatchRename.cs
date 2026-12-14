using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Services
{
    /// <summary>One of the items being renamed together. The path can be on disk, on a phone or inside an archive.</summary>
    internal sealed record BatchItem(string Path, bool IsFolder);

    /// <summary>
    /// Gives several items one name with a number each, the way Explorer does: "Trip (1).jpg", "Trip (2).jpg". Every file keeps its
    /// own extension. A number that something else in the folder holds is skipped, and the names the items hold themselves are free
    /// to be shared out again, so a set that lost one closes up instead of starting after the last.
    /// </summary>
    internal static class BatchRename
    {
        /// <summary>The new names, in the order of the items. Only worked out as far as they are read.</summary>
        internal static IEnumerable<string> Names(IReadOnlyList<BatchItem> items, string stem, Func<string, bool> exists)
        {
            var ours = new HashSet<string>(items.Select(item => item.Path), StringComparer.OrdinalIgnoreCase);
            int number = 1;
            foreach (var item in items)
            {
                string name;
                do name = stem + " (" + number++ + ")" + ExtensionOf(item);
                while (exists(FolderOf(item.Path) + name) && !ours.Contains(FolderOf(item.Path) + name));
                yield return name;
            }
        }

        /// <summary>What the box starts with: the name, without the extension that stays.</summary>
        internal static string StemOf(BatchItem item)
        {
            string name = LeafOf(item.Path);
            return name.Substring(0, name.Length - ExtensionOf(item).Length);
        }

        /// <param name="rename">Gives the item at a path a new name, and returns why it couldn't.</param>
        internal static FileOpResult Run(IReadOnlyList<BatchItem> items, IReadOnlyList<string> names, Func<string, string, string?> rename)
        {
            var result = new FileOpResult();
            if (names.Any(name => name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0))
            {
                result.Failed.AddRange(items.Select(item => (item.Path, "invalid characters")));
                return result;
            }
            // What is inside a folder goes before the folder, whose new name would change the path to it.
            var waiting = items.Select((item, i) => new Waiting(item, FolderOf(item.Path) + names[i]))
                .OrderByDescending(each => each.Now.Count(letter => letter is '\\' or '/')).ToList();
            while (waiting.Count > 0)
            {
                var held = new HashSet<string>(waiting.Select(each => each.Now), StringComparer.OrdinalIgnoreCase);
                var ready = waiting.Where(each => !held.Contains(each.Then) || Same(each.Now, each.Then)).ToList();
                if (ready.Count == 0)
                {
                    // All that is left wants a name that another of them holds. One steps aside.
                    var first = waiting[0];
                    if (Move(first, FolderOf(first.Now) + Guid.NewGuid().ToString("N") + ExtensionOf(first.Item)) is { } stuck)
                    {
                        result.Failed.Add((first.Item.Path, stuck));
                        waiting.Remove(first);
                    }
                    continue;
                }
                foreach (var each in ready)
                {
                    waiting.Remove(each);
                    if (Move(each, each.Then) is not { } error)
                    {
                        result.Succeeded++;
                        result.SucceededTargets.Add(each.Then);
                        continue;
                    }
                    result.Failed.Add((each.Item.Path, error));
                    if (!Same(each.Now, each.Item.Path) && Move(each, each.Item.Path) != null) Move(each, FreeNear(each));
                }
            }
            return result;

            string? Move(Waiting each, string to)
            {
                if (string.Equals(each.Now, to, StringComparison.Ordinal)) return null;
                if (rename(each.Now, LeafOf(to)) is { } error) return error;
                result.Changes.Add(FileChange.Moved(each.Now, to, each.Item.IsFolder));
                each.Now = to;
                return null;
            }

            // Its old name has been given away by now, so it gets that name with something after it.
            static string FreeNear(Waiting each)
                => FolderOf(each.Now) + StemOf(each.Item) + " " + Guid.NewGuid().ToString("N").Substring(0, 8) + ExtensionOf(each.Item);
        }

        private sealed class Waiting(BatchItem item, string then)
        {
            internal readonly BatchItem Item = item;
            internal readonly string Then = then;
            internal string Now = item.Path;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>The path up to and including its last separator.</summary>
        private static string FolderOf(string path) => path.Substring(0, path.LastIndexOfAny(['\\', '/']) + 1);

        private static string LeafOf(string path) => path.Substring(path.LastIndexOfAny(['\\', '/']) + 1);

        private static string ExtensionOf(BatchItem item)
        {
            string name = LeafOf(item.Path);
            int dot = item.IsFolder ? -1 : name.LastIndexOf('.');
            return dot > 0 ? name.Substring(dot) : "";
        }
    }
}
