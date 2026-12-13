using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The power plan in use, and how long before the screen goes off and the computer sleeps.</summary>
    internal sealed class PowerPage : PcPage
    {
        /// <summary>Where the power plans come from. Tests put their own here.</summary>
        internal static Func<IPowerStore> Store { get; set; } = () => new WindowsPower();

        private readonly ComboBox _plans = new();
        private readonly StackPanel _times = new();
        private readonly Grid _planRow;

        // Windows' power service answers these, so they stay off the window's own thread and in the order they were made.
        private Task _work = Task.CompletedTask;
        private PowerSettings? _settings;
        private bool _filling, _closed, _refused;
        private int _latest;

        internal PowerPage()
        {
            _planRow = Row("Str_Pc_PowerPlan", _plans);
            Children.Add(_planRow);
            Children.Add(_times);
            _plans.SelectionChanged += (_, _) =>
            {
                if (!_filling && (_plans.SelectedItem as ComboBoxItem)?.Tag is Guid plan) Change(settings => settings.Use(plan));
            };
        }

        internal override string Id => "power";
        internal override string NameKey => "Str_Pc_Power";
        internal override int Glyph => 0xE945;
        internal override string WindowsPage => "powersleep";

        internal override void Refresh() => Run(_ => true);
        internal override void Shutdown() => _closed = true;

        private void Change(Func<PowerSettings, bool> change) => Run(change);

        private void Run(Func<PowerSettings, bool> change)
        {
            int turn = ++_latest;
            _work = _work.ContinueWith(_ =>
            {
                _settings ??= new PowerSettings(Store());
                bool done = change(_settings);
                var state = _settings.Read();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_closed) return;
                    if (!done || _refused) Report(done ? "Str_Status_Ready" : "Str_Assoc_Failed");
                    _refused = !done;
                    if (turn == _latest) Show(state);   // a later change is still on its way
                }));
            }, TaskScheduler.Default);
        }

        private void Show(PowerState state)
        {
            _filling = true;
            try
            {
                Fill(_plans, state.Plans.Select(plan => (plan.Name, (object)plan.Id)), state.Active);
                _planRow.Visibility = state.Plans.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                ShowTimes(state.Rows);
            }
            finally { _filling = false; }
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
            if (_times.Children.Count > 0) _times.Children[_times.Children.Count - 1].Visibility = rows.All(row => row.Allowed) ? Visibility.Collapsed : Visibility.Visible;
        }

        private IEnumerable<ComboBox> Boxes => _times.Children.OfType<Grid>().SelectMany(row => row.Children.OfType<ComboBox>());

        private ComboBox TimeBox(PowerRow row)
        {
            var box = new ComboBox { Tag = (row.Time, row.OnBattery) };
            AutomationProperties.SetAutomationId(box, row.Time + (row.OnBattery ? "OnBattery" : "PluggedIn"));
            box.SelectionChanged += (_, _) =>
            {
                if (!_filling && (box.SelectedItem as ComboBoxItem)?.Tag is uint seconds) Change(settings => settings.Set(row.Time, row.OnBattery, seconds));
            };
            return box;
        }

        private static void Fill(ComboBox box, IEnumerable<(string Name, object Value)> choices, object? current)
        {
            box.Items.Clear();
            foreach (var (name, value) in choices)
            {
                var item = new ComboBoxItem { Content = name, Tag = value };
                box.Items.Add(item);
                if (value.Equals(current)) box.SelectedItem = item;
            }
        }
    }
}
