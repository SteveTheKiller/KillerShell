using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The mouse, the touchpad and the keyboard: how fast, which way, and which layout comes first.</summary>
    internal sealed class InputPage : PcPage
    {
        /// <summary>Where the settings come from. Tests put their own here.</summary>
        internal static Func<IInputStore> Store { get; set; } = () => new WindowsInput();

        private readonly Slider _speed, _lines, _delay, _rate, _padSpeed;
        private readonly CheckBox _swap, _tap, _twoFinger, _natural, _withMouse;
        private readonly ComboBox _layout;
        private readonly StackPanel _padCard, _layoutRow;
        private IInputStore? _store;
        private InputState? _state;

        internal InputPage()
        {
            _speed = Scale("PointerSpeed", 1, 20, value => Change(store => store.SetPointerSpeed(value)));
            _lines = Scale("ScrollLines", 1, 20, value => Change(store => store.SetScrollLines(value)));
            _swap = Check("SwapButtons", "Str_Pc_SwapButtons", on => Change(store => store.SetSwapped(on)));
            _padSpeed = Scale("TouchpadSpeed", 1, 20, value => Pad(pad => pad with { Speed = value }));
            _tap = Check("TapToClick", "Str_Pc_TapToClick", on => Pad(pad => pad with { Tap = on }));
            _twoFinger = Check("TwoFingerTap", "Str_Pc_TwoFingerTap", on => Pad(pad => pad with { TwoFingerTap = on }));
            _natural = Check("NaturalScrolling", "Str_Pc_NaturalScroll", on => Pad(pad => pad with { Natural = on }));
            _withMouse = Check("TouchpadWithMouse", "Str_Pc_PadWithMouse", on => Pad(pad => pad with { WithMouse = on }));
            _delay = Scale("RepeatDelay", 0, 3, value => Change(store => store.SetRepeatDelay(value)));
            _rate = Scale("RepeatRate", 0, 31, value => Change(store => store.SetRepeatRate(value)));
            _layout = Box<string>("KeyboardLayout", id => Change(store => store.SetDefaultLayout(id)));

            _padCard = Section("Str_Pc_Touchpad", Row("Str_Pc_PointerSpeed", _padSpeed), _tap, _twoFinger, _natural, _withMouse);
            _layoutRow = Section(null, Row("Str_Pc_KeyboardLayout", _layout));
            var all = new StackPanel();
            all.Children.Add(Section("Str_Pc_Mouse", Row("Str_Pc_PointerSpeed", _speed), Row("Str_Pc_ScrollLines", _lines), _swap));
            all.Children.Add(_padCard);
            all.Children.Add(Section("Str_Pc_Keyboard", Row("Str_Pc_RepeatDelay", _delay), Row("Str_Pc_RepeatRate", _rate)));
            all.Children.Add(_layoutRow);
            Children.Add(all);
        }

        internal override string Id => "input";
        internal override string NameKey => "Str_Pc_MouseKeyboard";
        internal override int Glyph => 0xE962;   // a mouse
        internal override string WindowsPage => "mousetouchpad";

        internal override void Refresh() => Change(_ => true);

        private void Change(Func<IInputStore, bool> change) => Run(() => change(_store ??= Store()), () => _store!.Read(), Show);

        // The touchpad is set as a whole, so each switch starts from what is showing.
        private void Pad(Func<TouchpadState, TouchpadState> change)
        {
            if (_state?.Touchpad is { } pad) Change(store => store.SetTouchpad(change(pad)));
        }

        private void Show(InputState state)
        {
            _state = state;
            Put(_speed, state.PointerSpeed);
            Put(_lines, state.ScrollLines);
            Put(_swap, state.Swapped);
            Put(_delay, state.RepeatDelay);
            Put(_rate, state.RepeatRate);
            _padCard.Visibility = Shown(state.Touchpad != null);
            if (state.Touchpad is { } pad)
            {
                Put(_padSpeed, pad.Speed);
                Put(_tap, pad.Tap);
                Put(_twoFinger, pad.TwoFingerTap);
                Put(_natural, pad.Natural);
                Put(_withMouse, pad.WithMouse);
            }
            // With one layout there is nothing to choose.
            _layoutRow.Visibility = Shown(state.Layouts.Count > 1);
            Quietly(() => Fill(_layout, state.Layouts.Select(layout => (BidiText.Isolate(layout.Name)!, (object)layout.Id)), state.DefaultLayout));
        }
    }
}
