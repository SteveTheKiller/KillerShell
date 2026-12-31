using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Desktop;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The clipboard history: whether it keeps what is copied, for how long, and the way to delete all of it. Nothing
    /// that was copied is shown here.</summary>
    internal sealed class ClipboardPage : PcPage
    {
        /// <summary>What does the work. Tests put their own here.</summary>
        internal static Func<IClipboardStore> Store { get; set; } = () => ClipboardSwitch.Account;

        private const double Grayed = 0.4;   // as the buttons gray

        private readonly CheckBox _on, _winV, _remote;
        private readonly ComboBox _keep;
        private readonly PcRow _policy = Named(new PcRow(0xE72E, "MutedTextBrush"), "Str_Clip_Policy"), _needsBar = Named(new PcRow(0xE946, "PrimaryBrush"), "Str_Clip_NeedsBar"), _keys = new(0xE765);
        private readonly StackPanel _more;
        private readonly UIElement[] _gray;   // what doesn't gray by itself while it can't be changed
        private IClipboardStore? _store;

        internal ClipboardPage()
        {
            _on = SwitchRow("ClipboardOn", "Str_Clip_Keep", on =>
            {
                if (on || Agreed(Loc("Str_Clip_OffAsk"), "Str_Btn_Yes")) Change(store => store.Turn(on));            });
            _keep = Box<ClipKeep>("ClipboardKeep", keep => Change(store => store.KeepFor(keep)));
            _remote = SwitchRow("ClipboardRemote", "Str_Clip_Remote", on => Change(store => store.TakeRemote(on)));
            _winV = SwitchRow("ClipboardWinV", "Str_Clip_WinV", on => Change(store => store.TakeWinV(on)));
            var howLong = Set((0xE81C, "history-settings"), "Str_Clip_HowLong", _keep);
            TextBlock remoteNote = Under("Str_Clip_RemoteNote"), winVNote = Under("Str_Clip_WinVNote");
            _gray = [_winV, winVNote, howLong.Glyph, howLong.Title, _remote, remoteNote];
            _more = Stack(_keys, _winV, winVNote, howLong, _remote, remoteNote, Buttons(Action("ClipboardClearAll", "Str_Clip_ClearAll", 0xE75C, () =>
            {
                if (Agreed(Loc("Str_Clip_ClearAsk"), "Str_Btn_Delete")) Change(store => store.Clear());
            })));
            _policy.Visibility = _needsBar.Visibility = Visibility.Collapsed;
            Children.Add(Card(_policy, _needsBar, _on, Under("Str_Clip_KeepNote"), _more));
        }

        internal override string Id => "clipboard";
        internal override string NameKey => "Str_Clip_Title";
        internal override int Glyph => 0xF0E3;
        internal override string WindowsPage => "";   // Windows' own history is another one

        internal override void Refresh() => Change(_ => { });

        private void Change(Action<IClipboardStore> change) => Run(() => { change(_store ??= Store()); return true; }, () => (_store ??= Store()).Read(), Show);

        private void Show(ClipboardState state)
        {
            _policy.Visibility = Shown(!state.Allowed);
            _needsBar.Visibility = Shown(state.Allowed && !state.BarIsOn);
            Put(_on, state.On);
            _on.IsEnabled = state.Allowed;
            _more.IsEnabled = state.On;
            _on.Opacity = state.Allowed ? 1 : Grayed;
            foreach (var part in _gray) part.Opacity = state.On ? 1 : Grayed;
            _keys.Visibility = Shown(state.On && state.BarIsOn);
            _keys.Title.SetResourceReference(TextBlock.TextProperty, state.ShortcutWorks ? "Str_Clip_Keys" : "Str_Clip_KeysTaken");
            _keys.Glyph.Show(state.ShortcutWorks ? 0xE765 : 0xE7BA, state.ShortcutWorks ? "TextBrush" : "WarnBrush");
            Fill(_keep, Enum.GetValues(typeof(ClipKeep)).Cast<ClipKeep>().Select(keep => (Loc(ClipboardCard.KeyOf(keep)), (object)keep)), state.Keep);
            Put(_winV, state.WinV);
            Put(_remote, state.Remote);
        }

        /// <summary>The smaller line under a switch, in line with its words.</summary>
        private static TextBlock Under(string key)
        {
            var note = Note(key);
            note.Margin = new Thickness(PcRow.GlyphRoom, 0, 0, 6);
            return note;
        }
    }
}
