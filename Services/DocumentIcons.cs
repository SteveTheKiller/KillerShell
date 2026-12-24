using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Services
{
    /// <summary>
    /// The picture of a file that KillerShell itself opens, one for each kind of file. They take the color picked for the
    /// folders (FolderColors.cs). A file that another program opens keeps the picture Windows has for it, except for the
    /// PDFs of KillerPDF, which look the same and take the color too.
    /// </summary>
    internal static class DocumentIcons
    {
        /// <summary>The plain page, for text and for every type that isn't listed here.</summary>
        internal const string Text = "text_document_icon";

        private static readonly (string Kind, string Types)[] Kinds =
        [
            ("markdown", ".md .markdown"),
            ("settings", ".ini .conf .cfg .inf .properties .env .yml .yaml .reg"),
            ("table", ".csv .tsv"),
            ("script", ".ps1 .psm1 .psd1 .bat .cmd"),
            ("html", ".htm .html"),
            ("pdf", ".pdf"),
            ("book", ".epub"),
            ("scan", ".djvu .djv"),
            ("note", ".knote"),
            ("database", ".kndb"),
            ("calendar", ".kcal .ics"),
        ];

        private static readonly Dictionary<string, string> ByType = Kinds
            .SelectMany(kind => kind.Types.Split(' ').Select(type => (Type: type, Icon: kind.Kind + "_document_icon")))
            .ToDictionary(one => one.Type, one => one.Icon, StringComparer.OrdinalIgnoreCase);

        /// <summary>Every picture there is, for the colors.</summary>
        internal static IEnumerable<string> All => Kinds.Select(kind => kind.Kind + "_document_icon").Prepend(Text);

        internal static string NameOf(string extension) => ByType.TryGetValue(extension, out string icon) ? icon : Text;

        /// <summary>Whether a type's registry entry is KillerPDF's own, or the one Windows makes for a program picked by hand.
        /// By that and not by the program's file, which has had more than one name.</summary>
        internal static bool IsKillerPdf(string entry)
            => entry.Equals("KillerPDF.pdf", StringComparison.OrdinalIgnoreCase)
                || (entry.StartsWith(@"Applications\KillerPDF", StringComparison.OrdinalIgnoreCase) && entry.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
    }
}
