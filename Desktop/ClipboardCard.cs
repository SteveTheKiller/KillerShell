using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KillerFamily.Controls;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>What the card does outside of itself. Tests put their own here.</summary>
    /// <param name="IsOutOfReach">Whether Windows keeps keys from a window, as it does from an administrator's.</param>
    /// <param name="Put">Puts an entry on the clipboard.</param>
    /// <param name="PasteInto">Presses Ctrl+V in a window once it is in front again.</param>
    /// <param name="IsThere">Whether there is a file, a folder, a drive or a share. One in the network can take many seconds to answer.</param>
    internal sealed record ClipWays(Func<IntPtr, bool> IsOutOfReach, Func<IntPtr, IReadOnlyList<(string Format, byte[] Data)>, bool> Put, Func<IntPtr, Task<bool>> PasteInto,
        Action OpenSettings, Func<DateTime> Now, Func<string, bool> IsThere)
    {
        internal static ClipWays Windows { get; } = new(ClipPaste.IsOutOfReach, WindowsClipboard.Put, ClipPaste.Into, () => BarMenu.OpenPcSettings("clipboard"), () => DateTime.Now,
            path => File.Exists(path) || Directory.Exists(path));
    }

    /// <summary>
    /// The clipboard history as a card in the middle of the screen, opened from the KillerShell menu or with its shortcut.
    /// Typing searches, the arrows choose, and Enter pastes into the window that was in front.
    /// </summary>
    internal sealed class ClipboardCard : SearchPopup
    {
        /// <summary>"1" once the card has said that the history is on.</summary>
        internal const string SeenSetting = "ClipboardSeen";

        private const double Wide = 560, High = 620, LowestList = 100;
        private const int TypingPause = 120;

        private readonly ClipboardHistory _history;
        private readonly ClipSettings _settings;
        private readonly Func<string, string?> _saved;
        private readonly Action<string, string> _save;
        private readonly ClipWays _ways;
        private readonly TextBlock _caption = new();
        private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal };
        private readonly StackPanel _notes = new();   // each note brings its own margin, so none leaves no gap
        private readonly TextBlock _empty = new() { FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16), VerticalAlignment = VerticalAlignment.Center };
        private readonly DispatcherTimer _seek = new() { Interval = TimeSpan.FromMilliseconds(TypingPause) };
        private DesktopNative.Rect _screen;
        private IntPtr _target;
        private bool _outOfReach, _pinsOnly, _pasting, _first;
        private FrameworkElement? _said;   // what went wrong last, until the next key
        private int _asked;
        private HashSet<string> _further = [];
        private volatile int _opened;      // counts up when it opens and closes, and stops a look at the files that nobody waits for
        private HashSet<string> _gone = new(StringComparer.OrdinalIgnoreCase);   // files that aren't there any more, as far as is known

        internal ClipboardCard(ClipboardHistory history, ClipSettings settings, Func<string, string?> saved, Action<string, string> save, ClipWays? ways = null) : base("Clipboard")
        {
            _history = history;
            _settings = settings;
            _saved = saved;
            _save = save;
            _ways = ways ?? ClipWays.Windows;

            Box.TextChanged += (_, _) => Search();
            List.SetResourceReference(StyleProperty, "ClipList");
            List.PreviewMouseLeftButtonDown += (_, e) => e.Handled = RowUnder(e.OriginalSource) != null;   // the box keeps the keyboard
            List.PreviewMouseLeftButtonUp += (_, e) => { if (RowUnder(e.OriginalSource) is ClipRow { Entry: { } entry }) _ = Paste(entry, plain: false); };
            List.PreviewMouseRightButtonUp += (_, e) =>
            {
                if (RowUnder(e.OriginalSource) is not ClipRow { Entry: { } entry }) return;
                CardBuilder.Open(CardOf(entry), List, keyboard: false, default);
                e.Handled = true;
            };

            _caption.SetResourceReference(StyleProperty, "LauncherCaption");
            _empty.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
            _empty.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            AutomationProperties.SetAutomationId(_empty, "ClipboardEmpty");
            var title = new DockPanel { Margin = new Thickness(Gap, Gap, Gap, 0) };
            DockPanel.SetDock(_buttons, Dock.Right);
            title.Children.Add(_buttons);
            var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Center, ContentTemplate = (DataTemplate)Resources["LauncherTitle"], Content = BarMenu.Artwork() });
            name.Children.Add(_caption);
            title.Children.Add(name);
            var rows = new Grid { Margin = new Thickness(4), MinHeight = LowestList };
            rows.Children.Add(List);
            rows.Children.Add(_empty);
            var pane = Pane(rows);
            pane.Margin = new Thickness(Gap);
            var body = new DockPanel();
            foreach (UIElement part in new UIElement[] { title, SearchBar, _notes })
            {
                DockPanel.SetDock(part, Dock.Top);
                body.Children.Add(part);
            }
            body.Children.Add(pane);
            KeyboardNavigation.SetTabIndex(_buttons, 1);
            KeyboardNavigation.SetTabNavigation(_buttons, KeyboardNavigationMode.Local);
            KeyboardNavigation.SetDirectionalNavigation(_buttons, KeyboardNavigationMode.Contained);

            _seek.Tick += (_, _) => LookFurther();
            _history.Changed += () => Dispatcher.BeginInvoke(new Action(() => { if (_open) ShowRows(); }));
            Build(body);
        }

        private bool _open;   // filled, and not put away since

        /// <summary>Opens it on a screen, or puts it away.</summary>
        /// <param name="before">The window to paste into, when it isn't the one in front.</param>
        internal void Toggle(DesktopNative.Rect screen, IntPtr before = default)
        {
            if (IsUp) { Dismiss(giveBack: true); return; }
            Bring(screen, before);
            Fill(screen, Before);
            Appear(AroundRows(), screen, BarEdge.Bottom);
            ChooseFirst();
        }

        /// <summary>Fills it for a screen, with everything typed and chosen the last time forgotten.</summary>
        internal void Fill(DesktopNative.Rect screen, IntPtr target)
        {
            (_screen, _target, _open, _pinsOnly) = (screen, target, true, false);
            _outOfReach = _ways.IsOutOfReach(target);
            _first = _saved(SeenSetting) != "1";
            _caption.Text = Text("Str_Clip_Title");
            AutomationProperties.SetName(this, _caption.Text);
            string search = Text("Str_Clip_Search");
            InputContentHost.SetHint(Box, search);
            AutomationProperties.SetName(Box, search);
            _buttons.Children.Clear();
            _buttons.Children.Add(TopButton("ClipboardPins", 0xE718, "Str_Launcher_Pinned", ShowPins));
            _buttons.Children.Add(TopButton("ClipboardClear", 0xE75C, "Str_Clip_Clear", _ => _history.Clear(pins: false)));
            _buttons.Children.Add(TopButton("ClipboardSettings", 0xE713, "Str_Sys_Settings", _ => { Dismiss(giveBack: false); _ways.OpenSettings(); }));

            _said = null;
            _notes.Children.Clear();
            if (_first) Note(0xE946, string.Format(CultureInfo.CurrentCulture, Text("Str_Clip_First"), Text(KeyOf(_settings.Keep))));
            if (_outOfReach) Note(0xE7EF, Text("Str_Clip_Admin"));
            List.ItemsSource = null;
            if (Box.Text.Length > 0) Box.Text = "";   // which shows the rows
            else Search();
            LookForFiles();
        }

        /// <summary>The words for a time to keep things.</summary>
        internal static string KeyOf(ClipKeep keep) => "Str_Clip_Keep" + keep;

        /// <summary>The place in the middle of the screen that just holds the rows, up to three fifths of its height.</summary>
        internal DesktopNative.Rect AroundRows()
        {
            int Pixels(double units) => (int)Math.Round(units * Scale);
            int wide = Math.Min(Pixels(Wide), _screen.Width - 2 * Pixels(Gap)), most = Math.Min(Pixels(High), _screen.Height * 3 / 5);
            List.MaxHeight = most / Scale;   // or it would lay out every row to be measured
            int high = Math.Min(most, HeightAt(wide));
            List.ClearValue(MaxHeightProperty);
            int left = _screen.Left + (_screen.Width - wide) / 2, top = _screen.Top + (_screen.Height - high) / 2;
            return new DesktopNative.Rect { Left = left, Top = top, Right = left + wide, Bottom = top + high };
        }

        internal void ChooseFirst() => Select(0);

        protected override void Emptied()
        {
            _open = false;
            _seek.Stop();
            _asked++;   // an answer still on its way is for something else now
            _opened++;
            Seen();
        }

        /// <summary>The line that says it is on has been read, and doesn't come again.</summary>
        internal void Seen()
        {
            if (!_first) return;
            _first = false;
            _save(SeenSetting, "1");
        }

        // ── The list ────────────────────────────────────────────────────────────────────────────

        private void Search()
        {
            _seek.Stop();
            _asked++;
            _further = [];
            List.SelectedItem = null;
            ShowRows();
            if (ClipList.LookFurther(_history.Entries, Box.Text).Count > 0) _seek.Start();
        }

        /// <summary>Shows the rows, with the same entry chosen, or the one that has its place now.</summary>
        private void ShowRows()
        {
            string? chosen = (List.SelectedItem as ClipRow)?.Entry?.Id;
            int at = List.SelectedIndex;
            var entries = _history.Entries;
            var rows = ClipList.Rows(entries, _ways.Now(), CultureInfo.CurrentCulture, Text, Box.Text, _pinsOnly, _further, _gone);
            List.ItemsSource = rows;
            _empty.Text = rows.Count > 0 ? "" : Text(entries.Count == 0 ? "Str_Clip_Empty" : "Str_Clip_NoMatch");
            _empty.Visibility = rows.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            if (rows.Count == 0) return;
            int same = chosen == null ? -1 : rows.ToList().FindIndex(row => row.Entry?.Id == chosen);
            if (same >= 0) List.SelectedIndex = same;
            else Select(Math.Max(0, at), at >= rows.Count ? -1 : 1);
        }

        /// <summary>Looks through the rest of the long texts, which has to be read and decrypted first.</summary>
        private void LookFurther()
        {
            _seek.Stop();
            string typed = Box.Text;
            int asked = _asked;
            var entries = ClipList.LookFurther(_history.Entries, typed);
            Task.Run(() =>
            {
                foreach (var entry in entries)
                {
                    if (asked != _asked) return;
                    if (_history.Read(entry.Id) is not { } content || !ClipList.Has(content.Text, typed)) continue;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (asked != _asked) return;
                        _further.Add(entry.Id);
                        ShowRows();
                    }));
                }
            });
        }

        /// <summary>Looks which of the files are gone. The rows are there in the meantime, because a share can take many seconds to answer.</summary>
        private void LookForFiles()
        {
            int opened = ++_opened;
            var files = _history.Entries.SelectMany(entry => entry.Files).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (files.Count == 0) return;
            Task.Run(() =>
            {
                var gone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var roots = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (string file in files)
                {
                    if (opened != _opened) return;
                    // What a drive or a share that isn't there would say about each of its files, it says once.
                    string root = ClipList.RootOf(file);
                    if (!roots.TryGetValue(root, out bool there)) roots[root] = there = root.Length == 0 || _ways.IsThere(root);
                    if (!there || !_ways.IsThere(file)) gone.Add(file);
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (opened != _opened || gone.SetEquals(_gone)) return;
                    _gone = gone;
                    ShowRows();
                }));
            });
        }

        private void ShowPins(Button button)
        {
            _pinsOnly = !_pinsOnly;
            button.Tag = _pinsOnly ? "on" : null;
            OpenSign.SetLook(button, _pinsOnly ? OpenSign.On : null);
            ((TextBlock)((CutIcon)button.Content).Child).Text = char.ConvertFromUtf32(_pinsOnly ? 0xE840 : 0xE718);
            ShowRows();
            Box.Focus();
        }

        // ── Keys and actions ────────────────────────────────────────────────────────────────────

        protected override bool Press(KeyEventArgs e) => Press(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);

        internal bool Press(Key key, ModifierKeys held)
        {
            if (_said != null && key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift))
            {
                _notes.Children.Remove(_said);
                _said = null;
            }
            var chosen = (List.SelectedItem as ClipRow)?.Entry;
            switch (key)
            {
                case Key.Escape:
                    if (Box.Text.Length > 0) { Box.Text = ""; Box.Focus(); }
                    else Dismiss(giveBack: true);
                    return true;
                case Key.P when held == ModifierKeys.Control:
                    if (chosen != null) TogglePin(chosen);
                    return true;
            }
            if (Keyboard.FocusedElement is Button) return false;
            switch (key)
            {
                case Key.Enter when held is ModifierKeys.None or ModifierKeys.Shift:
                    if (chosen != null) _ = Paste(chosen, plain: held == ModifierKeys.Shift);
                    return true;
                // Inside what was typed it deletes a letter, as in any box.
                case Key.Delete when held == ModifierKeys.None && Box.SelectionLength == 0 && Box.CaretIndex == Box.Text.Length:
                    if (chosen != null) _history.Remove(chosen.Id);
                    ShowRows();
                    return true;
                case Key.Apps when chosen != null:
                case Key.F10 when chosen != null && held == ModifierKeys.Shift:
                    CardBuilder.Open(CardOf(chosen), List, keyboard: true, AtSelected());
                    return true;
                default: return held == ModifierKeys.None && Step(key, 32);
            }
        }

        /// <summary>Whether an entry can be pasted as text. A picture that came without a file has none.</summary>
        private static bool HasWords(ClipEntry entry) => entry.Kind != ClipKind.Picture || entry.Files.Count > 0;

        private async Task Paste(ClipEntry entry, bool plain)
        {
            if (_pasting || plain && !HasWords(entry)) return;
            var gone = _gone;   // which is never changed, only replaced
            if (!plain && entry.Kind == ClipKind.Files && entry.Whole && entry.Files.All(gone.Contains)) { Say(ClipList.Gone(entry, gone, Text)); return; }
            _pasting = true;
            try
            {
                int asked = _asked;
                // A long text takes a second to decrypt, and a big picture as long to convert.
                var parts = await Task.Run(() => _history.Read(entry.Id) is { } content ? ClipIntake.ToWrite(entry.Id, content, plain, gone.Contains) : null);
                if (parts == null || !_open || asked != _asked) return;
                if (!_ways.Put(Handle, parts)) { Say(Text("Str_Status_ClipboardBusy")); return; }
                var (target, reach) = (_target, !_outOfReach);
                Dismiss(giveBack: true);
                if (reach) await _ways.PasteInto(target);
            }
            finally { _pasting = false; }
        }

        private void TogglePin(ClipEntry entry)
        {
            if (!_history.Pin(entry.Id, !entry.Pinned)) Say(Text("Str_Clip_NoRoom"));
            else ShowRows();
        }

        internal ContextMenu CardOf(ClipEntry entry)
        {
            var card = CardBuilder.Menu(Controls.CardMenus.TileWidth);
            CardTile Act(int glyph, string key, string keys, Action run) => new(char.ConvertFromUtf32(glyph), Text(key), keys, run);
            var paste = Act(_outOfReach ? 0xE8C8 : 0xE77F, _outOfReach ? "Str_Ctx_Copy" : "Str_Menu_Paste", "Enter", () => _ = Paste(entry, plain: false));
            var plain = Act(0xE8E4, _outOfReach ? "Str_Clip_CopyPlain" : "Str_Clip_Plain", "Shift+Enter", () => _ = Paste(entry, plain: true)) with { Icon = "text-short" };
            var pin = Act(entry.Pinned ? 0xE77A : 0xE718, entry.Pinned ? "Str_Clip_Unpin" : "Str_Clip_Pin", "Ctrl+P", () => TogglePin(entry));
            var delete = Act(0xE74D, "Str_Btn_Delete", "Del", () => { _history.Remove(entry.Id); ShowRows(); });
            // Three of them are one row.
            CardTile[][] groups = HasWords(entry) ? [[paste, plain], [pin, delete]] : [[paste, pin, delete]];
            card.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(card, "Clipboard", groups), new Thickness(0)));
            return card;
        }

        // ── Notes ───────────────────────────────────────────────────────────────────────────────

        internal IReadOnlyList<string> Notes => [.. _notes.Children.OfType<DockPanel>().Select(note => ((TextBlock)note.Children[1]).Text)];

        private void Say(string text)
        {
            if (_said != null) _notes.Children.Remove(_said);
            _said = Note(0xE7BA, text);
            Announce(text);
        }

        private DockPanel Note(int glyph, string text)
        {
            var symbol = Symbol(glyph, 14);
            symbol.Margin = new Thickness(0, 1, 8, 0);
            symbol.VerticalAlignment = VerticalAlignment.Top;
            var words = new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            words.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
            words.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            var note = new DockPanel { Margin = new Thickness(Gap + 2, _notes.Children.Count > 0 ? 4 : Gap, Gap + 2, 0) };
            DockPanel.SetDock(symbol, Dock.Left);
            note.Children.Add(symbol);
            note.Children.Add(words);
            _notes.Children.Add(note);
            return note;
        }
    }
}
