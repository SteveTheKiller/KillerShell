using System;
using System.Globalization;
using System.Windows.Data;

namespace KillerShell.Services
{
    /// <summary>
    /// Keeps a file, folder or tab name in its own reading order inside a window that reads the
    /// other way. Brackets, colons and digits take their direction from their neighbors, so in a
    /// right-to-left window "Local Disk (C:)" drew as "(:Local Disk (C". Explorer wraps each name in
    /// zero-width marks of the name's own direction; this does the same. The marks are invisible
    /// and change nothing in a left-to-right window. Use it for display only, never for a name that
    /// is copied, compared or written back.
    /// </summary>
    // Public so XAML's x:Static resolves it from BAML.
    public static class BidiText
    {
        private const char LeftToRightMark = '‎', RightToLeftMark = '‏';

        public static readonly IValueConverter Converter = new IsolateConverter();

        internal static string? Isolate(string? text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            // The first letter decides, as the Unicode first-strong rule does. Digits, including
            // Arabic-Indic ones, are weak and never decide.
            foreach (char c in text!)
                if (char.IsLetter(c))
                    return InRightToLeftBlock(c) ? RightToLeftMark + text + RightToLeftMark : LeftToRightMark + text + LeftToRightMark;
            return text;
        }

        // The strong right-to-left blocks: Hebrew, Arabic, Syriac, Thaana, NKo, Samaritan,
        // Mandaic, Arabic Extended and the Hebrew and Arabic presentation forms.
        private static bool InRightToLeftBlock(char c) =>
            (c >= '֐' && c <= 'ࣿ') || (c >= 'יִ' && c <= '﷿') || (c >= 'ﹰ' && c <= '﻿');

        private sealed class IsolateConverter : IValueConverter
        {
            public object? Convert(object? value, Type targetType, object? parameter, CultureInfo? culture)
                => value is string text ? Isolate(text) : value;

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
                => throw new NotSupportedException();
        }
    }
}
