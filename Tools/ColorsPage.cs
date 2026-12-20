using System;
using System.Collections.Generic;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>Windows' colors: light or dark, the accent color and where it shows, and transparency.</summary>
    internal sealed class ColorsPage : PcPage
    {
        /// <summary>Where the colors come from. Tests put their own here.</summary>
        internal static IColorModeStore Modes { get; set; } = new WindowsColorMode();
        internal static IAccentStore Accents { get; set; } = new WindowsAccent();

        // Light, dark, and the mix Windows ships with: dark Windows around light apps. The mix is offered only while it is in use.
        private const int Light = 0, Dark = 1, Mixed = 2;

        // Windows' own blue and the background colors that stand out on both light and dark.
        private static readonly (string Key, uint Rgb)[] Swatches =
        [
            ("Str_Color_Blue", 0x0078D4), ("Str_Color_Teal", 0x038387), ("Str_Color_Green", 0x107C10), ("Str_Color_Yellow", 0xE3C800), ("Str_Color_Orange", 0xCA5010),
            ("Str_Color_Red", 0xA4262C), ("Str_Color_Magenta", 0x9A0089), ("Str_Color_Purple", 0x5C2E91), ("Str_Color_Gray", 0x5D5A58),
        ];

        private readonly ComboBox _mode;
        private readonly SwatchRow _accent;
        private readonly CheckBox _bars, _transparent;

        internal ColorsPage()
        {
            _mode = Box<int>("ColorMode", mode => { if (mode != Mixed) Change(() => Modes.Set(new ColorModes(mode == Dark, mode == Dark))); });
            _accent = new SwatchRow(Swatches, color => Change(() => Accents.SetAccent(color)));
            _bars = Check("AccentBars", "Str_Pc_AccentBars", on => Change(() => Accents.SetOnTitleBars(on)));
            _transparent = Check("Transparency", "Str_Pc_Transparency", on => Change(() => Accents.SetTransparent(on)));
            var all = new StackPanel();
            all.Children.Add(Section(null, Row("Str_Pc_ColorMode", _mode), _transparent));
            all.Children.Add(Section(null, Row("Str_Taskbar_ClockAccent", _accent), _bars));
            Children.Add(all);
        }

        internal override string Id => "colors";
        internal override string NameKey => "Str_Pc_Colors";
        internal override int Glyph => 0xE790;
        internal override string WindowsPage => "colors";

        internal override void Refresh() => Change(() => true);

        private void Change(Func<bool> change) => Run(change, () => (Modes.Read(), Accents.Read()), state => Show(state.Item1, state.Item2));

        private void Show(ColorModes modes, AccentState accent)
        {
            int mode = modes.AppsDark == modes.WindowsDark ? (modes.AppsDark ? Dark : Light) : Mixed;
            var choices = new List<(string, object)> { (Loc("Str_Pc_Light"), Light), (Loc("Str_Pc_Dark"), Dark) };
            if (mode == Mixed) choices.Add((Loc("Str_Pc_Mixed"), Mixed));
            Fill(_mode, choices, mode);
            _accent.Show(accent.Accent);
            Put(_bars, accent.OnTitleBars);
            Put(_transparent, accent.Transparent);
        }
    }
}
