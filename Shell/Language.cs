using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Services;

// KillerUI / Grunge - title-bar language picker. Partial of MainWindow.
// MainWindow.xaml provides a LangButton whose Button.ContextMenu is x:Name="LangMenu".
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        // English pinned first; the rest alphabetical by locale code. Native name left, code right.
        private static readonly (Locale Loc, string Name, string Code)[] Languages =
        [
            (Locale.EnUS, "English",     "en-US"),
            (Locale.Ar,   "العربية",      "ar"),
            (Locale.Bn,   "বাংলা",        "bn"),
            (Locale.CsCZ, "Čeština",     "cs-CZ"),
            (Locale.De,   "Deutsch",     "de-DE"),
            (Locale.Es,   "Español",     "es"),
            (Locale.FaIR, "فارسی",        "fa-IR"),
            (Locale.Fr,   "Français",    "fr-FR"),
            (Locale.HeIL, "עברית",        "he-IL"),
            (Locale.HiIN, "हिन्दी",        "hi-IN"),
            (Locale.HuHU, "Magyar",       "hu-HU"),
            (Locale.IdID, "Bahasa Indonesia", "id-ID"),
            (Locale.ItIT, "Italiano",     "it-IT"),
            (Locale.JaJP, "日本語",       "ja-JP"),
            (Locale.KkKZ, "Қазақша",     "kk-KZ"),
            (Locale.KoKR, "한국어",       "ko-KR"),
            (Locale.NbNO, "Norsk bokmål",       "nb-NO"),
            (Locale.NlNL, "Nederlands",   "nl-NL"),
            (Locale.PlPL, "Polski",      "pl-PL"),
            (Locale.PtBR, "Português (Brasil)",      "pt-BR"),
            (Locale.RuRU, "Русский",      "ru-RU"),
            (Locale.SlSI, "Slovenščina", "sl-SI"),
            (Locale.SvSE, "Svenska",     "sv-SE"),
            (Locale.ThTH, "ไทย",          "th-TH"),
            (Locale.TrTR, "Türkçe",     "tr-TR"),
            (Locale.UkUA, "Українська",  "uk-UA"),
            (Locale.UrPK, "اردو",         "ur-PK"),
            (Locale.ViVN, "Tiếng Việt",  "vi-VN"),
            (Locale.ZhCN, "中文 (简体)",  "zh-CN"),
            (Locale.ZhTW, "中文 (繁體)",  "zh-TW"),
        ];

        private void LangButton_Click(object sender, RoutedEventArgs e)
        {
            if (!LangMenu.IsOpen) BuildLanguageMenu(LangMenu);   // rebuild fresh on every open, not on close
            ToggleRailFlyout(LangMenu);
        }

        // Same family flyout standard as ThemeFlyout (MainWindow.xaml): columns of
        // LanguageRow-styled RadioButtons are the ContextMenu's one content item, auto-wrapped by
        // WPF in a PanelMenuItem-styled container. Ported from KillerPDF's XAML-built LangFlyout,
        // built in code here instead of repeated XAML blocks - same RadioButton content, same
        // Grid(name, code) row shape.
        private void BuildLanguageMenu(ContextMenu menu)
        {
            menu.Items.Clear();
            // PanelMenuItem is the gutter-free container for custom menu panels, as in KillerUI.
            menu.Items.Add(new MenuItem
            {
                Header = LanguageRows(PickLanguage),
                StaysOpenOnClick = true,
                Style = (Style)FindResource("PanelMenuItem"),
            });
        }

        /// <summary>Every language to pick from, for this menu and the one in the KillerShell menu (Desktop/LauncherRail.cs).</summary>
        internal static FrameworkElement LanguageRows(Action<Locale> pick)
        {
            var current = LocaleManager.Current;

            // As many columns as there is room for, each read from its top down (LanguageColumns.cs).
            var columns = new KillerShell.Controls.LanguageColumns();
            // Only the languages this app builds in, so no row leaves it on English (ShippedLanguages.cs).
            var shipped = Array.FindAll(Languages, l => ShippedLanguages.Ships(LocaleManager.FileFor(l.Loc)));

            foreach (var (loc, name, code) in shipped)
            {
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var flag = KillerShell.Controls.LanguageFlags.Badge(loc);
                flag.Margin = new Thickness(0, 0, 8, 0);

                // The row's own font (UiFont already falls back to Segoe UI, Microsoft JhengHei UI
                // and Nirmala UI for other scripts), so the ring centers on the label's capitals.
                var nameBlock = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center };
                // Each name reads in its own language's direction, so the Brazilian Portuguese name keeps
                // its parentheses in a right-to-left menu and the Arabic name keeps its order in a left-to-right one.
                nameBlock.FlowDirection = LayoutDirection.For(new System.Globalization.CultureInfo(code));
                var codeBlock = new TextBlock
                {
                    Text = code,
                    Margin = new Thickness(12, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right,
                };
                Grid.SetColumn(nameBlock, 1);
                Grid.SetColumn(codeBlock, 2);
                grid.Children.Add(flag);
                grid.Children.Add(nameBlock);
                grid.Children.Add(codeBlock);

                var radio = new RadioButton
                {
                    GroupName = "LangGroup",
                    Style = (Style)Application.Current.FindResource("LanguageRow"),
                    Content = grid,
                    Tag = loc.ToString(),
                };
                // The code is quieter than the name, except on the picked row's own color.
                void Code(object? sender, RoutedEventArgs? e) => codeBlock.SetResourceReference(TextBlock.ForegroundProperty, radio.IsChecked == true ? "LanguagePickedCodeBrush" : "MutedTextBrush");
                radio.Checked += Code;
                radio.Unchecked += Code;
                radio.IsChecked = loc == current;
                Code(null, null);
                radio.Checked += (_, _) => pick(loc);
                columns.Children.Add(radio);
            }
            return columns;
        }

        private void PickLanguage(Locale loc)
        {
            var before = LayoutDirection.Current;
            LocaleManager.Apply(loc);
            RelocalizeDynamicUi();
            // The family rule: the menu stays open after a pick, so languages can be compared without reopening
            // it. The window turns with the language, but the open menu is a popup of its own that keeps its old
            // direction and corner, so a pick across reading directions turns it and places it again on the
            // rail's new side, still open. It is never closed and reopened for this: reopened under the click
            // that picked, it came back on screen with IsOpen already false, so nothing could close it.
            if (LayoutDirection.Current != before && LangMenu.IsOpen)
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
                {
                    if (!LangMenu.IsOpen) return;   // closed meanwhile (Esc, a click away): leave it closed
                    LangMenu.FlowDirection = LayoutDirection.Current;
                    FlyoutPlacement.UsePane(PaneHost, _treeRight ? SidebarSide.Right : SidebarSide.Left);
                    FlyoutPlacement.Attach(LangMenu, null);
                    // A popup works out its place again whenever an offset changes.
                    LangMenu.HorizontalOffset = 1;
                    LangMenu.HorizontalOffset = 0;
                });
        }

        /// <summary>Look up a localized string; falls back to the key name if missing.</summary>
        private static string Loc(string key) => LocStatic(key);

        private static string FormatMatchCount(int count) =>
            string.Format(Loc(count == 1 ? "Str_Count_Match" : "Str_Count_Matches"), count.ToString("N0"));

        /// <summary>
        /// The same lookup, reachable from a model. Bookmark needs it to name the This PC entry
        /// (Bookmarks.cs), and a model has no window to ask.
        /// </summary>
        internal static string LocStatic(string key)
            => Application.Current.TryFindResource(key) as string ?? key;

        /// <summary>
        /// A failure reason handed up from the service layer, in the interface language.
        /// </summary>
        /// <remarks>
        /// FileOps and ArchiveProvider have no UI dependency and keep it that way: their own
        /// reasons are fixed English tokens, translated HERE where a window exists. Anything
        /// else is an exception message, which Windows already wrote in its own language, and
        /// passes through untouched.
        /// </remarks>
        internal static string LocReason(string reason)
            => ReasonKey(reason) is string key ? LocStatic(key) : reason;

        /// <summary>The string key for a fixed service-layer reason token, or null for anything else.</summary>
        internal static string? ReasonKey(string reason) => reason switch
        {
            "empty name"                      => "Str_Err_EmptyName",
            "invalid characters"              => "Str_Err_InvalidChars",
            "already exists"                  => "Str_Err_AlreadyExists",
            "no file name"                    => "Str_Err_NoFileName",
            "no folder name"                  => "Str_Err_NoFolderName",
            "entry not found"                 => "Str_Err_EntryNotFound",
            "entry escaped extraction folder" => "Str_Err_EntryEscaped",
            "archive entries map to the same output path" => "Str_Err_ArchiveSamePath",
            _                                 => null,
        };

        /// <summary>Re-applies strings set in code so a live language switch updates them.
        /// Static {DynamicResource Str_*} XAML refreshes itself; everything below is the
        /// dynamic remainder: model-computed chips/tooltips, and per-tab status lines
        /// re-rendered from their stored resource key + raw args.</summary>
        internal void RelocalizeDynamicUi()
        {
            RefillAppSettings();                      // AppSettings.cs
            _appSettings?.Settings.Relocalize();      // its Windows pages
            foreach (var pane in AllPanes)
            {
                UpdateDetailsPaneButton(pane);
                ApplyContentDensity(pane);
                ReapplyGroups(pane);   // ResultsView.cs: its group headings are drawn once
            }
            RefitColumns();
            foreach (var root in _treeRoots)
                root.RefreshGroupName(Loc(root.Path == Services.NetworkPlaces.GroupPath ? "Str_Perf_Network" : "Str_Term_Linux"));
            foreach (var bookmark in _bookmarks) bookmark.NotifyLocalized();   // Bookmarks.cs
            SearchButton.Content = Loc(_active.IsSearching ? "Str_Btn_Stop" : "Str_Btn_Search");

            foreach (var tab in AllPanes.SelectMany(pane => pane.Tabs))
            {
                // ANY/ALL chips, name/content chips, and their tooltips (INPC re-raise).
                foreach (var g in tab.Groups)
                {
                    g.RefreshLocalized();
                    foreach (var t in g.Terms) t.RefreshLocalized();
                }

                // Status line: rebuilt from key + args when we have them; transient
                // text (mid-search progress) is left alone.
                if (!string.IsNullOrEmpty(tab.StatusKey))
                    RefreshTabStatus(tab);
                if (tab.ScannedCount >= 0)
                    tab.ScannedLabel = string.Format(Loc("Str_Status_Scanned"), tab.ScannedCount.ToString("N0"));
                if (!string.IsNullOrEmpty(tab.StatsLabel))   // only a search has one
                    tab.StatsLabel = FormatMatchCount(tab.Results.Count);
                if (!string.IsNullOrEmpty(tab.QueryLabel))
                    tab.QueryLabel = BuildQueryLabel(
                        [.. tab.Groups.Where(g => g.Terms.Any(t => !string.IsNullOrWhiteSpace(t.Pattern)))],
                        [.. tab.Filters.Where(f => f.IsActive)]);
                if (tab.PipeArgs is { Length: 3 })
                    tab.PipeLabel = string.Format(Loc("Str_Pipe_Scope"), tab.PipeArgs);
                RetitleInLanguage(tab);   // TitleContext.cs
            }

            // The footer belongs to the focused tab; each visible pane owns its other lines.
            SetFooterStatus(_active.StatusMessage);          // window footer - the live line
            ForEachPane(() =>
            {
                if (_active == null) return;
                Pane.QueryText.Text   = _active.QueryLabel;
                Pane.StatsText.Text   = _active.StatsLabel;
                Pane.ScannedText.Text = _active.ScannedLabel;
                UpdatePaneStatusBar();
                if (!_active.IsSearching)
                {
                    int c = _active.Results.Count;
                    Pane.ResultsHeader.Text = c > 0 ? string.Format(Loc("Str_Lbl_ResultsCount"), c) : Loc("Str_Lbl_Results");
                }
                if (_active.IsBrowsing && PlaceTitle(_active.CurrentFolder) is { } place)
                    Pane.RootPathBox.Text = Pane.ScopePathLabel.Text = place;
                else if (_active.PipeFiles != null)
                    Pane.ScopePathLabel.Text = _active.PipeLabel;
                else if (string.IsNullOrWhiteSpace(Pane.RootPathBox.Text))
                    Pane.ScopePathLabel.Text = Loc("Str_Scope_Empty");
            });
            RefreshTitleSearchContext();
            UpdateTitleContext();
        }
    }
}
