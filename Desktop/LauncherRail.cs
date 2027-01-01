using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KillerFamily.Controls;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;

namespace KillerShell.Desktop
{
    /// <summary>The sidebar rail's buttons, along the launcher's top in the order the windows have them.
    /// What a window would show in itself opens in a new one, and the rest are cards here.</summary>
    internal sealed partial class Launcher
    {
        // As the windows' theme menu lists them, which isn't the order they are numbered in.
        private static readonly Theme[] Themes =
        [
            Theme.Dark, Theme.Light, Theme.Black, Theme.SE98, Theme.TrashPolka, Theme.Exposure, Theme.Bruised,
            Theme.Ectoplasm, Theme.Decay, Theme.Malaise, Theme.Sepulchre, Theme.Delirium, Theme.Mourning,
        ];

        private readonly StackPanel _rail = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        private readonly List<(Button Button, string Key)> _railNames = [];
        private Button? _clipboard;   // only shown while the clipboard history is on
        private Locale _locale = LocaleManager.Current;
        private FlowDirection _reads = LayoutDirection.Current;

        private void BuildRail()
        {
            Rail("Bookmarks", 0xE734, "Str_TT_Bookmarks", OpenBookmarks);
            Rail("NewDocument", 0xE7C3, "Str_Rail_NewDoc", _ => OpenWindow("--new-document"));
            BarCard.OnRightClick(Rail("Terminal", 0xE756, "Str_Ks_ScopeTerminal", _ => OpenTool("terminal")), OpenTerminals);
            Rail("SystemTools", 0xE90F, "Str_TT_SystemTools", OpenSystemTools);
            _clipboard = Rail("Clipboard", 0xF0E3, "Str_Clip_Title", _ => OpenTool(ClipboardTool));
            var keys = Rail("Shortcuts", ('?', "help"), "Str_Help_Shortcuts", _ => OpenWindow("--shortcuts"));
            var sign = (TextBlock)((CutIcon)keys.Content).Child;
            sign.FontFamily = new FontFamily("Consolas");
            sign.FontSize = 20;
            Rail("Language", 0xF2B7, "Str_TT_Language", OpenLanguages);
            Rail("Theme", 0xE790, "Str_TT_Theme", OpenThemes);
            Rail("Settings", 0xE713, "Str_Sys_Settings", _ => OpenTool("settings"));
            LocaleManager.LocaleChanged += LanguageChanged;
            Closed += (_, _) => LocaleManager.LocaleChanged -= LanguageChanged;
        }

        private Button Rail(string id, Controls.IconCode glyph, string key, Action<Button> run)
        {
            var button = TopButton("LauncherRail" + id, glyph, key, run);
            button.Margin = new Thickness(0, 0, 4, 0);
            _railNames.Add((button, key));
            _rail.Children.Add(button);
            return button;
        }

        private void FillRail()
        {
            foreach (var (button, key) in _railNames)
            {
                button.ToolTip = WithoutShortcut(Text(key));
                AutomationProperties.SetName(button, (string)button.ToolTip);
            }
            void Opens(string id, string arguments) => Starter(_railNames.First(one => AutomationProperties.GetAutomationId(one.Button) == "LauncherRail" + id).Button, Starts.OwnKey(arguments));
            Opens("NewDocument", "--new-document");
            Opens("Shortcuts", "--shortcuts");
            Opens("Terminal", _tools.First(tool => tool.Id == "terminal").Arguments);
            Opens("Settings", _tools.First(tool => tool.Id == "settings").Arguments);
            _rail.Children[0].Visibility =Places().Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_clipboard == null) return;
            _clipboard.Visibility = _tools.Any(tool => tool.Id == ClipboardTool) ? Visibility.Visible : Visibility.Collapsed;
            if (_saved(ClipSettings.WinVSetting) == "1") _clipboard.ToolTip += " (Win+V)";
            else if (_saved(BarShortcut.Clipboard.Setting) != "0") _clipboard.ToolTip += " (Win+Alt+V)";
        }

        /// <summary>The windows' tooltips end with a shortcut in parentheses that does nothing in this menu.</summary>
        internal static string WithoutShortcut(string tip)
        {
            int at = tip.IndexOf('(');
            return (at > 0 ? tip.Substring(0, at) : tip).Trim();
        }

