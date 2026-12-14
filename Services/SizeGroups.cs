using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace KillerShell.Services
{
    /// <summary>Explorer's size groups. The keys start past the date ones (DateGroups.cs), which share the headings' converter.</summary>
    public static class SizeGroups
    {
        public const int Empty = 100, Tiny = 101, Small = 102, Medium = 103, Large = 104, Huge = 105, Gigantic = 106;

        private const long KB = 1024, MB = 1024 * KB, GB = 1024 * MB;

        public static int KeyFor(long bytes) => bytes switch
        {
            <= 0 => Empty,
            < 16 * KB => Tiny,
            < MB => Small,
            < 128 * MB => Medium,
            < GB => Large,
            < 4 * GB => Huge,
            _ => Gigantic,
        };

        /// <summary>Where the group ends, in the units the size column uses, or nothing for empty files.</summary>
        internal static string Limit(int key) => key switch
        {
            Tiny => "(< 16 KB)",
            Small => "(< 1 MB)",
            Medium => "(< 128 MB)",
            Large => "(< 1 GB)",
            Huge => "(< 4 GB)",
            Gigantic => "(> 4 GB)",
            _ => string.Empty,
        };
    }

    /// <summary>The keys the details view groups on: a number for a date or size group, or a type's own name.</summary>
    internal static class GroupKeys
    {
        /// <summary>A row without the thing it's grouped by, such as a folder's size.</summary>
        internal const int Unspecified = -1;

        internal static string ResourceKey(int key) => key switch
        {
            Unspecified => "Str_Group_Unspecified",
            SizeGroups.Empty => "Str_SizeGroup_Empty",
            SizeGroups.Tiny => "Str_SizeGroup_Tiny",
            SizeGroups.Small => "Str_SizeGroup_Small",
            SizeGroups.Medium => "Str_SizeGroup_Medium",
            SizeGroups.Large => "Str_SizeGroup_Large",
            SizeGroups.Huge => "Str_SizeGroup_Huge",
            SizeGroups.Gigantic => "Str_SizeGroup_Gigantic",
            _ => DateGroups.ResourceKey(key),
        };
    }

    /// <summary>A group's key to its heading in the current interface language.</summary>
    public sealed class GroupNameConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is string { Length: > 0 } name) return BidiText.Isolate(name)!;
            int key = value is int number ? number : GroupKeys.Unspecified;
            string heading = Application.Current?.TryFindResource(GroupKeys.ResourceKey(key)) as string ?? string.Empty;
            string limit = SizeGroups.Limit(key);
            return limit.Length == 0 ? heading : heading + " " + BidiText.Isolate(limit);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => Binding.DoNothing;
    }
}
