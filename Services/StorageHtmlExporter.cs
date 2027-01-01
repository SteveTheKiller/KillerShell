using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using KillerShell.Tools;

namespace KillerShell.Services
{
    internal sealed class StorageHtmlExporter
    {
        internal sealed class Palette
        {
            internal string Key = "", NameKey = "", Label = "", Bg = "#1c1c1c", Surface = "#333333",
                Pane = "#3a3a3a", Accent = "#50aee8", Text = "#e0e0e0",
                Muted = "#a0a0a0", Border = "#3f3f3f", Hover = "#404040";
            /// <summary>The colors inside a card or a table, where a theme has a light window and dark panes. Null where one set does for both.</summary>
            internal Palette? Inside;
            /// <summary>What the theme's dot is filled with.</summary>
            internal string Dot => Inside == null ? Pane : Bg;
            internal bool LightWindow => Inside != null || Key == "light";

            /// <summary>The style rule that gives these parts of a report the colors of a pane, or nothing.</summary>
            internal string InsideRule(string parts, Action<StringBuilder>? more = null)
            {
                if (Inside is not { } p) return "";
                var rule = new StringBuilder("html.theme-" + Key + " :is(" + parts + "){--surface:" + p.Surface + ";--pane:" + p.Pane + ";--accent:var(--picked," + p.Accent
                    + ");--text:" + p.Text + ";--muted:" + p.Muted + ";--border:" + p.Border + ";--hover:" + p.Hover);
                more?.Invoke(rule);
                return rule.Append(";color:var(--text)}").ToString();
            }
        }

        /// <summary>The report's script for the accent it was saved in, as <c>accentFor(theme)</c>. The accent of a light window is dark and one of a
        /// dark window is bright, so neither goes along to a theme where it can't be read. That one has its own.</summary>
        internal static string AccentScript(IEnumerable<Palette> palettes, string current, string accent) =>
            "var L={" + string.Join(",", palettes.Where(p => p.LightWindow).Select(p => "'" + p.Key + "':1")) + "};function accentFor(k){var e=document.documentElement.style;"
            + "if(k==='" + current + "'||!L[k]&&!L['" + current + "'])e.setProperty('--accent','" + accent + "');else e.removeProperty('--accent')}";

        private static readonly (string Key, string Label, string File)[] ThemeFiles =
        [
            ("dark", "Dark", "Dark"), ("light", "Light", "Light"),
            ("black", "Black", "Black"), ("98se", "98SE", "98SE"),
            ("trashpolka", "Trash Polka", "TrashPolka"), ("exposure", "Exposure", "Exposure"),
            ("bruised", "Bruised", "Bruised"), ("mourning", "Mourning", "Mourning"),
            ("sepulchre", "Sepulchre", "Sepulchre"), ("ectoplasm", "Ectoplasm", "Ectoplasm"),
            ("decay", "Decay", "Decay"), ("malaise", "Malaise", "Malaise"),
            ("delirium", "Delirium", "Delirium")
        ];