        /// <summary>A language picked in the card here, or in a window, while this is up.</summary>
        private void LanguageChanged() => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_locale == LocaleManager.Current) return;
            _locale = LocaleManager.Current;
            bool turned = _reads != LayoutDirection.Current;
            _reads = LayoutDirection.Current;
            if (!IsUp) return;
            if (turned)
            {
                // The bar turned around with the language, so this is at the wrong end of it now.
                Dismiss(giveBack: true);
                return;
            }
            _tools = ToolsNow();
            Fill();
        }));

        private void OpenTool(string id)
        {
            var tool = _tools.First(tool => tool.Id == id);
            Open(new LauncherRow(tool.Name, Tool: tool));
        }

        private void OpenWindow(string arguments)
        {
            Dismiss(giveBack: false);
            Starts.OpenOwn(arguments, fromMenu: true);
        }

        private void OpenFolder(string folder)
            => OpenWindow("--cwd \"" + folder + (folder.EndsWith("\\", StringComparison.Ordinal) ? "\\" : "") + "\"");   // C:\ needs its slash, and the quote needs it doubled

        /// <summary>Beside the button, on the side the menu's own content is.</summary>
        private void OpenBeside(ContextMenu card, Button button)
        {
            ShowOpen(card, button);
            ShowCard(card, button, keyboard: true, new Rect(button.ActualWidth, 0, 0, 0));
        }

        private void OpenTiles(Button button, string key, IEnumerable<LauncherTool> tools)
        {
            var card = CardBuilder.Menu(Controls.CardMenus.TileWidth);
            card.Items.Add(CardBuilder.Header(Text(key)));
            card.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(card, "Launcher",
                [tools.Select(tool => new CardTile(tool.Glyph.Text, tool.Name, null, () => Open(new LauncherRow(tool.Name, Tool: tool))) { Icon = tool.Glyph.Name })]), new Thickness(0)));
            OpenBeside(card, button);
        }

        private void OpenSystemTools(Button button)
        {
            string[] ids = ["processes", "performance", "storage", "connections", "pcsettings", "registry", "eventviewer"];
            OpenTiles(button, "Str_TT_SystemTools", ids.Select(id => _tools.First(tool => tool.Id == id)));
        }

        private void OpenTerminals()
            => OpenTiles(_railNames.First(entry => entry.Key == "Str_Ks_ScopeTerminal").Button, "Str_Ks_ScopeTerminal",
                _tools.Where(tool => tool.Id.StartsWith("shell:", StringComparison.Ordinal)));

        // ── Bookmarks ───────────────────────────────────────────────────────────────────────────

        /// <summary>The saved places, or the ones a window starts with when none were ever saved.</summary>
        private IReadOnlyList<string> Places()
            => _saved("Bookmarks") is { } saved ? SavedBookmarks.Paths(saved)
                : [Shell.MainWindow.ThisPc, Shell.MainWindow.RecycleBin, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)];

        private void OpenBookmarks(Button button)
        {
            var menu = new ContextMenu();
            var rows = new Dictionary<string, MenuItem>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in Places())
            {
                var place = new Bookmark { Path = path };
                var row = new MenuItem
                {
                    // A menu's icon column is as wide as a picture, so the space between the two is the name's.
                    Header = new TextBlock { Text = BidiText.Isolate(place.NameLabel), Margin = new Thickness(6, 0, 0, 0) },
                    Icon = new Controls.PixelImage { Width = 16, Height = 16, Source = place.Icon },
                    ToolTip = place.Tip,
                };
                AutomationProperties.SetName(row, place.NameLabel);
                row.Click += (_, _) => OpenFolder(path);
                menu.Items.Add(row);
                if (!Shell.MainWindow.IsPlaceSentinel(path)) rows[path] = row;
            }
            OpenBeside(menu, button);

            // A share that is switched off takes a while to say so, and the menu doesn't wait for it.
            Task.Run(() => SavedBookmarks.Live([.. rows.Keys], paths => Reachability.Reachable(paths, Directory.Exists, TimeSpan.FromSeconds(1))))
                .ContinueWith(checking => Dispatcher.BeginInvoke(new Action(() =>
                {
                    foreach (var missing in rows.Where(row => !checking.Result.Contains(row.Key)))
                    {
                        missing.Value.IsEnabled = false;
                        missing.Value.ToolTip = new Bookmark { Path = missing.Key, Unreachable = true }.Tip;
                        ToolTipService.SetShowOnDisabled(missing.Value, true);
                    }
                })), TaskContinuationOptions.OnlyOnRanToCompletion);
        }

        // ── Language and theme ──────────────────────────────────────────────────────────────────

        // Both stay open after a pick, as the windows' own do. Nothing is applied here: the bar follows what is saved
        // (Bars.CatchUp), and this menu is part of the bar.

        private void OpenLanguages(Button button)
            => OpenBeside(Panel(Shell.MainWindow.LanguageRows(locale => _save("Locale", locale.ToString()))), button);

        private void OpenThemes(Button button)
        {
            var chosen = ThemeManager.Current;
            // The theme flyout's strip (MainWindow.xaml AccentStripHost): a divider, then pills that share the
            // height of the theme list in equal rows.
            var accents = new Grid { Margin = new Thickness(7, 0, 2, 6) };
            var strip = new Grid { ClipToBounds = true };
            var divider = new Border { Width = 1, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 6) };
            divider.SetResourceReference(Border.BackgroundProperty, "MenuBorderBrush");
            strip.Children.Add(divider);
            strip.Children.Add(accents);
            var names = new StackPanel { MinWidth = 150 };
            foreach (var theme in Themes)
            {
                var radio = new RadioButton
                {
                    Style = (Style)FindResource("ThemeRadio"), GroupName = "LauncherTheme", Content = Text("Str_Theme_" + theme),
                    IsChecked = theme == chosen, Tag = theme.ToString(),
                };
                radio.Checked += (_, _) =>
                {
                    chosen = theme;
                    string place = BarAccent.ThemePlace(_saved);
                    if (place == "Theme") BarAccent.Settle(_saved, _save);   // the windows' old color stays Bruised's
                    _save(place, theme == Theme.SE98 ? "98SE" : theme.ToString());   // as ThemeManager saves it
                    Shell.MainWindow.AnnounceTheme();
                    ShowAccents();
                };
                names.Children.Add(radio);
            }
            ((FrameworkElement)names.Children[names.Children.Count - 1]).Margin = new Thickness(0);

            void ShowAccents()
            {
                accents.Children.Clear();
                accents.RowDefinitions.Clear();
                strip.Visibility = ThemeManager.SupportsAccents(chosen) ? Visibility.Visible : Visibility.Collapsed;
                if (strip.Visibility != Visibility.Visible) return;
                var family = chosen;
                string key = BarAccent.KeyOf(family), current = BarAccent.Own(_saved)?.ToString() ?? _saved(key) ?? ThemeManager.AccentChoiceFor(family).ToString();
                var colors = Shell.MainWindow.StripColorsFor(family);
                for (int i = 0; i < colors.Length; i++)
                {
                    var (accent, hex) = colors[i];
                    accents.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                    var dot = new Shell.MainWindow.AccentDot
                    {
                        Style = StripPill, Background = Shell.MainWindow.AccentStripBrush(family, accent, hex),
                        Tag = accent.ToString() == current ? "on" : null, ToolTip = Text("Str_Color_" + accent),
                    };
                    System.Windows.Controls.Grid.SetRow(dot, i);
                    CutTab.SetPlace(dot, i);
                    if (i < colors.Length - 1) dot.SetResourceReference(MarginProperty, "AccentStripDotMargin");
                    AutomationProperties.SetName(dot, Text("Str_Color_" + accent));
                    dot.Click += (_, _) =>
                    {
                        // A bar with an accent of its own, or in a Bruised of its own, gets this one. Otherwise the windows do, and the bar follows.
                        if (BarAccent.Own(_saved) != null || (family == Theme.Bruised && BarAccent.ThemePlace(_saved) == BarAccent.ThemeSetting))
                            BarAccent.Pick(accent, _saved, _save);
                        else
                        {
                            BarAccent.Settle(_saved, _save);
                            _save(key, accent.ToString());
                        }
                        Shell.MainWindow.AnnounceTheme();
                        foreach (Button other in accents.Children) other.Tag = other == dot ? "on" : null;
                    };
                    accents.Children.Add(dot);
                }
            }
            ShowAccents();

            var both = new StackPanel { Orientation = Orientation.Horizontal };
            both.SetResourceReference(MarginProperty, "ThemeFlyoutInnerMargin");
            both.Children.Add(names);
            both.Children.Add(strip);
            OpenBeside(Panel(both), button);
        }

        // The theme flyout's swatch as a Button, so it takes focus and Enter: a cut piece with its ring along the edges. Tag
        // "on" and the pointer ring it in TextBrush, as the flyout does; keyboard focus rings it in PrimaryBrush.
        private static readonly Style StripPill = MakeStripPill();

        private static Style MakeStripPill()
        {
            var pill = new FrameworkElementFactory(typeof(CutFace), "Pill");
            pill.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
            pill.SetValue(Border.BorderBrushProperty, System.Windows.Media.Brushes.Transparent);
            pill.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            pill.SetResourceReference(Border.CornerRadiusProperty, "AccentSwatchCornerRadius");
            pill.SetValue(SnapsToDevicePixelsProperty, true);
            pill.SetValue(CutFace.StandsProperty, true);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = pill };
            Trigger Ring(DependencyProperty property, object value, string brush)
            {
                var trigger = new Trigger { Property = property, Value = value };
                trigger.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension(brush), "Pill"));
                return trigger;
            }
            template.Triggers.Add(Ring(IsMouseOverProperty, true, "TextBrush"));
            template.Triggers.Add(Ring(TagProperty, "on", "TextBrush"));
            template.Triggers.Add(Ring(IsKeyboardFocusedProperty, true, "PrimaryBrush"));
            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(WidthProperty, 26.0));
            style.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Stretch));
            style.Setters.Add(new Setter(CursorProperty, System.Windows.Input.Cursors.Hand));
            style.Setters.Add(new Setter(TemplateProperty, template));
            return style;
        }

        private ContextMenu Panel(FrameworkElement content)
        {
            var card = CardBuilder.Menu();
            card.MinWidth = 0;
            card.MaxWidth = double.PositiveInfinity;
            card.Items.Add(new MenuItem { Header = content, StaysOpenOnClick = true, Style = (Style)FindResource("PanelMenuItem") });
            return card;
        }
    }
}
