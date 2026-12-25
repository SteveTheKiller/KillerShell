using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Markup;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>Something Settings' search can go to: an entry of the sidebar, a part of its page, or one setting there.</summary>
    /// <param name="Part">What to open.</param>
    /// <param name="Name">In KillerShell's language.</param>
    /// <param name="Under">The page it is on, or "" when it is that page.</param>
    /// <param name="Spot">What to bring into view, or null for the part's own top.</param>
    /// <param name="English">Its English name, which finds it too.</param>
    internal sealed record SettingsHit(SettingsPart Part, string Name, string Under, FrameworkElement? Spot = null, string English = "");

    /// <summary>Settings' search. It matches as the search in the title bar does (CommandSearch.cs).</summary>
    internal static class SettingsFinder
    {
        private const int Most = 30;

        /// <param name="settings">The single settings by name, in the order of the pages.</param>
        /// <param name="text">A text in KillerShell's language, by its key.</param>
        internal static IReadOnlyList<SettingsHit> Find(string typed, IEnumerable<SettingsHit> settings, Func<string, string> text, Func<string, string> english)
        {
            if (CommandSearch.Normalize(typed).Length == 0) return [];
            var found = new List<(SettingsHit Hit, int Score)>();
            foreach (var entry in SettingsMap.Entries)
            {
                string page = text(entry.NameKey);
                var parts = entry.Parts.Select(id => SettingsMap.Part(id)!).ToList();
                if (parts.All(part => part.NameKey != entry.NameKey))
                    Add(new(parts[0], page, ""), (page, 100), (english(entry.NameKey), 90));
                foreach (var part in parts)
                    Add(new(part, text(part.NameKey), part.NameKey == entry.NameKey ? "" : page),
                        (text(part.NameKey), 100), (english(part.NameKey), 90), (part.Id, 90), (part.Words, 60));
            }
            // A page before a setting that matches as well.
            foreach (var setting in settings) Add(setting, (setting.Name, 95), (setting.English, 85));
            if (found.Count == 0) return [];
            // Letters scattered over a word are worth showing only when nothing has the word itself.
            int least = found.Max(one => one.Score) / 2;
            return [.. found.Where(one => one.Score >= least).OrderByDescending(one => one.Score)
                .GroupBy(one => (one.Hit.Part.Id, one.Hit.Name)).Select(same => same.First().Hit).Take(Most)];

            void Add(SettingsHit hit, params (string, int)[] fields)
            {
                int score = CommandSearch.Score(typed, fields);
                if (score > 0) found.Add((hit, score));
            }
        }

        /// <summary>The settings on a part of a page: the keys of the words on its switches, rows, headings and buttons. What is on
        /// it only because of this PC, such as a device's name, has no key and isn't among them.</summary>
        /// <param name="hidden">Whether to name what isn't showing, for a page that hasn't been filled yet.</param>
        internal static IEnumerable<(string Key, FrameworkElement Spot)> On(DependencyObject part, bool hidden)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(part))
            {
                if (child is not FrameworkElement element || (!hidden && element is not Controls.FoldBody && element.Visibility != Visibility.Visible)) continue;
                if (KeyOf(element, element is TextBlock ? TextBlock.TextProperty : ContentControl.ContentProperty) is { } key) yield return (key, element);
                if (element is ItemsControl or TextBlock) continue;   // a box's choices are its own
                foreach (var below in On(element, hidden)) yield return below;
            }
        }

        // The words themselves can't be asked for: on a page that isn't open they stay in the language they were last shown in.
        private static string? KeyOf(FrameworkElement element, DependencyProperty words)
            => element is TextBlock or ContentControl && element.ReadLocalValue(words) is Expression expression
                && TypeDescriptor.GetConverter(expression) is var known && known.CanConvertTo(typeof(MarkupExtension))
                && known.ConvertTo(expression, typeof(MarkupExtension)) is DynamicResourceExtension { ResourceKey: string key } ? key : null;

        /// <summary>A sentence is an explanation, and not a setting's name.</summary>
        internal static bool IsName(string text)
            => text.TrimEnd() is { Length: > 1 and <= 90 } name && ".。।۔؟?!".IndexOf(name[name.Length - 1]) < 0;
    }
}