        internal static void Export(string outputPath, StorageReport report)
        {
            var palettes = LoadPalettes();
            string current = ThemeManager.Current == Theme.SE98
                ? "98se" : ThemeManager.Current.ToString().ToLowerInvariant();
            string accent = BrushHex(Application.Current?.TryFindResource("PrimaryBrush"), "#50aee8");
            var all = Descendants(report.Root).ToList();
            var folders = all.Where(n => n.IsDirectory && !ReferenceEquals(n, report.Root))
                .OrderByDescending(n => n.Size).Take(50).ToList();
            var files = all.Where(n => !n.IsDirectory).OrderByDescending(n => n.Size).Take(50).ToList();
            var sb = new StringBuilder();

            sb.Append("<!doctype html><html lang='").Append(LocaleManager.LanguageTag)
              .Append("' class='theme-").Append(current)
              .Append("'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>")
              .Append("<title>").Append(E(L("Str_StRpt_Title", "KillerShell Storage Report"))).Append("</title><style>");
            foreach (var p in palettes)
            {
                sb.Append("html.theme-").Append(p.Key).Append("{--bg:").Append(p.Bg)
                  .Append(";--surface:").Append(p.Surface).Append(";--pane:").Append(p.Pane)
                  .Append(";--accent:").Append(p.Accent).Append(";--text:").Append(p.Text)
                  .Append(";--muted:").Append(p.Muted).Append(";--border:").Append(p.Border)
                  .Append(";--hover:").Append(p.Hover);
                StorageMapSvg.ThemeVariables(sb, FromHex(p.Bg), FromHex(p.Text), FromHex(p.Muted));
                sb.Append('}').Append(p.InsideRule(".card,.map,table", rule => StorageMapSvg.ThemeVariables(rule, FromHex(p.Inside!.Bg), FromHex(p.Inside.Text), FromHex(p.Inside.Muted))));
            }
            StorageMapSvg.Styles(sb);
            sb.Append("*{box-sizing:border-box}body{margin:0;padding:24px;background:var(--bg);color:var(--text);font:14px 'Segoe UI',sans-serif}.wrap{max-width:1280px;margin:auto}h1,h2{font-family:Consolas,monospace}h1{margin:0}.accent{color:var(--accent)}.top{display:flex;justify-content:space-between;gap:20px;flex-wrap:wrap}.switch{display:flex;gap:6px;flex-wrap:wrap;max-width:340px}.switch button{width:19px;height:19px;border-radius:50%;border:2px solid var(--border);cursor:pointer}.switch button.active{border-color:var(--text)}.meta{color:var(--muted);line-height:1.8}.cards{display:grid;grid-template-columns:repeat(3,1fr);gap:10px;margin:18px 0}.card,.map,table{background:var(--pane);border:1px solid var(--border)}.card{padding:13px}.card b{display:block;font:20px Consolas,monospace;color:var(--accent)}.map{overflow:hidden}.tables{display:grid;grid-template-columns:1fr 1fr;gap:18px}table{border-collapse:collapse;width:100%;table-layout:fixed}th,td{padding:8px 10px;border-bottom:1px solid var(--border);text-align:left}th{background:var(--surface);color:var(--muted)}tr:hover td{background:var(--hover)}td.path{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}td.num{width:110px;text-align:right;font-family:Consolas,monospace}.foot{color:var(--muted);font-size:11px;margin-top:18px}@media(max-width:800px){body{padding:12px}.cards,.tables{grid-template-columns:1fr}}</style></head><body><div class='wrap'>");
            sb.Append("<div class='top'><div><h1>Killer<span class='accent'>Shell</span> Storage</h1><div class='meta'>")
              .Append(E(string.Format(L("Str_StRpt_Generated", "Generated {0}"), DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))))
              .Append("<br>").Append(E(string.Format(L("Str_StRpt_View", "View: {0}"), report.ViewRoot)))
              .Append("<br>").Append(E(string.Format(L("Str_StRpt_ScanRoot", "Scan root: {0}"), report.ScanRoot))).Append("</div></div><div id='themes' class='switch'></div></div>");
            string treemap = E(L("Str_StRpt_Treemap", "Treemap"));
            sb.Append("<div class='cards'><div class='card'><span>").Append(E(L("Str_StRpt_TotalShown", "Total shown"))).Append("</span><b>").Append(Size(report.TotalSize))
              .Append("</b></div><div class='card'><span>").Append(E(L("Str_StRpt_DepthFilter", "Depth filter"))).Append("</span><b>").Append(report.DepthLimit == 0 ? E(L("Str_Storage_DepthAll", "All")) : report.DepthLimit.ToString(CultureInfo.InvariantCulture))
              .Append("</b></div><div class='card'><span>").Append(E(L("Str_StRpt_MinSize", "Minimum size"))).Append("</span><b>").Append(report.MinimumSize == 0 ? E(L("Str_Storage_MinAll", "All")) : Size(report.MinimumSize)).Append("</b></div></div>");
            if (report.Truncated || report.SkippedDirectories > 0)
                sb.Append("<p class='meta'>").Append(E(string.Format(CultureInfo.CurrentCulture,
                    L("Str_StRpt_Partial", "Partial scan: the scan stopped early or could not read some folders, so the totals can be low. Folders not read: {0}"),
                    report.SkippedDirectories))).Append("</p>");
            sb.Append("<h2>").Append(treemap).Append("</h2><div class='map'>");
            StorageMapSvg.Append(sb, report, treemap);
            sb.Append("</div>");
            StorageMapSvg.AppendLegend(sb, report, L);
            sb.Append("<div class='tables'>");
            AddTable(sb, L("Str_StRpt_BigFolders", "Biggest folders"), folders, report.TotalSize);
            AddTable(sb, L("Str_StRpt_BigFiles", "Biggest files"), files, report.TotalSize);
            sb.Append("</div><div class='foot'>").Append(E(string.Format(L("Str_Rpt_GenBy", "Generated by {0}"), "KillerShell"))).Append("</div></div><script>var T=[");
            sb.Append(string.Join(",", palettes.Select(p => "['" + p.Key + "','" + p.Label.Replace("'", "\\u0027") + "','" + p.Dot + "']")));
            sb.Append("];").Append(AccentScript(palettes, current, accent)).Append("var s=document.getElementById('themes');function setTheme(k){document.documentElement.className='theme-'+k;accentFor(k);Array.prototype.forEach.call(s.children,function(b){b.className=b.dataset.k===k?'active':''})}T.forEach(function(t){var b=document.createElement('button');b.title=t[1];b.dataset.k=t[0];b.style.background=t[2];b.onclick=function(){setTheme(t[0])};s.appendChild(b)});setTheme('")
              .Append(current).Append("');</script></body></html>");
            SafeFileWrite.Write(outputPath, Encoding.UTF8.GetPreamble()
                .Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray());
        }

