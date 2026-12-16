using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>Windows' short date and short time formats for this user. Tests stand in for this, so only a test VM has them changed.</summary>
    internal interface IClockFormats
    {
        string Date();
        string Time();
        bool SetDate(string pattern);
        bool SetTime(string pattern);
    }

    /// <summary>What the clocks show, and the formats to choose from. The clocks use Windows' own formats, as the file list does.</summary>
    internal static class ClockFormats
    {
        private static readonly string[] Dates = ["yyyy-MM-dd", "M/d/yyyy", "dd/MM/yyyy", "dd.MM.yyyy", "d MMM yyyy"];
        private static readonly string[] Times = ["HH:mm", "h:mm tt"];

        internal static string Minutes(DateTime now) => now.ToString("g", CultureInfo.CurrentCulture);
        internal static string Seconds(DateTime now) => now.ToString("G", CultureInfo.CurrentCulture);

        /// <summary>For an upright bar: the time, then the month and day in numbers, with AM or PM on a line of its own.</summary>
        internal static string Narrow(DateTime now)
        {
            var culture = CultureInfo.CurrentCulture;
            return now.ToString("t", culture).Replace(' ', '\n').Replace(' ', '\n') + "\n" + Show(now, WithoutYear(culture.DateTimeFormat.ShortDatePattern), culture);
        }

        /// <summary>With formats of the caller's own. An empty one is Windows'.</summary>
        internal static string Minutes(DateTime now, string date, string time)
        {
            var culture = CultureInfo.CurrentCulture;
            return date.Length == 0 && time.Length == 0 ? Minutes(now)
                : Show(now, date.Length > 0 ? date : culture.DateTimeFormat.ShortDatePattern, culture) + " "
                    + Show(now, time.Length > 0 ? time : culture.DateTimeFormat.ShortTimePattern, culture);
        }

        internal static string Narrow(DateTime now, string date, string time)
        {
            var culture = CultureInfo.CurrentCulture;
            string clock = Show(now, time.Length > 0 ? time : culture.DateTimeFormat.ShortTimePattern, culture);
            return clock.Replace(' ', '\n').Replace('\u00A0', '\n').Replace('\u202F', '\n') + "\n"
                + Show(now, WithoutYear(date.Length > 0 ? date : culture.DateTimeFormat.ShortDatePattern), culture);
        }

        /// <summary>A short time pattern with the seconds after its minutes.</summary>
        internal static string WithSeconds(string time)
        {
            int at = time.IndexOf('m'), end = time.LastIndexOf('m') + 1;
            return at < 0 ? time : time.Insert(end, (at > 0 && !char.IsLetter(time[at - 1]) ? time[at - 1] : ':') + "ss");
        }

        private static event Action? Listeners;

        /// <summary>The clock, the time zone or a format was changed, by this program or another. Not raised on a window's own thread.</summary>
        internal static event Action Changed
        {
            add
            {
                if (Listeners == null)
                {
                    SystemEvents.TimeChanged += OnTime;
                    SystemEvents.UserPreferenceChanged += OnPreference;
                }
                Listeners += value;
            }
            remove
            {
                if (Listeners == null) return;
                Listeners -= value;
                if (Listeners != null) return;
                SystemEvents.TimeChanged -= OnTime;
                SystemEvents.UserPreferenceChanged -= OnPreference;
            }
        }

        private static void OnTime(object? sender, EventArgs e) => Tell();
        private static void OnPreference(object? sender, UserPreferenceChangedEventArgs e) { if (e.Category == UserPreferenceCategory.Locale) Tell(); }

        private static void Tell() => Listeners?.Invoke();

        /// <summary>.NET keeps the time zone and the formats it started with until it is told to look again, and a thread
        /// keeps its own copy of the formats. Call it on the thread that shows them.</summary>
        internal static void LookAgain()
        {
            TimeZoneInfo.ClearCachedData();
            CultureInfo.CurrentCulture.ClearCachedData();
            var name = new StringBuilder(85);
            if (GetUserDefaultLocaleName(name, name.Capacity) == 0) return;
            try { CultureInfo.CurrentCulture = new CultureInfo(name.ToString()); }
            catch (CultureNotFoundException) { /* a region .NET doesn't know, so the one it has stays */ }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetUserDefaultLocaleName(StringBuilder name, int length);

        /// <summary>The last day of the year, so that the day and the month can't be mistaken for each other.</summary>
        internal static IReadOnlyList<(string Name, string Pattern)> DateChoices(string current, CultureInfo region)
            => Choices(current, [.. Dates, Plain(region).ShortDatePattern], new DateTime(DateTime.Today.Year, 12, 31), region);

        internal static IReadOnlyList<(string Name, string Pattern)> TimeChoices(string current, CultureInfo region)
            => Choices(current, [.. Times.Where(time => !time.Contains("tt") || region.DateTimeFormat.PMDesignator.Length > 0), Plain(region).ShortTimePattern],
                new DateTime(2026, 12, 31, 13, 5, 0), region);

        /// <summary>The region's formats as Windows ships them, without the user's own.</summary>
        private static DateTimeFormatInfo Plain(CultureInfo region) => region.Name.Length == 0 ? region.DateTimeFormat : new CultureInfo(region.Name, false).DateTimeFormat;

        /// <summary>The one in use is always there. Of two that look the same, only the first is.</summary>
        private static IReadOnlyList<(string, string)> Choices(string current, string[] known, DateTime example, CultureInfo region)
        {
            string used = Show(example, current, region);
            var all = known.Select(pattern => (Name: Show(example, pattern, region), Pattern: pattern)).ToList();
            int at = all.FindIndex(one => one.Name == used);
            if (at < 0) all.Insert(0, (used, current));
            else all[at] = (used, current);
            return [.. all.GroupBy(one => one.Name).Select(same => same.First())];
        }

        /// <summary>A bare / or : would come out as the separator the region uses now.</summary>
        private static string Show(DateTime value, string pattern, CultureInfo culture)
        {
            var exact = new StringBuilder();
            bool quoted = false;
            foreach (char c in pattern)
            {
                if (c == '\'') quoted = !quoted;
                if (!quoted && c is ('/' or ':')) exact.Append('\\');
                exact.Append(c);
            }
            // One letter alone is the name of a whole format.
            return value.ToString(exact.Length == 1 ? "%" + exact : exact.ToString(), culture);
        }

        /// <summary>A short date pattern without its year and the separator that goes with it, as narrow as it can be.</summary>
        private static string WithoutYear(string pattern)
        {
            int month = pattern.IndexOf('M'), day = pattern.IndexOf('d'), year = pattern.IndexOf('y');
            if (month < 0 || day < 0) return "MM-dd";
            if (pattern.Contains("MMM") || pattern.Contains("ddd") || (year > Math.Min(month, day) && year < Math.Max(month, day))) return day < month ? "d/M" : "M/d";
            string rest = year < 0 ? pattern
                : year < month ? pattern.Substring(Math.Min(month, day))
                : pattern.Substring(0, Math.Max(pattern.LastIndexOf('M', year), pattern.LastIndexOf('d', year)) + 1);
            return rest.Count(c => c == '\'') % 2 != 0 ? "MM-dd" : rest.Replace(" ", "");
        }
    }

    internal sealed class WindowsClockFormats : IClockFormats
    {
        private const int User = 0x400, ShortDate = 0x1F, ShortTime = 0x79, LongTime = 0x1003;

        public string Date() => Read(ShortDate);
        public string Time() => Read(ShortTime);
        public bool SetDate(string pattern) => Write(ShortDate, pattern) && Tell();

        /// <summary>The long time is the same clock with seconds, and programs show either.</summary>
        public bool SetTime(string pattern) => Write(LongTime, ClockFormats.WithSeconds(pattern)) && Write(ShortTime, pattern) && Tell();

        private static string Read(int what)
        {
            var text = new StringBuilder(80);
            return GetLocaleInfo(User, what, text, text.Capacity) > 0 ? text.ToString() : "";
        }

        private static bool Write(int what, string pattern) => SetLocaleInfo(User, what, pattern);

        private static bool Tell()
        {
            SendMessageTimeout(new IntPtr(0xFFFF), 0x1A, IntPtr.Zero, "intl", 2, 2000, out _);
            return true;
        }

        [DllImport("kernel32.dll", EntryPoint = "GetLocaleInfoW", CharSet = CharSet.Unicode)]
        private static extern int GetLocaleInfo(int locale, int what, StringBuilder text, int length);
        [DllImport("kernel32.dll", EntryPoint = "SetLocaleInfoW", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetLocaleInfo(int locale, int what, string text);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr wParam, string lParam, int flags, int milliseconds, out IntPtr result);
    }
}
