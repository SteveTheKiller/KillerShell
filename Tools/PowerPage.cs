using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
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
        private readonly Border _planCard;
        private readonly StackPanel _rows = new();
        private readonly PcRow _policy = PolicyLine();
        private readonly Dictionary<(PowerTime, bool), (PcRow Row, ComboBox Box)> _boxes = [];
        private PowerSettings? _settings;

        internal PowerPage()
        {
            _plans = Box<Guid>("PowerPlan", plan => Change(settings => settings.Use(plan)));
            _planCard = Card(Set(0xEC49, "Str_Pc_PowerPlan", _plans));
            _policy.Visibility = Visibility.Collapsed;
            Children.Add(Stack(_policy, _planCard, _rows));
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
                var (line, box) = _boxes[(row.Time, row.OnBattery)];
                line.Lock(!row.Allowed);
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
            // With a battery each setting is there twice, under a heading of its own. Without one the times stand together, and so do the buttons.
            foreach (var group in rows.GroupBy(row => rows.Any(one => one.OnBattery) ? (int)row.Time : PowerSettings.IsButton(row.Time) ? -1 : -2))
            {
                var (glyph, name) = Look(group.First().Time);
                _rows.Children.Add(group.Key < 0 ? Card([.. group.Select(row => RowFor(row, Look(row.Time).Glyph, Look(row.Time).Name))])
                    : Section(glyph, name, [.. group.Select(row => RowFor(row, row.OnBattery ? 0xE83F : 0xE945, row.OnBattery ? "Str_Pc_OnBattery" : "Str_Tray_PluggedIn"))]));
            }
        }

        private static (Controls.IconCode Glyph, string Name) Look(PowerTime time) => time switch
        {
            PowerTime.Screen => (0xE7F4, "Str_Pc_ScreenOff"),
            PowerTime.Sleep => (0xE708, "Str_Pc_SleepAfter"),
            PowerTime.Hibernate => (0xE74E, "Str_Pc_HibernateAfter"),
            PowerTime.PowerButton => (0xE7E8, "Str_Pc_PowerButton"),
            PowerTime.SleepButton => (0xE708, "Str_Pc_SleepButton"),
            _ => ((0xE7F8, "laptop"), "Str_Pc_Lid"),
        };

        private PcRow RowFor(PowerRow row, Controls.IconCode glyph, string name)
        {
            var box = Box<uint>(row.Time + (row.OnBattery ? "OnBattery" : "PluggedIn"), value => Change(settings => settings.Set(row.Time, row.OnBattery, value)));
            var line = Set(glyph, name, box);
            // With a battery many rows have the same name, so the heading is read out too.
            if (name != Look(row.Time).Name) box.SetResourceReference(AutomationProperties.HelpTextProperty, Look(row.Time).Name);
            _boxes[(row.Time, row.OnBattery)] = (line, box);
            return line;
        }
    }
}
