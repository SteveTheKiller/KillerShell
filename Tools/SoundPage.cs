using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Desktop;
using KillerShell.Shell;

namespace KillerShell.Tools
{
    /// <summary>The volume of the device sound comes out of, and of each program that has sound.</summary>
    internal sealed class SoundPage : PcPage
    {
        /// <summary>Where the sound comes from. Tests put their own here.</summary>
        internal static Func<Action<SoundState>, ISound> Source { get; set; } = changed => new Sound(changed);

        private readonly TextBlock _device = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly VolumeRow _volume;
        private readonly TextBlock _noDevice = Note("Str_Tray_NoDevice"), _heading = Heading("Str_Pc_Programs");
        private readonly StackPanel _settings = new(), _programs = new();
        // Windows tells of a change to the device's volume. A program that starts, stops or changes its own is seen by looking.
        private readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromSeconds(1) };
        private ISound? _sound;

        internal SoundPage()
        {
            _device.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _volume = new VolumeRow("Volume", percent => _sound?.Set(percent), muted => _sound?.Mute(muted));
            _settings.Children.Add(Row("Str_Pc_Output", _device));
            _settings.Children.Add(Row("Str_Pc_Volume", _volume));
            _settings.Children.Add(_heading);
            _settings.Children.Add(_programs);
            _settings.Visibility = _noDevice.Visibility = Visibility.Collapsed;
            Children.Add(_settings);
            Children.Add(_noDevice);

            _look.Tick += (_, _) => Look();
            IsVisibleChanged += (_, _) => _look.IsEnabled = IsVisible && !Closed;
        }

        internal override string Id => "sound";
        internal override string NameKey => "Str_Pc_Sound";
        internal override int Glyph => 0xE767;
        internal override string WindowsPage => "sound";

        internal override void Refresh()
        {
            _sound ??= Source(sound => Later(() => Show(sound)));
            Look();
        }

        internal override void Shutdown()
        {
            base.Shutdown();
            _look.Stop();
            _sound?.Stop();
        }

        private void Later(Action show) => Dispatcher.BeginInvoke(new Action(() => { if (!Closed) show(); }));

        private void Look()
        {
            _sound?.Check();
            _sound?.Look(programs => Later(() => Show(programs)));
        }

        private void Show(SoundState sound)
        {
            bool any = sound.Device.Length > 0;
            _settings.Visibility = Shown(any);
            _noDevice.Visibility = Shown(!any);
            _device.Text = Services.BidiText.Isolate(sound.Device);
            _device.ToolTip = any ? sound.Device : null;
            _volume.Show(sound.Percent, sound.Muted);
        }

        private void Show(IReadOnlyList<ProgramSound> programs)
        {
            _heading.Visibility = Shown(programs.Count > 0);
            var rows = _programs.Children.OfType<Grid>().ToDictionary(row => (string)row.Tag);
            foreach (var gone in rows.Where(row => programs.All(program => program.Id != row.Key)).ToList())
            {
                _programs.Children.Remove(gone.Value);
                rows.Remove(gone.Key);
            }
            // A row stays where it is while its program has sound, so a slider in use isn't taken away.
            for (int i = 0; i < programs.Count; i++)
            {
                var program = programs[i];
                if (!rows.TryGetValue(program.Id, out var row))
                {
                    var control = new VolumeRow(program.Id, percent => _sound?.Set(program.Id, percent), muted => _sound?.Mute(program.Id, muted));
                    row = program.Name.Length == 0 ? Row("Str_Pc_SystemSounds", control) : NamedRow(program.Name, control);
                    row.Tag = program.Id;
                    _programs.Children.Insert(i, row);
                }
                row.Children.OfType<VolumeRow>().Single().Show(program.Percent, program.Muted);
            }
        }

        /// <summary>A slider with its number, and a speaker that mutes.</summary>
        private sealed class VolumeRow : DockPanel
        {
            private readonly Slider _slider = new() { Maximum = 100, SmallChange = 2, LargeChange = 10, VerticalAlignment = VerticalAlignment.Center };
            private readonly TextBlock _number = new() { Width = 28, FontSize = 12, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            private readonly MainWindow.AccentDot _mute = new() { Width = 26, Height = 26, Margin = new Thickness(4, 0, 0, 0), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14 };
            private readonly Action<int> _set;
            private bool _showing, _muted;

            internal VolumeRow(string id, Action<int> set, Action<bool> mute)
            {
                _set = set;
                _slider.SetResourceReference(StyleProperty, "ThinSlider");
                _number.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                _mute.Style = (Style)Application.Current.FindResource("BarButton");
                AutomationProperties.SetAutomationId(_slider, "Volume:" + id);
                AutomationProperties.SetAutomationId(_mute, "Mute:" + id);
                SetDock(_mute, Dock.Right);
                SetDock(_number, Dock.Right);
                Children.Add(_mute);
                Children.Add(_number);
                Children.Add(_slider);

                _slider.ValueChanged += (_, _) =>
                {
                    int percent = (int)Math.Round(_slider.Value);
                    _number.Text = percent.ToString(CultureInfo.InvariantCulture);
                    if (!_showing) _set(percent);
                };
                _mute.Click += (_, _) => mute(!_muted);
                _mute.SetResourceReference(ToolTipProperty, "Str_Tray_Mute");
                // The slider takes the name of its row.
                _slider.SetBinding(AutomationProperties.NameProperty, new Binding { Path = new PropertyPath(AutomationProperties.NameProperty), Source = this });
            }

            internal void Show(int percent, bool muted)
            {
                _muted = muted;
                _mute.Tag = muted ? "on" : null;
                _mute.Content = ((char)TrayLook.Glyph(new SoundState("-", percent, muted))).ToString();
                if (_slider.IsMouseCaptureWithin) return;   // what Windows says now is from before the drag
                _showing = true;
                _slider.Value = percent;
                _number.Text = percent.ToString(CultureInfo.InvariantCulture);
                _showing = false;
            }
        }
    }
}
