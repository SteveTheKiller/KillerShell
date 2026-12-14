using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The app that opens each common kind of link and file, with the others there are for it.</summary>
    internal sealed class DefaultAppsPage : PcPage
    {
        /// <summary>Where the apps come from, and what opens an app's page in Windows Settings. Tests put their own here.</summary>
        internal static Func<IReadOnlyList<DefaultApp>> Source { get; set; } = DefaultApps.Read;
        internal static Action<string> OpenPage { get; set; } = page => ShellOpen.Open(page);

        private readonly StackPanel _links = new(), _files = new();

        internal DefaultAppsPage()
        {
            var all = new StackPanel();
            all.Children.Add(Section(null, _links));
            all.Children.Add(Section(null, _files));
            all.Children.Add(Note("Str_Pc_DefaultNote"));
            Children.Add(all);
        }

        internal override string Id => "apps";
        internal override string NameKey => "Str_Pc_DefaultApps";
        internal override int Glyph => 0xECAA;
        internal override string WindowsPage => "defaultapps";

        internal override void Refresh() => Run(() => true, () => Source(), Show);

        private void Show(IReadOnlyList<DefaultApp> apps)
        {
            foreach (var app in apps)
            {
                var group = app.Type[0] == '.' ? _files : _links;
                // The boxes stay, so the one in use keeps the keyboard.
                var row = group.Children.OfType<Grid>().FirstOrDefault(found => (string)found.Tag == app.Type);
                if (row == null) group.Children.Add(row = Build(app.Type));

                var box = row.Children.OfType<ComboBox>().Single();
                if (box.IsDropDownOpen) continue;
                Fill(box, (app.Others ?? []).Select(other => (BidiText.Isolate(other.Name)!, (object)other.Page))
                    .Prepend((app.Name.Length == 0 ? Loc("Str_Pc_NoDefault") : BidiText.Isolate(app.Name)!, "")), "");
                row.Children.OfType<Image>().Single().Source = app.File.Length > 0 ? IconCache.ForProgram(app.File, 32)
                    : app.AppId.Length > 0 ? Desktop.WindowIcons.OfId(app.AppId, 32) : null;
            }
        }

        private Grid Build(string type)
        {
            ComboBox? box = null;
            box = Box<string>("Default" + type, page =>
            {
                if (page.Length == 0) return;
                // Windows makes the change, so the app in use stays shown until it has.
                Quietly(() => box!.SelectedIndex = 0);
                OpenPage(page);
            });
            string? key = type switch
            {
                "http" => "Str_Pc_WebLinks",
                "mailto" => "Str_Pc_EmailLinks",
                ".jpg" => "Str_QA_Pictures",
                ".mp3" => "Str_Pc_Music",
                ".mp4" => "Str_Pc_Videos",
                ".txt" => "Str_Pc_TextFiles",
                _ => null,
            };
            var row = key == null ? NamedRow(type.TrimStart('.').ToUpperInvariant(), box) : Row(key, box);
            row.Tag = type;
            row.ColumnDefinitions.Insert(1, new ColumnDefinition { Width = new GridLength(28) });
            SetColumn(box, 2);
            var icon = new Image { Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            SetColumn(icon, 1);
            row.Children.Add(icon);
            return row;
        }
    }
}
