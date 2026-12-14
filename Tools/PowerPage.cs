using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The power plan in use, how long before the screen goes off and the computer sleeps, and what its buttons and lid do.</summary>
    internal sealed class PowerPage : PcPage
    {
        /// <summary>Where the power plans come from. Tests put their own here.</summary>
        internal static Func<IPowerStore> Store { get; set; } = () => new WindowsPower();

        private readonly ComboBox _plans;
        private readonly StackPanel _planCard, _rows = new();
        private readonly TextBlock _policy = Note("Str_Pc_Policy");
        private readonly Dictionary<(PowerTime, bool), ComboBox> _boxes = [];
        private PowerSettings? _settings;

        internal PowerPage()
        {
            _plans = Box<Guid>("PowerPlan", plan => Change(settings => settings.Use(plan)));
            _planCard = Section(null, Row("Str_Pc_PowerPlan", _plans));
            _policy.Visibility = Visibility.Collapsed;
            var all = new StackPanel();
            all.Children.Add(_planCard);
            all.Children.Add(_rows);
            all.Children.Add(_policy);
            Children.Add(all);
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
            _planCard.Visibility = Shown(state.Plans.Count > 0);

            // The boxes are kept while the rows are the same, so a change doesn't take the keyboard away from the one it was made in.
            if (!state.Rows.Select(row => (row.Time, row.OnBattery)).SequenceEqual(_boxes.Keys)) Build(state.Rows);
            foreach (var row in state.Rows)
            {
                var box = _boxes[(row.Time, row.OnBattery)];
                Fill(box, PowerSettings.IsButton(row.Time)
                    ? PowerSettings.ActionsFor(row.Time, state.Actions, row.Seconds).Select(action => (Loc(PowerSettings.Actions[action]), (object)action))
                    : PowerSettings.Choices(row.Seconds).Select(seconds => (PowerSettings.Words(seconds, Loc), (object)seconds)), row.Seconds);
                box.IsEnabled = row.Allowed;
            }
            _policy.Visibility = Shown(state.Rows.Any(row => !row.Allowed));
        }

        private void Build(IReadOnlyList<PowerRow> rows)
        {
            _boxes.Clear();
            _rows.Children.Clear();
            // With a battery each setting is there twice, under its own heading. Without one the times share a card, and so do the buttons.
            foreach (var group in rows.GroupBy(row => rows.Any(one => one.OnBattery) ? (int)row.Time : PowerSettings.IsButton(row.Time) ? -1 : -2))
                _rows.Children.Add(Section(group.Key < 0 ? null : NameOf(group.First().Time),
                    [.. group.Select(row => Row(group.Key < 0 ? NameOf(row.Time) : row.OnBattery ? "Str_Pc_OnBattery" : "Str_Tray_PluggedIn", BoxFor(row)))]));
        }

        private static string NameOf(PowerTime time) => time switch
        {
            PowerTime.Screen => "Str_Pc_ScreenOff",
            PowerTime.Sleep => "Str_Pc_SleepAfter",
            PowerTime.Hibernate => "Str_Pc_HibernateAfter",
            PowerTime.PowerButton => "Str_Pc_PowerButton",
            PowerTime.SleepButton => "Str_Pc_SleepButton",
            _ => "Str_Pc_Lid",
        };

        private ComboBox BoxFor(PowerRow row)
            => _boxes[(row.Time, row.OnBattery)] = Box<uint>(row.Time + (row.OnBattery ? "OnBattery" : "PluggedIn"), value => Change(settings => settings.Set(row.Time, row.OnBattery, value)));
    }
}
