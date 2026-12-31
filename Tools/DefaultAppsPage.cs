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
            Children.Add(Stack(Card(_links), Card(_files), Line(0xE946, "Str_Pc_DefaultNote")));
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
                var row = group.Children.OfType<PcRow>().FirstOrDefault(found => (string)found.Tag == app.Type);
                if (row == null) group.Children.Add(row = Build(app.Type));

                var box = row.Children.OfType<ComboBox>().Single();
                if (box.IsDropDownOpen) continue;
                Fill(box, (app.Others ?? []).Select(other => (BidiText.Isolate(other.Name)!, (object)other.Page))
                    .Prepend((app.Name.Length == 0 ? Loc("Str_Pc_NoDefault") : BidiText.Isolate(app.Name)!, "")), "");
                row.Children.OfType<Image>().Single().Source = app.File.Length > 0 ? IconCache.ForProgram(app.File, 32)
                    : app.AppId.Length > 0 ? Desktop.WindowIcons.OfId(app.AppId, 32) : null;
            }
        }

        private PcRow Build(string type)
        {
            ComboBox? box = null;
            box = Box<string>("Default" + type, page =>
            {
                if (page.Length == 0) return;
                // Windows makes the change, so the app in use stays shown until it has.
                Quietly(() => box!.SelectedIndex = 0);
                OpenPage(page);
            });
            (Controls.IconCode, string?) look = type switch
            {
                "http" => (0xE774, "Str_Pc_WebLinks"),
                "mailto" => (0xE715, "Str_Pc_EmailLinks"),
                ".jpg" => (0xE8B9, "Str_QA_Pictures"),
                ".mp3" => (0xE8D6, "Str_Pc_Music"),
                ".mp4" => (0xE8B2, "Str_Pc_Videos"),
                ".txt" => ((0xE8E3, "text-short"), "Str_Pc_TextFiles"),
                ".zip" => (0xE7B8, null),
                _ => ((0xE8A5, "document"), null),
            };
            var (glyph, key) = look;
            var row = key == null ? SetFor(glyph, type.TrimStart('.').ToUpperInvariant(), box) : Set(glyph, key, box);
            row.Tag = type;
            row.ColumnDefinitions.Insert(2, new ColumnDefinition { Width = new GridLength(28) });
            SetColumn(box, 3);
            var icon = new Controls.PixelImage { Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            SetColumn(icon, 2);
            row.Children.Add(icon);
            return row;
        }
    }
}
