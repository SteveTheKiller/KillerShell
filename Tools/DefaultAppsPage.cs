using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The app that opens each common kind of link and file. Only Windows' own settings may change them.</summary>
    internal sealed class DefaultAppsPage : PcPage
    {
        /// <summary>Where the apps come from. Tests put their own here.</summary>
        internal static Func<IReadOnlyList<DefaultApp>> Source { get; set; } = DefaultApps.Read;

        private readonly StackPanel _all = new();

        internal DefaultAppsPage() => Children.Add(_all);

        internal override string Id => "apps";
        internal override string NameKey => "Str_Pc_DefaultApps";
        internal override int Glyph => 0xECAA;
        internal override string WindowsPage => "defaultapps";

        internal override void Refresh() => Run(() => true, () => Source(), Show);

        private void Show(IReadOnlyList<DefaultApp> apps)
        {
            _all.Children.Clear();
            foreach (var app in apps)
            {
                var name = Value(app.Name);
                if (app.Name.Length == 0)
                {
                    name.SetResourceReference(TextBox.TextProperty, "Str_Pc_NoDefault");
                    name.SetResourceReference(Control.ForegroundProperty, "MutedTextBrush");
                }
                string? key = app.Type switch
                {
                    "http" => "Str_Pc_WebLinks",
                    "mailto" => "Str_Pc_EmailLinks",
                    ".jpg" => "Str_QA_Pictures",
                    ".mp3" => "Str_Pc_Music",
                    ".mp4" => "Str_Pc_Videos",
                    ".txt" => "Str_Pc_TextFiles",
                    _ => null,
                };
                _all.Children.Add(key == null ? NamedRow(app.Type.TrimStart('.').ToUpperInvariant(), name) : Row(key, name));
            }
        }
    }
}
