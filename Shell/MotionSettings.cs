using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Shell
{
    // APP-OWNED: the Animations tab of Settings. It saves the choice and applies it here at once; every other
    // KillerShell process, the taskbar's included, follows the saved setting by itself (Services/Motion.cs).
    public partial class MainWindow
    {
        private bool _showingMotionRows;   // filling the rows in, which is not a choice

        private void WireMotionRows(Controls.AppSettingsDialog dlg)
        {
            FillMotionChoices(dlg);
            dlg.MotionLevel.SelectionChanged += (_, _) =>
            {
                if (_showingMotionRows || dlg.MotionLevel.SelectedItem is not ComboBoxItem { Tag: string level }) return;
                App.SetSetting(Motion.LevelSetting, level);
                Motion.Apply();
                ShowMotionRows(dlg);
            };

            dlg.MotionSpeed.Minimum = Motion.SlowestSpeed;
            dlg.MotionSpeed.Maximum = Motion.FastestSpeed;
            dlg.MotionSpeed.TickFrequency = dlg.MotionSpeed.SmallChange = dlg.MotionSpeed.LargeChange = 0.25;
            dlg.MotionSpeed.ValueChanged += (_, _) =>
            {
                dlg.MotionSpeedValue.Text = SpeedText(dlg.MotionSpeed.Value);
                if (_showingMotionRows) return;
                App.SetSetting(Motion.SpeedSetting, dlg.MotionSpeed.Value.ToString(CultureInfo.InvariantCulture));
                Motion.Apply();
            };
            dlg.Settings.OwnShown += part => { if (part == "animations") ShowMotionRows(dlg); };   // Windows' switch may have moved since it opened
            ShowMotionRows(dlg);
        }

        /// <summary>The choices by name. ShowMotionRows picks the saved one.</summary>
        private void FillMotionChoices(Controls.AppSettingsDialog dlg)
        {
            dlg.MotionLevel.Items.Clear();
            foreach (var (level, name) in new[] { (Motion.Full, "Str_Motion_Full"), (Motion.Subtle, "Str_Motion_Subtle"), (Motion.Off, "Str_Motion_Off") })
                dlg.MotionLevel.Items.Add(new ComboBoxItem { Content = Loc(name), Tag = level });
        }

        /// <summary>"1.5×": how many times the usual speed.</summary>
        internal static string SpeedText(double speed) => string.Concat(BidiText.LeftToRight(speed.ToString("0.##", CultureInfo.CurrentCulture) + "\u00D7"));

        private void ShowMotionRows(Controls.AppSettingsDialog dlg)
        {
            _showingMotionRows = true;
            try
            {
                string level = Motion.Level;
                foreach (ComboBoxItem item in dlg.MotionLevel.Items)
                    if (Equals(item.Tag, level)) dlg.MotionLevel.SelectedItem = item;
                dlg.MotionSpeed.Value = Motion.Speed;
                dlg.MotionSpeedValue.Text = SpeedText(Motion.Speed);
                // Speed means nothing with motion off.
                dlg.MotionSpeed.IsEnabled = level != Motion.Off;
                dlg.MotionNote.Visibility = WindowsMotion.Allowed ? Visibility.Collapsed : Visibility.Visible;
            }
            finally { _showingMotionRows = false; }
        }
    }
}
