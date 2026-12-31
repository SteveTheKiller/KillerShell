using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace KillerShell.Shell
{
    // ═══════════════════════════════════════════════════════════
    //  VISUAL KEYBOARD  -  the other half of the shortcuts card
    // ═══════════════════════════════════════════════════════════
    // Ported from KillerPDF's KeyboardMapOverlay. Same philosophy as ShortcutsOverlay.cs: the
    // board is generated from the tables below, and every brush and label is wired with
    // SetResourceReference so a theme or language switch repaints it live.
    //
    // Category colors are the KsCat* theme brushes shared with the list, so a key's border tells
    // you which group it belongs to. Keycap faces ride PaneBrush / CardBorderBrush / TextBrush,
    // so the board always looks native to the active theme rather than being a pasted-in image.
    //
    // Holding a real Ctrl / Shift / Alt previews that layer, so you can find a chord by pressing
    // the modifier rather than by reading.
    public partial class MainWindow
    {
        private enum KbLayer { Base, Ctrl, CtrlShift, Shift, Alt, AltShift, CtrlAlt, CtrlAltShift }

        private KbLayer _kbLayer = KbLayer.Base;
        private bool _kbBuilt;
        private TextBlock? _kbDetail;
        private TextBlock? _kbHoverAct;   // caption of the key under the mouse (marquee restart on layer switch)
        private string? _kbHoverId;
        private string? _kbFocusId;       // the key with the keyboard focus
        private ModifierKeys _kbHeld;     // the modifiers the board last followed
        internal Func<ModifierKeys> KbModifiers = () => Keyboard.Modifiers;
        private TextBlock? _kbScopeName;  // the applet name in the board's scope caption
        // The caption and the bar are those of a plain key. A key cut from paper has neither (Controls/PaperKey.cs).
        private readonly Dictionary<string, (KeyCap Cap, TextBlock? Act, Rectangle? Bar)> _kbKeys = [];
        private object?[] _kbLook = [];   // what the board was built in (KsLook, ShortcutsOverlay.cs)
        private bool _kbCut;              // whether its keys are cut from paper. 98SE and a contrast theme have the plain ones.
        private readonly Dictionary<KbLayer, Button> _kbLayerBtns = [];

        private const string KsViewSetting = "ShortcutView";   // "list" (default) | "keyboard"

        // ── Bindings ───────────────────────────────────────────────────────────────────────────
        // There is no table here any more. The board used to carry its own KbMap - key id ->
        // (category, label) per layer - beside ShortcutsOverlay's KsRows, and two tables meant
        // two versions of the truth. They had drifted: the map lit bare F7 as "add a filter"
        // after the handler moved that away, lit Ctrl+Shift+C as case-sensitive matching
        // after that moved to Alt+C, and carried Ctrl+Shift+F8 which the list did not have at
        // all. Everything now comes from KsAll (ShortcutsOverlay.cs), which also carries the
        // SCOPE each binding belongs to.
        //
        // The scope is what lets a keycap mean two things. Ctrl+Shift+A had to be left off the
        // board entirely because it is "add a search term" globally and "Run as administrator"
        // on a process row, and one cap cannot say both; the board now shows whichever of them
        // belongs to the tab you are actually on.

        /// <summary>The scope the board is drawn for - the ACTIVE TAB's, resolved on every
        /// open rather than held, since the tab can change while the card is closed.</summary>
        private KsScope _kbScope = KsScope.Global;

        /// <summary>What each keycap shows on the layer now displayed. Rebuilt by
        /// <see cref="SetKbLayer"/>; read by the hover handlers and the detail line, so all
        /// three agree on what a cap currently means.</summary>
        private Dictionary<string, KsBinding> _kbLit = [];

        /// <summary>
        /// Which binding lights which keycap, for one layer in the scope now active.
        /// </summary>
        /// <remarks>
        /// The ACTIVE SCOPE is laid down first and Global only fills the caps it left empty, so
        /// a scoped binding wins its key outright - that is the whole point of the scope column,
        /// and it is why the Storage Analyzer's D / M / C stop claiming to be global keys and
        /// why Enter reads as "zoom in" on that tab. Within one scope the FIRST binding for a cap
        /// wins, which matters for the Processes grid: Delete is End task in Processes mode and
        /// Stop in Services mode, and the cap shows the mode the tab opens in.
        /// </remarks>
        private Dictionary<string, KsBinding> KbLit(KbLayer layer)
        {
            var lit = new Dictionary<string, KsBinding>();

            foreach (var b in KsAll)
            {
                if (b.Layer != layer || b.Scope != _kbScope) continue;
                foreach (string cap in b.Caps)
                    if (!lit.ContainsKey(cap)) lit[cap] = b;
            }

            if (_kbScope != KsScope.Global)
                foreach (var b in KsAll)
                {
                    if (b.Layer != layer || b.Scope != KsScope.Global) continue;
                    if (_kbScope == KsScope.Terminal && b.Label == "Str_Tray_Exit") continue;   // a shell keeps Ctrl+Q (TerminalTabs.cs)
                    foreach (string cap in b.Caps)
                        if (!lit.ContainsKey(cap)) lit[cap] = b;
                }

            return lit;
        }

        // ── What a key says ────────────────────────────────────────────────────────────────────
        // A key has room for one or two short words, so it doesn't get the list's sentence. This is the short name of every
        // label that needs one, for this map and the website's (shell-landing/generate-shortcuts.ps1 reads the lines). A label
        // that isn't here is short enough itself. "Str_Label C" is for the key C alone, and "Str_Label Shift" for one layer.
        // The name is a string of the app, words that are the same in every language, or, with a bar, a string and what goes
        // into its {0}. The whole sentence is in the list, in the line below the map and in what a screen reader says.
        private static readonly Dictionary<string, string> KbShort = new()
        {
            ["Str_Ks_Run"] = "Str_Card_Search",
            ["Str_Ks_SearchPanel"] = "Str_Cap_SearchPanel",
            ["Str_Ks_AddTerm"] = "Str_Btn_AddTerm",
            ["Str_Ks_FilterResults"] = "Str_Cap_Filter",
            ["Str_Ks_Pipe"] = "Str_Cap_SearchResults",
            ["Str_Ks_BackForward Left"] = "Str_Cap_Back",
            ["Str_Ks_BackForward Right"] = "Str_Cap_Forward",
            ["Str_Ks_Back"] = "Str_Cap_Back",
            ["Str_Ks_Up"] = "Str_TT_Up",
            ["Str_Ks_Address"] = "Str_Remote_Address",
            ["Str_Ks_Folder"] = "Str_Pc_SlideFolder",
            ["Str_Ks_Bookmarks"] = "Str_Cap_Bookmarks",
            ["Str_Ks_JumpBookmark"] = "Str_Cap_Bookmark|#",
            ["Str_Ks_JumpBookmark D0"] = "Str_Cap_Bookmark|10",
            ["Str_Ks_NewWindow"] = "Str_Sys_NewWindow",
            ["Str_Ks_NewTab"] = "Str_Card_NewTab",
            ["Str_Ks_ReopenTab"] = "Str_Cap_ReopenTab",
            ["Str_Term_OpenFolder"] = "Str_Card_OpenFolder",
            ["Str_Ks_CloseTab"] = "Str_Cap_CloseTab",
            ["Str_Ks_NextTab"] = "Str_Cap_NextTab",
            ["Str_Ks_NextTab CtrlShift"] = "Str_Cap_PreviousTab",
            ["Str_Ks_JumpTab"] = "Str_Cap_Tab|#",
            ["Str_Ks_Shell"] = "Str_Ks_ScopeTerminal",
            ["Str_Ks_ShellCmd"] = "CMD",
            ["Str_Ks_ShellAdmin"] = "Str_Cap_Admin|PowerShell",
            ["Str_Ks_ShellCmdAdmin"] = "Str_Cap_Admin|CMD",
            ["Str_Ks_TaskManager"] = "Str_TabTitle_Processes",
            ["Str_Ks_TaskManagerAdmin"] = "Str_Cap_Admin|Str_TabTitle_Processes",
            ["Str_Ks_Performance"] = "Str_TabTitle_Performance",
            ["Str_Ks_Storage"] = "Str_Pc_Storage",
            ["Str_Ks_StorageAdmin"] = "Str_Cap_Admin|Str_Pc_Storage",
            ["Str_Ks_EventViewer"] = "Str_TabTitle_EventViewer",
            ["Str_Ks_RegistryEditor"] = "Str_TabTitle_RegistryEditor",
            ["Str_Ks_Refresh"] = "Str_Btn_Reload",
            ["Str_Ks_ContextMenu"] = "Str_Cap_Menu",
            ["Str_Ks_MenuBar"] = "Str_Cap_MenuBar",
            ["Str_Ks_SplitPane"] = "Str_Menu_SplitPane",
            ["Str_Ks_SwitchPane"] = "Str_Card_NextPane",
            ["Str_Ks_SwitchPane Shift"] = "Str_Cap_PreviousPane",
            ["Str_Ks_ShowHidden"] = "Str_Cap_HiddenFiles",
            ["Str_Ks_DetailsPane"] = "Str_Preview_Name",
            ["Str_Ks_SplitShell"] = "Str_Cap_TerminalPane",
            ["Str_Ks_GoPaneSide"] = "Str_Cap_GoToPane",
            ["Str_Ks_MoveTabSide"] = "Str_Cap_MoveTab",
            ["Str_Ks_Sidebar"] = "Str_Cap_SidePanels",
            ["Str_Ks_TreeSide"] = "Str_Cap_MoveTree",
            ["Str_Ks_TreeHidden"] = "Str_Cap_HiddenInTree",
            ["Str_Ks_AppSize Equals"] = "Str_Cap_ZoomIn",
            ["Str_Ks_AppSize Minus"] = "Str_Cap_ZoomOut",
            ["Str_Ks_AppSize D0"] = "Str_Btn_Reset",
            ["Str_KS_RailSize Equals"] = "Str_Cap_LargerIcons",
            ["Str_KS_RailSize Minus"] = "Str_Cap_SmallerIcons",
            ["Str_KS_RailSize D0"] = "Str_Btn_Reset",
            ["Str_Ks_Theme"] = "Str_TT_Theme",
            ["Str_Ks_Language"] = "Str_TT_Language",
            ["Str_Ks_FilmGrain"] = "Str_Theme_FilmGrain",
            ["Str_Ks_Esc"] = "Str_Sys_Close",
            ["Str_Ks_Help"] = "Str_Help_Shortcuts",
            ["Str_Ks_About"] = "Str_Cap_About",
            ["Str_Ks_OpenShift"] = "Str_Btn_Open",
            ["Str_Ks_NewDocAdmin"] = "Str_Rail_NewDoc",
            ["Str_Menu_OpenAdmin"] = "Str_Card_AsAdmin",
            ["Str_Menu_ShowExplorer"] = "Str_Card_Explorer",
            ["Str_Menu_SearchHere"] = "Str_Cap_SearchHere",
            ["Str_Menu_ExcludeFolder"] = "Str_Cap_ExcludeFolder",
            ["Str_Menu_AddFavorite"] = "Str_Cap_AddBookmark",
            ["Str_Menu_ShellMenu"] = "Str_Cap_MoreOptions",
            ["Str_Ks_ExportHtml"] = "Str_Cap_Export|HTML",
            ["Str_Ks_ExportCsv"] = "Str_Cap_Export|CSV",
            ["Str_Ks_AddFilter"] = "Str_Btn_AddFilter",
            ["Str_Ks_CaseSensitive"] = "Str_Chk_CaseSensitive",
            ["Str_Ks_ExpandAll"] = "Str_Btn_ExpandAll",
            ["Str_Ks_CollapseAll"] = "Str_Btn_CollapseAll",
            ["Str_Ks_ResultsViews D1"] = "Str_TT_ViewList",
            ["Str_Ks_ResultsViews D2"] = "Str_TT_ViewIcons",
            ["Str_Ks_ResultsViews D3"] = "Str_TT_ViewDetails",
            ["Str_Ks_Density"] = "Str_Cap_Density",
            ["Str_Ks_IconSize Equals"] = "Str_Cap_LargerIcons",
            ["Str_Ks_IconSize Minus"] = "Str_Cap_SmallerIcons",
            ["Str_Ks_Sort"] = "Str_FD_Sort",
            ["Str_Ks_SortDir"] = "Str_Cap_ReverseOrder",
            ["Str_Ks_FoldersTop"] = "Str_Cap_FoldersFirst",
            ["Str_Ks_Recents"] = "Str_TT_RecentLocations",
            ["Str_Ks_SelectAll"] = "Str_Term_SelectAll",
            ["Str_Ks_CutCopyPaste X"] = "Str_Ctx_Cut",
            ["Str_Ks_CutCopyPaste C"] = "Str_Ctx_Copy",
            ["Str_Ks_CutCopyPaste V"] = "Str_Ctx_Paste",
            ["Str_Ks_UndoFiles"] = "Str_Kb_Undo",
            ["Str_Ks_RedoFiles"] = "Str_Kb_Redo",
            ["Str_Ks_Recycle"] = "Str_Nav_RecycleBin",
            ["Str_Ks_DeleteForever"] = "Str_Cap_DeleteForever",
            ["Str_Ks_Clear"] = "Str_Card_Clear",
            ["Str_Menu_CopyPath"] = "Str_Storage_CopyPath",
            ["Str_Menu_CopyName"] = "Str_Menu_RegCopyName",
            ["Str_Menu_CopyLines"] = "Str_Cap_CopyLines",
            ["Str_Ks_ExtractTo"] = "Str_Cap_ExtractToFolder",
            ["Str_Ks_TermClearLine"] = "Str_Cap_ClearLine",
            ["Str_Term_Clear"] = "Str_Card_Clear",
            ["Str_Prof_Reload"] = "Str_Cap_ReloadProfile",
            ["Str_Ks_TermTextSize Equals"] = "Str_Cap_LargerText",
            ["Str_Ks_TermTextSize Minus"] = "Str_Cap_SmallerText",
            ["Str_Ks_TermTextSize D0"] = "Str_Btn_Reset",
            ["Str_Ks_TermScroll Up"] = "Str_Scroll_Up",
            ["Str_Ks_TermScroll Down"] = "Str_Scroll_Down",
            ["Str_Ks_TermScroll PgUp"] = "Str_Scroll_PageUp",
            ["Str_Ks_TermScroll PgDn"] = "Str_Scroll_PageDown",
            ["Str_Ks_TermScrollEnds Home"] = "Str_Cap_ToTop",
            ["Str_Ks_TermScrollEnds End"] = "Str_Cap_ToBottom",
            ["Str_Ks_FindNextPrevious"] = "Str_RegEd_FindNext",
            ["Str_Ks_FindNextPrevious Shift"] = "Str_Cap_FindPrevious",
            ["Str_Ks_IndentLines"] = "Str_Ed_OptIndent",
            ["Str_Ks_BlockSelect"] = "Str_Cap_SelectBlock",
            ["Str_Menu_ProcOpenLocation"] = "Str_Card_OpenFolder",
            ["Str_Menu_ProcRunAsAdmin"] = "Str_Card_AsAdmin",
            ["Str_Ks_ProcToggle"] = "Str_TabTitle_Services",
            ["Str_Ks_OpenDetails"] = "Str_Cap_Details",
            ["Str_Ks_RegFind"] = "Str_Ed_Find",
            ["Str_Menu_RegCopyPath"] = "Str_Storage_CopyPath",
            ["Str_Ks_RegRefresh"] = "Str_Btn_Reload",
            ["Str_Ks_StorageScan"] = "Str_Storage_Scan",
            ["Str_Ks_StorageDepth"] = "Str_Storage_Depth",
            ["Str_Ks_StorageMin"] = "Str_StRpt_MinSize",
            ["Str_Ks_StorageColor"] = "Str_Pc_Colors",
            ["Str_Ks_StorageZoomIn"] = "Str_Cap_ZoomIn",
            ["Str_Ks_StorageZoomOut"] = "Str_Cap_ZoomOut",
            ["Str_Ks_StorageHome"] = "Str_Cap_ScanRoot",
            ["Str_Ks_StorageRecycle"] = "Str_Nav_RecycleBin",
            ["Str_Ks_StorageCancel"] = "Str_Storage_Stop",
        };

        // Where a language's own words are too long for a key, Str_Cap_Shorter has others, as "Str_Name=words;Str_Name=words". A soft
        // hyphen is where a word may go on in the next line. The website's generator reads it too.
        private string? KbShorter(string key)
        {
            foreach (string entry in (TryFindResource("Str_Cap_Shorter") as string ?? "").Split(';'))
                if (entry.Length > key.Length && entry[key.Length] == '=' && entry.StartsWith(key, StringComparison.Ordinal)) return entry.Substring(key.Length + 1);
            return null;
        }

        /// <summary>What a key of the map says it does, in the current language.</summary>
        private string KbName(KsBinding b, string cap)
        {
            string Words(string key) => !key.StartsWith("Str_", StringComparison.Ordinal) ? key
                : KbShorter(key) ?? TryFindResource(key) as string ?? key;
            if (!KbShort.TryGetValue(b.Label + " " + cap, out string? name) && !KbShort.TryGetValue(b.Label + " " + b.Layer, out name)
                && !KbShort.TryGetValue(b.Label, out name)) name = b.Label;
            string[] parts = name.Split('|');
            string words = KbTidy(Words(parts[0]), System.Globalization.CultureInfo.CurrentUICulture);
            return parts.Length > 1 ? words.Replace("{0}", parts[1] == "#" ? cap.TrimStart('D') : Words(parts[1])) : words;
        }

        /// <summary>The strings come from buttons, menus and headings. On a key none has a plus in front or dots behind, and all
        /// have one capital letter at the start.</summary>
        internal static string KbTidy(string words, System.Globalization.CultureInfo culture)
        {
            words = words.TrimStart('+', ' ').TrimEnd('.', '…', ' ');
            // A heading is all capitals. A letter of a script without capitals isn't one, so "SHA-256" stays in every language.
            string letters = string.Concat(System.Linq.Enumerable.Where(words, char.IsLetter));
            if (letters.Length > 4 && System.Linq.Enumerable.All(letters, char.IsUpper)) words = words.ToLower(culture);
            return words.Length == 0 ? words : words.Substring(0, 1).ToUpper(culture) + words.Substring(1);
        }

        // ── Physical layout ────────────────────────────────────────────────────────────────────
        // (id, cap text, width units). id "" = spacer. Numpad omitted - the digits mirror the
        // number row and it would double the board's width for nothing.
        private static readonly (string Id, string Cap, double W)[][] KbRows =
        [
            [("Esc","Esc",1), ("","",0.8), ("F1","F1",1),("F2","F2",1),("F3","F3",1),("F4","F4",1), ("","",0.6),
             ("F5","F5",1),("F6","F6",1),("F7","F7",1),("F8","F8",1), ("","",0.6),
             ("F9","F9",1),("F10","F10",1),("F11","F11",1),("F12","F12",1)],
            [("Grave","`",1),("D1","1",1),("D2","2",1),("D3","3",1),("D4","4",1),("D5","5",1),("D6","6",1),
             ("D7","7",1),("D8","8",1),("D9","9",1),("D0","0",1),("Minus","-",1),("Equals","=",1),("Back","⌫",2),
             ("","",0.6), ("Ins","Ins",1),("Home","Home",1),("PgUp","PgUp",1)],
            [("Tab","Tab",1.5),("Q","Q",1),("W","W",1),("E","E",1),("R","R",1),("T","T",1),("Y","Y",1),("U","U",1),
             ("I","I",1),("O","O",1),("P","P",1),("LBr","[",1),("RBr","]",1),("Bslash","\\",1.5),
             ("","",0.6), ("Del","Del",1),("End","End",1),("PgDn","PgDn",1)],
            [("Caps","Caps",1.8),("A","A",1),("S","S",1),("D","D",1),("F","F",1),("G","G",1),("H","H",1),("J","J",1),
             ("K","K",1),("L","L",1),("Semi",";",1),("Quote","'",1),("Enter","Enter",2.2)],
            [("Shift","Shift",2.3),("Z","Z",1),("X","X",1),("C","C",1),("V","V",1),("B","B",1),("N","N",1),("M","M",1),
             ("Comma",",",1),("Period",".",1),("Slash","/",1),("RShift","Shift",2.7),
             ("","",1.6), ("Up","↑",1)],
            [("Ctrl","Ctrl",1.5),("Win","Win",1.2),("Alt","Alt",1.5),("Space","",6.8),("RAlt","Alt",1.5),("Menu","☰",1),("RCtrl","Ctrl",1.5),
             ("","",0.6), ("Left","←",1),("Down","↓",1),("Right","→",1)],
        ];

        private static readonly (KbLayer Layer, string Caption)[] KbLayerButtons =
        [
            (KbLayer.Base, "BASE"), (KbLayer.Ctrl, "CTRL"), (KbLayer.CtrlShift, "CTRL+SHIFT"),
            (KbLayer.Shift, "SHIFT"), (KbLayer.Alt, "ALT"), (KbLayer.AltShift, "ALT+SHIFT"),
            (KbLayer.CtrlAlt, "CTRL+ALT"), (KbLayer.CtrlAltShift, "CTRL+ALT+SHIFT"),
        ];

        // Modifier keycaps that light up per layer - they define the layer rather than carry a
        // binding of their own.
        private static readonly Dictionary<KbLayer, string[]> KbLayerMods = new()
        {
            [KbLayer.Base] = [], [KbLayer.Ctrl] = ["Ctrl", "RCtrl"],
            [KbLayer.CtrlShift] = ["Ctrl", "RCtrl", "Shift", "RShift"],
            [KbLayer.Shift] = ["Shift", "RShift"], [KbLayer.Alt] = ["Alt", "RAlt"],
            [KbLayer.AltShift] = ["Alt", "RAlt", "Shift", "RShift"],
            [KbLayer.CtrlAlt] = ["Ctrl", "RCtrl", "Alt", "RAlt"],
            [KbLayer.CtrlAltShift] = ["Ctrl", "RCtrl", "Alt", "RAlt", "Shift", "RShift"],
        };

        // ── View toggle (LIST / KEYBOARD) ──────────────────────────────────────────────────────

        private void KsViewList_Click(object sender, RoutedEventArgs e)     => ApplyShortcutView(keyboard: false, persist: true);
        private void KsViewKeyboard_Click(object sender, RoutedEventArgs e) => ApplyShortcutView(keyboard: true,  persist: true);

        /// <summary>
        /// Shows the list or the keyboard inside the shortcuts card. Called on every open with
        /// the remembered choice, and by the two toggle captions.
        /// </summary>
        private void ApplyShortcutView(bool keyboard, bool persist = false) => ShowShortcutView(keyboard, persist, KbLayer.Base);

        private void ShowShortcutView(bool keyboard, bool persist, KbLayer layer)
        {
            if (!_ksFollows)
            {
                // Keys and strokes keep the colors of the theme they were made in.
                _ksFollows = true;
                Services.ThemeManager.ThemeChanged += () =>
                {
                    if (ShortcutsOverlay.Visibility == Visibility.Visible)
                        ShowShortcutView(ShortcutKeyboardHost.Visibility == Visibility.Visible, persist: false, _kbLayer);
                };
            }
            // Re-read the active tab's scope on every open, BEFORE anything paints. The board is
            // built once and then only repainted, so a scope captured at build time would still
            // be showing the tab you happened to be on the first time the card was opened.
            _kbScope = KsActiveScope;                   // ShortcutsOverlay.cs

            bool cut = Controls.PaperKey.Cut(this);
            if (!keyboard) BuildShortcutsList();        // ShortcutsOverlay.cs - no-op while the theme and the language stay
            else if (!_kbBuilt || !_kbLook.SequenceEqual(KsLook())) BuildKeyboardView();

            ShortcutListHost.Visibility     = keyboard ? Visibility.Collapsed : Visibility.Visible;
            ShortcutKeyboardHost.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;

            // This is a preferred maximum, never a rendered fixed width. MainWindow.xaml stretches
            // the card inside a 32px window inset, so a narrow app makes the board scale down rather
            // than positioning part of the card outside the window.
            // Keys cut from paper are larger, so that what they do can be read on them.
            ShortcutCard.MaxWidth = keyboard ? cut ? 1240 : 1000 : cut ? 860 : 780;
            ShowViewSwitch(keyboard, cut);

            KsViewListBtn.SetResourceReference(ForegroundProperty,     keyboard ? "UnpickedWordBrush" : "PickedWordBrush");
            KsViewKeyboardBtn.SetResourceReference(ForegroundProperty, keyboard ? "PickedWordBrush" : "UnpickedWordBrush");
            KsViewListBtn.Tag = keyboard ? null : "on";
            KsViewKeyboardBtn.Tag = keyboard ? "on" : null;

            if (keyboard)
            {
                // Re-point the scope caption before the layer paints, so the board never shows
                // one scope's keys under another scope's name.
                _kbScopeName?.SetResourceReference(TextBlock.TextProperty, KsScopeLabelKey(_kbScope));
                _kbHeld = KbModifiers();
                SetKbLayer(layer);
            }
            if (persist) Services.ThemeManager.SetSetting(KsViewSetting, keyboard ? "keyboard" : "list");
        }

        private bool _ksFollows;
        private Controls.SlideSwitch? _ksSwitch;
        private RadioButton? _ksListChoice, _ksKeyboardChoice;

        /// <summary>List or keyboard is one sliding switch where the theme cuts its pieces from paper, as in every app. It stands
        /// where 98SE and a contrast theme have the two words.</summary>
        private void ShowViewSwitch(bool keyboard, bool cut)
        {
            if (KsViewListBtn.Parent is not Panel words) return;
            if (_ksSwitch is null)
            {
                if (!cut) return;
                RadioButton Choice(string label, bool forKeyboard)
                {
                    var choice = new RadioButton { GroupName = "ShortcutView" };
                    choice.SetResourceReference(ContentControl.ContentProperty, label);
                    choice.Click += (_, _2) => ApplyShortcutView(forKeyboard, persist: true);
                    return choice;
                }
                _ksListChoice = Choice("Str_Ks_ViewList", false);
                _ksKeyboardChoice = Choice("Str_Ks_ViewKeyboard", true);
                _ksSwitch = new Controls.SlideSwitch { Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _ksListChoice, _ksKeyboardChoice } } };
                ((Panel)words.Parent).Children.Add(_ksSwitch);
                Grid.SetColumn(_ksSwitch, Grid.GetColumn(words));
                _ksSwitch.Margin = words.Margin;
            }
            (keyboard ? _ksKeyboardChoice : _ksListChoice)!.IsChecked = true;
            _ksSwitch.Visibility = cut ? Visibility.Visible : Visibility.Collapsed;
            words.Visibility = cut ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ShortcutCardContent_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (sender is not FrameworkElement content) return;
            double radius = TryFindResource("PanelCornerRadius") is CornerRadius corner ? Math.Max(0, corner.TopLeft - 1) : 0;
            content.Clip = new System.Windows.Media.RectangleGeometry(
                new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), radius, radius);
        }

        private void ApplyPersistedShortcutView() =>
            ApplyShortcutView(Services.ThemeManager.GetSetting(KsViewSetting) == "keyboard");

        // ── Board construction (once, lazily) ──────────────────────────────────────────────────

        private void BuildKeyboardView()
        {
            _kbBuilt = true;
            _kbLook = KsLook();
            _kbCut = Controls.PaperKey.Cut(this);
            _kbHoverAct = null; _kbHoverId = null; _kbFocusId = null;
            var host = ShortcutKeyboardHost;
            host.Children.Clear();
            _kbKeys.Clear();
            _kbLayerBtns.Clear();

            // Layer captions row.
            var layerRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            foreach (var (layer, caption) in KbLayerButtons)
            {
                var b = new Button
                {
                    Content = caption,
                    FontSize = 11,
                    Padding = new Thickness(10, 4, 10, 4),
                    Margin = new Thickness(0, 0, 8, 0),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    FocusVisualStyle = null,
                    Template = LayerButtonTemplate(),   // no stock WPF hover chrome
                };
                b.SetResourceReference(BackgroundProperty, "PaneBrush");
                b.SetResourceReference(ForegroundProperty, "UnpickedWordBrush");
                b.SetResourceReference(BorderBrushProperty, "CardBorderBrush");
                var l = layer;
                b.Click += (_, _2) => SetKbLayer(l);
                _kbLayerBtns[layer] = b;
                layerRow.Children.Add(b);
            }
            var hint = new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            hint.SetResourceReference(TextBlock.TextProperty, "Str_Ks_HoldHint");
            hint.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            layerRow.Children.Add(hint);
            host.Children.Add(layerRow);

            // Scope caption, on its own row under the layer buttons rather than squeezed in
            // beside them - that row is already five buttons and a sentence wide, and a
            // translated applet name on the end of it clips before it wraps.
            //
            // The board can only draw ONE meaning per keycap, so it has to say out loud which
            // one it is drawing. Without this line a user on a Processes tab would read
            // Ctrl+Shift+A as "Run as administrator" and have no way to tell that the same cap
            // says something else on a folder tab. Two TextBlocks rather than one formatted
            // string, so both halves stay on SetResourceReference and follow a language switch
            // live the way every other label on this card does.
            var scopeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            var scopeLead = new TextBlock { FontSize = 11 };
            scopeLead.SetResourceReference(TextBlock.TextProperty, "Str_Ks_ScopeShown");
            scopeLead.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            scopeRow.Children.Add(scopeLead);

            _kbScopeName = new TextBlock
            {
                FontSize = 11,
                Margin = new Thickness(6, 0, 0, 0),
            };
            _kbScopeName.SetResourceReference(TextBlock.TextProperty, KsScopeLabelKey(_kbScope));
            _kbScopeName.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
            scopeRow.Children.Add(_kbScopeName);
            host.Children.Add(scopeRow);

            // The board itself. A DownOnly Viewbox keeps it fitting a small window without
            // introducing a scrollbar across a picture of a keyboard.
            if (_kbCut)
            {
                // Which color stands for what. The plain keys leave that to the list.
                var groups = Controls.PaperKey.Groups(this, KsCatOrder.Select(cat => (KsText(KsCatLabelKey(cat)), "KsCat" + cat)));
                groups.Margin = new Thickness(0, 0, 0, 8);
                host.Children.Add(groups);
            }

            double U = _kbCut ? Controls.PaperKey.Unit : 46;   // one key unit including its 4px gap
            var board = new StackPanel();
            // A keyboard's layout is physical, not reading order, so it stays left to right.
            board.FlowDirection = FlowDirection.LeftToRight;
            foreach (var row in KbRows)
            {
                var r = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
                foreach (var (id, cap, w) in row)
                {
                    if (id.Length == 0) { r.Children.Add(new Border { Width = U * w }); continue; }
                    if (_kbCut)
                    {
                        // The place of a key. It has the focus and the name, and SetKbLayer puts the key itself in it, another
                        // one for each layer, so the focus stays where it is while Ctrl, Shift or Alt is held.
                        var place = new KeyCap { Printed = cap, Units = w, Place = _kbKeys.Count + 1, Margin = new Thickness(0, 0, Controls.PaperKey.Gap, 0) };
                        Listen(place, id, null, null);
                        _kbKeys[id] = (place, null, null);
                        r.Children.Add(place);
                        continue;
                    }

                    var capText = new TextBlock
                    {
                        Text = cap,
                        // symbols come from font fallback
                        FontSize = 11,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(0, 5, 0, 0),
                    };
                    capText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

                    var act = new TextBlock
                    {
                        FontSize = 8.5,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Visibility = Visibility.Collapsed,
                        RenderTransform = new TranslateTransform(),
                    };
                    var actHost = new Border   // clips the caption so it can marquee on hover
                    {
                        ClipToBounds = true,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(2, 0, 2, 5),
                        Child = act,
                    };
                    var bar = new Rectangle
                    {
                        Height = 3, VerticalAlignment = VerticalAlignment.Bottom,
                        RadiusX = KillerShell.Services.ThemeManager.Radius("SmallCornerRadius", 1.5),
                        RadiusY = KillerShell.Services.ThemeManager.Radius("SmallCornerRadius", 1.5),
                        Margin = new Thickness(3, 0, 3, 0),
                        Visibility = Visibility.Collapsed,
                    };

                    var inner = new Grid();
                    inner.Children.Add(capText);
                    inner.Children.Add(actHost);
                    inner.Children.Add(bar);

                    var key = new KeyCap
                    {
                        Width = U * w - 4, Height = 44,
                        CornerRadius = new CornerRadius(KillerShell.Services.ThemeManager.Radius("ControlCornerRadius", 4)),
                        BorderThickness = new Thickness(1),
                        Margin = new Thickness(0, 0, 4, 0),
                        Child = inner,
                    };
                    // KeyCapBrush, not PaneBrush directly: the cap tracks PaneBrush on every theme
                    // that does not declare it, but 98SE paints its caps white so the map does not
                    // read as a slab of button-face gray. Same key in KillerScan and Killendar.
                    key.SetResourceReference(Border.BackgroundProperty, "KeyCapBrush");
                    key.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");

                    // Hover lifts the cap a few pixels, like the cards on killertools.net.
                    var lift = new TranslateTransform();
                    key.RenderTransform = lift;
                    Listen(key, id, act, lift);
                    _kbKeys[id] = (key, act, bar);
                    r.Children.Add(key);
                }
                board.Children.Add(r);
            }
            host.Children.Add(new Viewbox
            {
                Child = board,
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Center,
            });

            _kbDetail = new TextBlock
            {
                Text = " ",
                FontSize = 12.5,
                Margin = new Thickness(2, 10, 0, 0),
                Height = 18,
            };
            _kbDetail.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
            host.Children.Add(_kbDetail);
        }

        /// <summary>The line below the board follows the pointer and the focus. A plain key also rises and moves its caption here. One
        /// cut from paper rises by itself.</summary>
        private void Listen(KeyCap key, string keyId, TextBlock? act, TranslateTransform? lift)
        {
            key.MouseEnter += (_, _2) =>
            {
                _kbHoverAct = act; _kbHoverId = keyId;
                KbShowDetail(keyId);
                if (act is null || !_kbLit.ContainsKey(keyId)) return;   // only bound keys lift; the rest stay put
                if (Services.Motion.Slides) lift?.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-3, Controls.Anim.Length(Controls.Anim.LiftMs)));
                KbMarqueeStart(act);
            };
            key.MouseLeave += (_, _2) =>
            {
                _kbHoverAct = null; _kbHoverId = null;
                KbShowDetail(_kbFocusId);
                lift?.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, Controls.Anim.Length(Controls.Anim.LowerMs)));
                if (act is not null) KbMarqueeStop(act);
            };
            // SetKbLayer says which keys take the focus. One that has it keeps it when the layer changes, or
            // the focus would leave the board.
            key.FocusVisualStyle = KillerFamily.Accessibility.AccessibleControls.FocusStyleFor(key);
            key.GotKeyboardFocus += (_, _2) => { _kbFocusId = keyId; KbShowDetail(keyId); };
            key.LostKeyboardFocus += (_, _2) =>
            {
                if (_kbFocusId == keyId) _kbFocusId = null;
                key.Focusable = _kbLit.ContainsKey(keyId);
                KbShowDetail(_kbHoverId);
            };
        }

        // The smallest words on a key, in the size the board has before a small window shrinks it.
        private const double KbSmallestWords = 9;

        // A word that is too long for its key goes on in the next line, at one of the soft hyphens in it.
        private static IEnumerable<string> KbLines(string name)
        {
            string[] parts = name.Split('\u00AD');
            yield return string.Concat(parts);
            for (int i = 1; i < parts.Length; i++)
                yield return string.Concat(parts.Take(i)) + "-\n" + string.Concat(parts.Skip(i));
        }

        /// <summary>The key that belongs in this place now. A name too long to read on it leaves the stroke in its group's color,
        /// and the line below the board says it in full. A test looks for such a key in every language.</summary>
        private Controls.PaperKey CutKey(KeyCap place, string id, KsBinding? b, bool held)
        {
            Controls.PaperKey Make(string? words) =>
                Controls.PaperKey.Key(this, place.Printed, place.Units, place.Place, words, b is { } one ? "KsCat" + one.Cat : null, held);
            var key = b is { } does ? KbLines(KbName(does, id)).Select(Make).FirstOrDefault(one => one.WordSize >= KbSmallestWords) ?? Make(" ") : Make(null);
            key.Margin = new Thickness(0);
            return key;
        }

        /// <summary>A layer button's face: a quiet cut piece, in the selection's color while its layer shows (Tag "on"). 98SE and
        /// a contrast theme show the button's own Background and BorderBrush.</summary>
        private static ControlTemplate LayerButtonTemplate()
        {
            const string face = "Face";
            var b = new FrameworkElementFactory(typeof(Controls.CutFace), face);
            b.SetValue(Controls.CutFace.NoLineProperty, true);
            b.SetResourceReference(Controls.CutFace.CutFillProperty, "QuietFaceBrush");
            b.SetBinding(Border.BackgroundProperty,      new Binding("Background")      { RelativeSource = RelativeSource.TemplatedParent });
            b.SetBinding(Border.BorderBrushProperty,     new Binding("BorderBrush")     { RelativeSource = RelativeSource.TemplatedParent });
            b.SetBinding(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = RelativeSource.TemplatedParent });
            b.SetBinding(Border.PaddingProperty,         new Binding("Padding")         { RelativeSource = RelativeSource.TemplatedParent });
            b.SetValue(Border.CornerRadiusProperty,
                new CornerRadius(KillerShell.Services.ThemeManager.Radius("SmallCornerRadius", 3)));

            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            b.AppendChild(cp);

            var template = new ControlTemplate(typeof(Button)) { VisualTree = b };
            When(IsMouseOverProperty, true, "QuietHoverFaceBrush", true);
            When(TagProperty, "on", "SelectionBg", true);
            When(ButtonBase.IsPressedProperty, true, null, false);
            return template;

            void When(DependencyProperty property, object value, string? fill, bool lifted)
            {
                var trigger = new Trigger { Property = property, Value = value };
                if (fill is not null) trigger.Setters.Add(new Setter(Controls.CutFace.CutFillProperty, new DynamicResourceExtension(fill), face));
                trigger.Setters.Add(new Setter(Controls.CutFace.LiftedProperty, lifted, face));
                template.Triggers.Add(trigger);
            }
        }

        /// <summary>A key of the board. A plain Border never reaches a screen reader.</summary>
        private sealed class KeyCap : Border
        {
            /// <summary>For a key cut from paper: what is printed on it, its width, its number on the board, and what it shows now.</summary>
            internal string Printed = "", Shows = "?";
            internal double Units;
            internal int Place;

            protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);

            // The key cut from paper in it would be read a second time.
            private sealed class Peer(KeyCap key) : System.Windows.Automation.Peers.FrameworkElementAutomationPeer(key)
            {
                protected override List<System.Windows.Automation.Peers.AutomationPeer>? GetChildrenCore() =>
                    ((KeyCap)Owner).Child is Controls.PaperKey ? null : base.GetChildrenCore();
            }
        }

        /// <summary>What a screen reader calls a lit key: its shortcut, then what that does.</summary>
        private string KbSpoken(string id, KsBinding b)
        {
            string keys = b.Keys;
            if (keys.Length == 0)   // on the list it is part of another shortcut's row
            {
                keys = b.Layer == KbLayer.Base ? id : Array.Find(KbLayerButtons, button => button.Layer == b.Layer).Caption + "+" + id;
            }
            return keys + "   " + (TryFindResource(b.Label) as string ?? b.Label);
        }

        private void KbShowDetail(string? id)
        {
            if (_kbDetail is null) return;
            if (id is not null && _kbLit.TryGetValue(id, out var b))
            {
                string section = TryFindResource(KsCatLabelKey(b.Cat)) as string ?? b.Cat;
                string label   = TryFindResource(b.Label) as string ?? b.Label;

                // A scoped binding names its applet here as well as in the caption above the
                // board. The caption says what the board as a whole is showing; this says which
                // of the keys under the pointer is the one that only exists on that tab, which
                // is the thing a flat table could never express.
                if (b.Scope != KsScope.Global)
                {
                    string scope = TryFindResource(KsScopeLabelKey(b.Scope)) as string ?? b.Scope.ToString();
                    _kbDetail.Text = scope + " :: " + section + " :: " + label;
                }
                else _kbDetail.Text = section + " :: " + label;
            }
            else _kbDetail.Text = " ";
        }

        // ── Caption marquee (hover a lit key whose caption is cut off) ─────────────────────────

        /// <summary>Scrolls a truncated caption back and forth inside its clipped host while the
        /// key is hovered. No-op when the full text already fits.</summary>
        private static void KbMarqueeStart(TextBlock act)
        {
            if (act.Visibility != Visibility.Visible || act.Parent is not Border host) return;

            // Measure with a probe TextBlock, NOT FormattedText: the probe inherits the same text
            // formatting mode as the live control, so its width matches what actually renders.
            // FormattedText measures Ideal-mode metrics and under-reports by a couple of pixels,
            // which leaves barely-trimmed captions never scrolling.
            var probe = new TextBlock
            {
                Text = act.Text, FontFamily = act.FontFamily, FontSize = act.FontSize,
                FontStyle = act.FontStyle, FontWeight = act.FontWeight, FontStretch = act.FontStretch,
            };
            TextOptions.SetTextFormattingMode(probe, TextOptions.GetTextFormattingMode(act));
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double over = probe.DesiredSize.Width - host.ActualWidth;
            // With motion off it stays put, and a tooltip has the whole of it.
            host.ToolTip = over > 0.5 && !Controls.Anim.Enabled ? act.Text : null;
            if (over <= 0.5 || !Controls.Anim.Enabled) return;

            // Reparent the caption into a Canvas for the ride. A Canvas measures children with
            // INFINITE space, so the TextBlock escapes WPF's layout clip and renders the whole
            // caption; the host border clips the viewport. Arranged directly in the too-small
            // host, the TextBlock is clipped to its slot BEFORE the transform runs, so the
            // animation would just slide a pre-cut snapshot.
            double h = act.ActualHeight;
            act.TextTrimming = TextTrimming.None;
            host.Child = null;
            var cv = new Canvas { Height = h };
            cv.Children.Add(act);
            Canvas.SetLeft(act, 0);
            Canvas.SetTop(act, 0);
            host.Child = cv;

            var tt = (TranslateTransform)act.RenderTransform;
            tt.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(0, -over, TimeSpan.FromMilliseconds(Math.Max(600, over * 40)))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(350) });
        }

        private static void KbMarqueeStop(TextBlock act)
        {
            var tt = (TranslateTransform)act.RenderTransform;
            tt.BeginAnimation(TranslateTransform.XProperty, null);
            tt.X = 0;
            act.TextTrimming = TextTrimming.CharacterEllipsis;
            if (act.Parent is Canvas cv && cv.Parent is Border host)
            {
                cv.Children.Clear();
                host.Child = act;   // back to the plain centered, ellipsized layout
            }
        }

        // ── Layer painting ─────────────────────────────────────────────────────────────────────

        private void SetKbLayer(KbLayer layer)
        {
            _kbLayer = layer;
            if (!_kbBuilt) return;

            // Resolve the layer against the ACTIVE SCOPE and keep the result: the hover handlers
            // and the detail line read the same dictionary, so a cap cannot lift as bound and
            // then read out as nothing.
            _kbLit = KbLit(layer);
            foreach (var kv in _kbKeys)   // no KeyValuePair deconstruction on net48
            {
                var (Cap, Act, Bar) = kv.Value;
                bool lit = _kbLit.TryGetValue(kv.Key, out var b);
                if (Act is null || Bar is null)
                {
                    bool held = Array.IndexOf(KbLayerMods[layer], kv.Key) >= 0;
                    string shows = lit ? KbSpoken(kv.Key, b) : held ? "held" : "";
                    if (Cap.Shows != shows) Cap.Child = CutKey(Cap, kv.Key, lit ? b : null, held);
                    Cap.Shows = shows;
                    Cap.Focusable = lit || kv.Key == _kbFocusId;
                    if (lit) System.Windows.Automation.AutomationProperties.SetName(Cap, shows);
                    else Cap.ClearValue(System.Windows.Automation.AutomationProperties.NameProperty);
                    continue;
                }
                if (lit)
                {
                    Cap.SetResourceReference(Border.BorderBrushProperty, "KsCat" + b.Cat);
                    Bar.SetResourceReference(Shape.FillProperty, "KsCat" + b.Cat);
                    Bar.Visibility = Visibility.Visible;
                    Act.SetResourceReference(TextBlock.TextProperty, b.Label);
                    Act.SetResourceReference(TextBlock.ForegroundProperty, "KsCat" + b.Cat);
                    Act.Visibility = Visibility.Visible;
                    Cap.Focusable = true;
                    System.Windows.Automation.AutomationProperties.SetName(Cap, KbSpoken(kv.Key, b));
                }
                else
                {
                    Cap.Focusable = kv.Key == _kbFocusId;
                    Cap.ClearValue(System.Windows.Automation.AutomationProperties.NameProperty);
                    Cap.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
                    Bar.Visibility = Visibility.Collapsed;
                    Act.Visibility = Visibility.Collapsed;
                }
            }

            // Modifier caps that define the layer take the accent; the layer captions follow.
            string[] allMods = ["Ctrl", "RCtrl", "Shift", "RShift", "Alt", "RAlt"];
            foreach (var m in allMods)
                if (!_kbCut && _kbKeys.TryGetValue(m, out var vis))
                    vis.Cap.SetResourceReference(Border.BorderBrushProperty,
                        Array.IndexOf(KbLayerMods[layer], m) >= 0 ? "PrimaryBrush" : "CardBorderBrush");

            foreach (var kv in _kbLayerBtns)   // no KeyValuePair deconstruction on net48
            {
                kv.Value.SetResourceReference(ForegroundProperty,  kv.Key == layer ? "PickedWordBrush" : "UnpickedWordBrush");
                kv.Value.SetResourceReference(BorderBrushProperty, kv.Key == layer ? "PrimaryBrush" : "CardBorderBrush");
                kv.Value.Tag = kv.Key == layer ? "on" : null;
            }

            // Layer changed while a key is hovered (holding Ctrl / Shift / Alt): restart that
            // key's marquee for its NEW caption - MouseEnter alone never re-fires. Deferred one
            // layout pass so the caption text and size are current before measuring.
            if (_kbHoverAct is not null && _kbHoverId is not null)
            {
                KbMarqueeStop(_kbHoverAct);
                KbShowDetail(_kbHoverId);
                var act = _kbHoverAct;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (ReferenceEquals(act, _kbHoverAct)) KbMarqueeStart(act);
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            else KbShowDetail(_kbHoverId ?? _kbFocusId);
        }

        /// <summary>
        /// Maps the live modifier state to a layer while the keyboard view is showing - called
        /// from the window's key handlers, so holding Ctrl / Shift / Alt previews that layer.
        /// </summary>
        private void KbSyncLayerFromModifiers()
        {
            if (!_kbBuilt || ShortcutKeyboardHost.Visibility != Visibility.Visible) return;

            // Only a modifier changes the layer, so one picked with its button stays while Tab goes through its keys.
            var m = KbModifiers();
            if (m == _kbHeld) return;
            // Shift+Tab goes back through the keys on show.
            if (m == ModifierKeys.Shift && _kbHeld == ModifierKeys.None && (_kbFocusId is not null || ShortcutKeyboardHost.IsKeyboardFocusWithin)) return;
            _kbHeld = m;
            var layer = m.HasFlag(ModifierKeys.Control) && m.HasFlag(ModifierKeys.Alt)
                          ? (m.HasFlag(ModifierKeys.Shift) ? KbLayer.CtrlAltShift : KbLayer.CtrlAlt)
                      : m.HasFlag(ModifierKeys.Control) && m.HasFlag(ModifierKeys.Shift) ? KbLayer.CtrlShift
                      : m.HasFlag(ModifierKeys.Control) ? KbLayer.Ctrl
                      : m.HasFlag(ModifierKeys.Alt) && m.HasFlag(ModifierKeys.Shift) ? KbLayer.AltShift
                      : m.HasFlag(ModifierKeys.Alt) ? KbLayer.Alt
                      : m.HasFlag(ModifierKeys.Shift) ? KbLayer.Shift
                      : KbLayer.Base;
            if (layer != _kbLayer) SetKbLayer(layer);
        }
    }
}