        private static IEnumerable<StorageReportNode> Descendants(StorageReportNode n)
        {
            yield return n;
            foreach (var child in n.Children)
                foreach (var item in Descendants(child)) yield return item;
        }

        private static void AddTable(StringBuilder sb, string title, IList<StorageReportNode> nodes, long total)
        {
            sb.Append("<section><h2>").Append(E(title)).Append("</h2><table><thead><tr><th>").Append(E(L("Str_StRpt_Path", "Path")))
              .Append("</th><th class='num'>").Append(E(L("Str_StRpt_Size", "Size"))).Append("</th><th class='num'>").Append(E(L("Str_StRpt_Percent", "Percent"))).Append("</th></tr></thead><tbody>");
            foreach (var n in nodes)
                sb.Append("<tr><td class='path' title='").Append(E(n.Path)).Append("'>").Append(E(n.Path))
                  .Append("</td><td class='num'>").Append(Size(n.Size)).Append("</td><td class='num'>")
                  .Append(total > 0 ? (100.0 * n.Size / total).ToString("0.0", CultureInfo.InvariantCulture) : "0").Append("%</td></tr>");
            sb.Append("</tbody></table></section>");
        }

        internal static List<Palette> LoadPalettes()
        {
            var result = new List<Palette>();
            foreach (var item in ThemeFiles)
            {
                string nameKey = "Str_Theme_" + (item.File == "98SE" ? "SE98" : item.File), label = L(nameKey, item.Label);
                try
                {
                    static ResourceDictionary Load(string file) => (ResourceDictionary)Application.LoadComponent(new Uri("/KillerShell;component/Themes/" + file + ".xaml", UriKind.Relative));
                    Palette From(ResourceDictionary d) => new() { Key=item.Key, NameKey=nameKey, Label=label, Bg=Hex(d,"BackgroundBrush"), Surface=Hex(d,"SurfaceBrush"), Pane=Hex(d,"PaneBrush"), Accent=Hex(d,"PrimaryBrush"), Text=Hex(d,"TextBrush"), Muted=Hex(d,"MutedTextBrush"), Border=Hex(d,"PaneBorderBrush"), Hover=Hex(d,"RowHoverBrush") };
                    var d = Load(item.File);
                    Palette? inside = null;
                    // These three change as a whole with their color, so the report has the one picked in the app.
                    if (item.File is "Bruised" or "Mourning" or "Sepulchre" && ThemeManager.AccentChoiceFor((Theme)Enum.Parse(typeof(Theme), item.File)).ToString() is var color && color != ThemeAccentRules.BakedAccent(item.File))
                    {
                        var overlay = Load("Accents/" + item.File + "/" + color);
                        if (overlay["PaneColors"] is true)
                        {
                            // A pane's values go over the theme's own file, as in ThemeManager.
                            var pane = Load(item.File);
                            var own = Load("Panes/" + item.File + "/" + color);
                            foreach (object key in own.Keys) pane[key] = own[key];
                            inside = From(pane);
                        }
                        foreach (object key in overlay.Keys) d[key] = overlay[key];
                    }
                    var palette = From(d);
                    palette.Inside = inside;
                    result.Add(palette);
                }
                catch { result.Add(new Palette { Key=item.Key, NameKey=nameKey, Label=label }); }
            }
            return result;
        }

        // A UI string from the live locale resources, English when there is no application
        // (the tests) or no such key. Same helper HtmlExporter uses for the results report.
        private static string L(string key, string fallback) =>
            Application.Current?.TryFindResource(key) as string ?? fallback;

        private static string Hex(ResourceDictionary d, string key) => BrushHex(d[key], "#808080");
        // A report's surfaces are flat, so a theme whose window is a gradient gives the color it starts in.
        private static string BrushHex(object? value, string fallback) => value switch
        {
            SolidColorBrush flat => Hex(flat.Color),
            GradientBrush { GradientStops.Count: > 0 } fade => Hex(fade.GradientStops.OrderBy(stop => stop.Offset).First().Color),
            _ => fallback,
        };
        private static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        private static Color FromHex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        private static string E(string? s) => System.Net.WebUtility.HtmlEncode(s ?? "");
        private static string Size(long b) { const double k=1024,m=k*1024,g=m*1024,t=g*1024; return b>=t?string.Format(CultureInfo.InvariantCulture,"{0:0.00} TB",b/t):b>=g?string.Format(CultureInfo.InvariantCulture,"{0:0.00} GB",b/g):b>=m?string.Format(CultureInfo.InvariantCulture,"{0:0.0} MB",b/m):b>=k?string.Format(CultureInfo.InvariantCulture,"{0:0.0} KB",b/k):$"{b} B"; }
    }
}
