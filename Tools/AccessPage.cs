using System;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>A few big switches that make the PC easier to see and use.</summary>
    internal sealed class AccessPage : PcPage
    {
        /// <summary>Where the switches come from. Tests put their own here.</summary>
        internal static Func<IAccessStore> Store { get; set; } = () => new WindowsAccess();

        private readonly CheckBox _contrast, _still, _sticky, _sonar, _vanish;
        private IAccessStore? _store;

        internal AccessPage()
        {
            _contrast = Switch(AccessSwitch.Contrast, "Str_Pc_HighContrast");
            _still = Switch(AccessSwitch.Still, "Str_Pc_ReduceMotion");
            _sticky = Switch(AccessSwitch.Sticky, "Str_Pc_StickyKeys");
            _sonar = Switch(AccessSwitch.Sonar, "Str_Pc_FindPointer");
            _vanish = Switch(AccessSwitch.Vanish, "Str_Pc_HidePointer");
            var all = new StackPanel();
            all.Children.Add(Section("Str_Pc_Seeing", _contrast, _still));
            all.Children.Add(Section("Str_Pc_Typing", _sticky));
            all.Children.Add(Section("Str_Pc_Pointing", _sonar, _vanish));
            Children.Add(all);
        }

        internal override string Id => "access";
        internal override string NameKey => "Str_Pc_Access";
        internal override int Glyph => 0xE776;
        internal override string WindowsPage => "easeofaccess";

        internal override void Refresh() => Change(_ => true);

        private CheckBox Switch(AccessSwitch which, string key) => Check("Access" + which, key, on => Change(store => store.Set(which, on)));

        private void Change(Func<IAccessStore, bool> change) => Run(() => change(_store ??= Store()), () => _store!.Read(), Show);

        private void Show(AccessState state)
        {
            Put(_contrast, state.Contrast);
            Put(_still, state.Still);
            Put(_sticky, state.Sticky);
            Put(_sonar, state.Sonar);
            Put(_vanish, state.Vanish);
        }
    }
}
