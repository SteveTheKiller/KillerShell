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
using KillerShell.Services;
using KillerShell.Shell;

namespace KillerShell.Tools
{
    /// <summary>The devices sound goes out of and comes in from, their volume, and the volume of each program that has sound.</summary>
    internal sealed class SoundPage : PcPage
    {
        /// <summary>Where the sound comes from. Tests put their own here.</summary>
        internal static Func<Action<SoundState>, ISound> Source { get; set; } = changed => new Sound(changed);

        private readonly ComboBox _outputs, _inputs;
        private readonly VolumeRow _volume, _inputVolume;
        private readonly PcRow _noDevice = Line(0xE74F, "Str_Tray_NoDevice");
        private readonly Controls.FoldSection _output, _input, _programCard;
        private readonly StackPanel _programs = new();
        // Windows tells of a change to the device's volume. A program that starts, stops or changes its own is seen by looking.
        private readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromSeconds(1) };
        private ISound? _sound;
        private SoundDevices? _devices;

        internal SoundPage()
        {
            _outputs = Box<string>("OutputDevice", Use);
            _inputs = Box<string>("InputDevice", Use);
            _volume = new VolumeRow("Volume", percent => _sound?.Set(percent), muted => _sound?.Mute(muted));
            _inputVolume = new VolumeRow("InputVolume", percent => _sound?.SetInput(percent), muted => _sound?.MuteInput(muted));
            _output = Section("Str_Pc_Output", Set(0xE7F5, "Str_Pc_Device", _outputs), Set(0xE767, "Str_Pc_Volume", _volume));
            _programCard = Section("Str_Pc_Programs", _programs);
            _input = Section("Str_Pc_Input", Set(0xE720, "Str_Pc_Device", _inputs), Set(0xE767, "Str_Pc_Volume", _inputVolume));
            _output.Visibility = _programCard.Visibility = _input.Visibility = _noDevice.Visibility = Visibility.Collapsed;
            Children.Add(Stack(_noDevice, _output, _input, _programCard));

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
            _sound?.LookAtDevices(devices => Later(() => Show(devices)));
            _sound?.Look(programs => Later(() => Show(programs)));
        }

        private void Use(string device) => _sound?.Use(device, done => Later(() =>
        {
            Told(done);
            _devices = null;   // a refusal puts the box back on the device in use
            Look();
        }));

        private void Show(SoundState sound)
        {
            bool any = sound.Device.Length > 0;
            _output.Visibility = Shown(any);
            _noDevice.Visibility = Shown(!any);
            _volume.Show(sound.Percent, sound.Muted);
        }

        private void Show(SoundDevices devices)
        {
            _input.Visibility = Shown(devices.Inputs.Count > 0);
            _inputVolume.Show(devices.InputPercent, devices.InputMuted);
            if (devices.SameAs(_devices) || _outputs.IsDropDownOpen || _inputs.IsDropDownOpen) return;
            _devices = devices;
            Quietly(() =>
            {
                Fill(_outputs, Choices(devices.Outputs), devices.Output);
                Fill(_inputs, Choices(devices.Inputs), devices.Input);
            });
        }

        private static IEnumerable<(string, object)> Choices(IEnumerable<SoundDevice> devices) => devices.Select(device => (BidiText.Isolate(device.Name)!, (object)device.Id));

        private void Show(IReadOnlyList<ProgramSound> programs)
        {
            _programCard.Visibility = Shown(programs.Count > 0);
            var rows = _programs.Children.OfType<PcRow>().ToDictionary(row => (string)row.Tag);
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
                    row = program.Name.Length == 0 ? Set((0xE770, "sound"), "Str_Pc_SystemSounds", control) : SetFor((0xE74C, "window"), program.Name, control);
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
                _mute.SetResourceReference(AutomationProperties.NameProperty, "Str_Tray_Mute");   // its face is a glyph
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
