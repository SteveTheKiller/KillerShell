using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The power plan in use, and how long before the screen goes off and the computer sleeps.</summary>
    internal sealed class PowerPage : PcPage
    {
        /// <summary>Where the power plans come from. Tests put their own here.</summary>
        internal static Func<IPowerStore> Store { get; set; } = () => new WindowsPower();

        private readonly ComboBox _plans;
        private readonly StackPanel _times = new();
        private readonly Grid _planRow;
        private PowerSettings? _settings;

        internal PowerPage()
        {
            _plans = Box<Guid>("PowerPlan", plan => Change(settings => settings.Use(plan)));
            _planRow = Row("Str_Pc_PowerPlan", _plans);
            Children.Add(_planRow);
            Children.Add(_times);
        }

        internal override string Id => "power";
        internal override string NameKey => "Str_Pc_Power";
        internal override int Glyph => 0xE945;
        internal override string WindowsPage => "powersleep";

        internal override void Refresh() => Change(_ => true);

        private void Change(Func<PowerSettings, bool> change)
            => Run(() => change(_settings ??= new PowerSettings(Store())), () => _settings!.Read(), Show);

        private void Show(PowerState state)
        {
            Fill(_plans, state.Plans.Select(plan => (BidiText.Isolate(plan.Name)!, (object)plan.Id)), state.Active);
            _planRow.Visibility = Shown(state.Plans.Count > 0);
            ShowTimes(state.Rows);
        }

        private IReadOnlyList<(PowerTime, bool)> _shown = [];

        private void ShowTimes(IReadOnlyList<PowerRow> rows)
        {
            // The boxes are kept while the rows are the same, so a change doesn't take the keyboard away from the one it was made in.
            var kinds = rows.Select(row => (row.Time, row.OnBattery)).ToArray();
            if (!kinds.SequenceEqual(_shown))
            {
                _shown = kinds;
                _times.Children.Clear();
                foreach (var group in rows.GroupBy(row => row.Time))
                {
                    string name = group.Key == PowerTime.Screen ? "Str_Pc_ScreenOff" : "Str_Pc_SleepAfter";
                    if (group.Count() > 1) _times.Children.Add(Heading(name));
                    foreach (var row in group)
                        _times.Children.Add(Row(group.Count() == 1 ? name : row.OnBattery ? "Str_Pc_OnBattery" : "Str_Tray_PluggedIn", TimeBox(row)));
                }
                _times.Children.Add(Note("Str_Pc_Policy"));
            }

            foreach (var row in rows)
            {
                var box = Boxes.Single(found => found.Tag.Equals((row.Time, row.OnBattery)));
                Fill(box, PowerSettings.Choices(row.Seconds).Select(seconds => (PowerSettings.Words(seconds, Loc), (object)seconds)), row.Seconds);
                box.IsEnabled = row.Allowed;
            }
            if (_times.Children.Count > 0) _times.Children[_times.Children.Count - 1].Visibility = Shown(rows.Any(row => !row.Allowed));
        }

        private IEnumerable<ComboBox> Boxes => _times.Children.OfType<Grid>().SelectMany(row => row.Children.OfType<ComboBox>());

        private ComboBox TimeBox(PowerRow row)
        {
            var box = Box<uint>(row.Time + (row.OnBattery ? "OnBattery" : "PluggedIn"), seconds => Change(settings => settings.Set(row.Time, row.OnBattery, seconds)));
            box.Tag = (row.Time, row.OnBattery);
            return box;
        }
    }
}
