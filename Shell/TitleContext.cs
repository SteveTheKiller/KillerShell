using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using KillerFamily.Theming;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Terminal;

namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        private TextBlock? _activeTitleText;

        private void UpdateTitleContext()
        {
            if (TitleContextHost == null || Pane.Active == null) return;
            if (_activeTitleText == null)
            {
                _activeTitleText = CreateTitleText();
                TitleContextHost.Content = _activeTitleText;
            }
            // The title bar names what KIND of tab is active, never its location: the tab and the
            // location row already show where it is. Bound through Title, which the Processes and
            // Services toggle rewrites, and IsBrowsing, which flips when a folder tab runs a search.
            var tab = Pane.Active;
            _activeTitleText.SetBinding(TextBlock.TextProperty, Follow(tab, TabKindTitle, nameof(SearchTab.Title), nameof(SearchTab.IsBrowsing)));

            // The window's own name and icon, which the taskbar, Alt+Tab and Win+Tab show. They say what is in the
            // window, not which program it is. An administrator window says that it is one.
            _shellIcon ??= Icon;
            SetBinding(TitleProperty, Follow(tab,
                t => WindowName.Of(t.Title, TabKindTitle(t), t.IsTerminal, IsElevated ? Loc("Str_Title_EscalatedName") : null),
                nameof(SearchTab.Title), nameof(SearchTab.IsBrowsing)));
            SetBinding(IconProperty, Follow(tab, t => WindowArt.Of(t) ?? _shellIcon,
                nameof(SearchTab.CurrentFolder), nameof(SearchTab.IsBrowsing), nameof(SearchTab.TabGlyph), nameof(SearchTab.IsSearching), nameof(SearchTab.HasSearch)));
        }

        // KillerShell's own icon, for a tab without a picture and for the Settings window.
        private ImageSource? _shellIcon;

        /// <summary>A value worked out from a tab, again each time one of the named properties changes.</summary>
        private static MultiBinding Follow(SearchTab tab, Func<SearchTab, object?> value, params string[] changes)
        {
            var binding = new MultiBinding { Converter = new TabValue(tab, value), Mode = BindingMode.OneWay };
            foreach (string change in changes) binding.Bindings.Add(new Binding(change) { Source = tab });
            return binding;
        }

        /// <summary>The name of a saved place that is not a folder, in the app's own words, or nothing for a folder.</summary>
        private static string? PlaceTitle(string? path)
            => IsThisPc(path) ? Loc("Str_Nav_ThisPc") : IsRecycleBin(path) ? Loc("Str_Nav_RecycleBin") : IsNetwork(path) ? Loc("Str_Perf_Network") : null;

        /// <summary>After a language change: a tab named in the app's own words says them in the new language.</summary>
        private static void RetitleInLanguage(SearchTab tab)
        {
            if (tab.IsEditor) SetEditorTitle(tab);   // EditorTabs.cs: "Untitled"
            else if (tab.IsPerformanceMonitor) tab.Title = Loc("Str_TabTitle_Performance");
            else if (tab.IsProcessList || tab.IsEventViewer || tab.IsRegistryEditor || tab.IsStorageAnalyzer || tab.IsConnections) tab.Title = TabKindTitle(tab);
            else if (tab.IsBrowsing && PlaceTitle(tab.CurrentFolder) is { } place) tab.Title = tab.RootPath = place;   // RootPath is what the location row says
        }

        /// <summary>
        /// The text beside the wordmark, drawn exactly like KillerPDF's file name: the FileName* theme
        /// resources, FilenameBrush, Ideal formatting and ClearType (the kit's TitleBarText). Under the
        /// window's Display formatting Killer Sans at 18 hinted into a thinner face that read as another font.
        /// </summary>
        internal static TextBlock CreateTitleText()
        {
            var text = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                IsHitTestVisible = false
            };
            TitleBarText.Apply(text);
            return text;
        }

        internal static string TabKindTitle(SearchTab tab)
        {
            if (tab.LaunchProfile?.ConnectionId != null) return "SSH";   // RemoteTabs.cs
            if (tab.Term != null)
                return Loc(tab.Term.ShellKind switch
                {
                    TerminalShellKind.PowerShell => "Str_TitleKind_PowerShell",
                    TerminalShellKind.Cmd => "Str_TitleKind_Cmd",
                    TerminalShellKind.Wsl => "Str_TitleKind_Wsl",
                    _ => "Str_Ks_ScopeTerminal",
                });
            if (tab.Editor != null) return Loc("Str_TitleKind_Editor");
            if (tab.Procs != null) return Loc(tab.Procs.IsProcessesMode ? "Str_TabTitle_Processes" : "Str_TabTitle_Services");
            if (tab.Events != null) return Loc("Str_TabTitle_EventViewer");
            if (tab.Perf != null) return Loc("Str_TitleKind_Performance");
            if (tab.Registry != null) return Loc("Str_TabTitle_RegistryEditor");
            if (tab.Storage != null) return Loc("Str_TabTitle_Storage");
            if (tab.Connections != null) return Loc("Str_TabTitle_Connections");
            return Loc(tab.IsBrowsing ? "Str_TitleKind_FileBrowser" : "Str_TitleKind_Search");
        }

        private sealed class TabValue(SearchTab tab, Func<SearchTab, object?> value) : IMultiValueConverter
        {
            public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
                => value(tab);

            public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
                => throw new NotSupportedException();
        }
    }
}
