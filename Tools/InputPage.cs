using System;
using System.Linq;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>What the Mouse and Keyboard pages share: one place Windows' input settings come from.</summary>
    internal abstract class InputPage : PcPage
    {
        /// <summary>Where the settings come from. Tests put their own here.</summary>
        internal static Func<IInputStore> Store { get; set; } = () => new WindowsInput();

        private IInputStore? _store;

        internal override void Refresh() => Change(_ => true);

        protected void Change(Func<IInputStore, bool> change) => Run(() => change(_store ??= Store()), () => _store!.Read(), Show);

        protected abstract void Show(InputState state);
    }

    /// <summary>The mouse and the touchpad: how fast, which way, and what a tap does.</summary>
    internal sealed class MousePage : InputPage
    {
        private readonly Slider _speed, _lines, _padSpeed;
        private readonly CheckBox _swap, _tap, _twoFinger, _natural, _withMouse;
        private readonly Controls.FoldSection _padCard;
        private readonly TouchpadDraft _pad = new();

        internal MousePage()
        {
            _speed = Scale("PointerSpeed", 1, 20, value => Change(store => store.SetPointerSpeed(value)));
            _lines = Scale("ScrollLines", 1, 20, value => Change(store => store.SetScrollLines(value)));
            _swap = SwitchRow("SwapButtons", "Str_Pc_SwapButtons", on => Change(store => store.SetSwapped(on)));
            _padSpeed = Scale("TouchpadSpeed", 1, 20, value => Pad(pad => pad with { Speed = value }));
            _tap = SwitchRow("TapToClick", "Str_Pc_TapToClick", on => Pad(pad => pad with { Tap = on }));
            _twoFinger = SwitchRow("TwoFingerTap", "Str_Pc_TwoFingerTap", on => Pad(pad => pad with { TwoFingerTap = on }));
            _natural = SwitchRow("NaturalScrolling", "Str_Pc_NaturalScroll", on => Pad(pad => pad with { Natural = on }));
            _withMouse = SwitchRow("TouchpadWithMouse", "Str_Pc_PadWithMouse", on => Pad(pad => pad with { WithMouse = on }));

            _padCard = Section("Str_Pc_Touchpad", Set(0xE815, "Str_Pc_PointerSpeed", _padSpeed), _tap, _twoFinger, _natural, _withMouse);
            Children.Add(Stack(Section("Str_Pc_Mouse", Set(0xE8B0, "Str_Pc_PointerSpeed", _speed), Set((0xE8CB, "scroll"), "Str_Pc_ScrollLines", _lines), _swap), _padCard));
        }

        internal override string Id => "mouse";
        internal override string NameKey => "Str_Pc_MouseTouchpad";
        internal override int Glyph => 0xE962;   // a mouse
        internal override string WindowsPage => "mousetouchpad";

        private void Pad(Func<TouchpadState, TouchpadState> change)
        {
            if (_pad.Change(change) is { } pad) Change(store => store.SetTouchpad(pad));
        }

        protected override void Show(InputState state)
        {
            _pad.Shown(state.Touchpad);
            Put(_speed, state.PointerSpeed);
            Put(_lines, state.ScrollLines);
            Put(_swap, state.Swapped);
            _padCard.Visibility = Shown(state.Touchpad != null);
            if (state.Touchpad is not { } pad) return;
            Put(_padSpeed, pad.Speed);
            Put(_tap, pad.Tap);
            Put(_twoFinger, pad.TwoFingerTap);
            Put(_natural, pad.Natural);
            Put(_withMouse, pad.WithMouse);
        }
    }

    /// <summary>The keyboard: how its keys repeat, and which layout comes first.</summary>
    internal sealed class KeyboardPage : InputPage
    {
        private readonly Slider _delay, _rate;
        private readonly ComboBox _layout;
        private readonly PcRow _layoutRow;

        internal KeyboardPage()
        {
            _delay = Scale("RepeatDelay", 0, 3, value => Change(store => store.SetRepeatDelay(value)));
            _rate = Scale("RepeatRate", 0, 31, value => Change(store => store.SetRepeatRate(value)));
            _layout = Box<string>("KeyboardLayout", id => Change(store => store.SetDefaultLayout(id)));
            _layoutRow = Set(0xE765, "Str_Pc_KeyboardLayout", _layout);
            Children.Add(Card(Set(0xE916, "Str_Pc_RepeatDelay", _delay), Set((0xEC4A, "repeat"), "Str_Pc_RepeatRate", _rate), _layoutRow,
                Buttons(WindowsButton("LanguageSettings", "Str_Pc_Languages", 0xE774, "regionlanguage"))));
        }

        internal override string Id => "keyboard";
        internal override string NameKey => "Str_Pc_Keyboard";
        internal override int Glyph => 0xE765;
        internal override string WindowsPage => "typing";

        protected override void Show(InputState state)
        {
            Put(_delay, state.RepeatDelay);
            Put(_rate, state.RepeatRate);
            // With one layout there is nothing to choose.
            _layoutRow.Visibility = Shown(state.Layouts.Count > 1);
            Quietly(() => Fill(_layout, state.Layouts.Select(layout => (BidiText.Isolate(layout.Name)!, (object)layout.Id)), state.DefaultLayout));
        }
    }

    /// <summary>
    /// The touchpad is written as a whole. Each switch builds on the last one asked for, since Windows' answer to the
    /// first may still be on its way, and a switch built on the last read would put the first one back.
    /// </summary>
    internal sealed class TouchpadDraft
    {
        private TouchpadState? _wanted;

        /// <summary>What Windows says now, which wins over anything asked for before it.</summary>
        internal void Shown(TouchpadState? read) => _wanted = read;

        /// <summary>The whole touchpad to write, or null with no touchpad read yet.</summary>
        internal TouchpadState? Change(Func<TouchpadState, TouchpadState> change) => _wanted is { } pad ? _wanted = change(pad) : null;
    }
}
