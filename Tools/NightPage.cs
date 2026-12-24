using System;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>Night light: one switch, the hours it covers and how warm it gets, like Ubuntu's.</summary>
    internal sealed class NightPage : PcPage
    {
        /// <summary>Where night light's settings are kept, and what puts a change on the screens. Tests put their own here.</summary>
        internal static Func<string, string?> Saved { get; set; } = App.GetSetting;
        internal static Action<string, string> Save { get; set; } = App.SetSetting;
        internal static Action Apply { get; set; } = () => NightLight.Apply(force: false);

        private readonly CheckBox _on;
        private readonly ComboBox _from, _to;
        private readonly Slider _warmth;
        private readonly StackPanel _rows;
        private readonly Border _card;

        internal NightPage()
        {
            void Change(string name, int value)
            {
                Save(name, value.ToString(CultureInfo.InvariantCulture));
                Apply();
                Refresh();
            }
            _on = SwitchRow("NightLight", "Str_Pc_NightLightOn", on => Change(NightLightPlan.OnSetting, on ? 1 : 0));
            _from = Box<int>("NightFrom", hour => Change(NightLightPlan.FromSetting, hour));
            _to = Box<int>("NightTo", hour => Change(NightLightPlan.ToSetting, hour));
            // Left is cool and right is warm, so the slider runs on the warmth taken away from daylight.
            _warmth = Scale("NightWarmth", 0, (NightLightPlan.Daylight - NightLightPlan.Warmest) / 100,
                step => Change(NightLightPlan.WarmthSetting, NightLightPlan.Daylight - step * 100));
            _rows = Stack(Set(0xE708, "Str_Pc_NightFrom", _from), Set(0xE706, "Str_Pc_NightTo", _to), Set(0xE9CA, "Str_Pc_Warmth", _warmth));
            _card = Card(_on, _rows);
            Children.Add(_card);
        }

        internal override string Id => "night";
        internal override string NameKey => "Str_Pc_NightLight";
        internal override int Glyph => 0xE708;   // a moon
        internal override string WindowsPage => "nightlight";

        internal override void Refresh()
        {
            var plan = NightLightPlan.Read(Saved);
            Put(_on, plan.On);
            _rows.Visibility = Shown(plan.On);
            Bare(_card, !plan.On);
            var hours = Enumerable.Range(0, 24).Select(hour => (BidiText.Isolate(DateTime.Today.AddHours(hour).ToString("t"))!, (object)hour)).ToList();
            Quietly(() =>
            {
                Fill(_from, hours, plan.From);
                Fill(_to, hours, plan.To);
            });
            Put(_warmth, (NightLightPlan.Daylight - plan.Warmth) / 100);
        }
    }
}
