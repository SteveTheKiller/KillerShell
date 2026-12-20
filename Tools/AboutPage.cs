using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Desktop;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>What this PC is, to read and copy, and its name, to change.</summary>
    internal sealed class AboutPage : PcPage
    {
        /// <summary>Where the facts come from, and what renames and restarts the PC. Tests put their own here.</summary>
        internal static Func<PcInfo> Source { get; set; } = PcInfo.Read;
        internal static Func<string, bool> Rename { get; set; } = PcInfo.Rename;
        internal static Action Restart { get; set; } = () => Power.Do(PowerAction.Restart);

        private readonly TextBox _name = Field("PcName"), _windows = Value(""), _processor = Value(""), _memory = Value(""), _graphics = Value("");
        private readonly Button _rename;
        private readonly TextBlock _waiting = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1, 4, 0, 0) };
        private readonly StackPanel _waitingRow = new();
        private PcInfo? _shown;

        internal AboutPage()
        {
            _name.MaxLength = 15;
            _name.FlowDirection = FlowDirection.LeftToRight;
            _rename = Action("RenamePc", "Str_Btn_Rename", () => { string name = _name.Text.Trim(); Run(() => Rename(name), () => Source(), Show); });
            _rename.IsEnabled = false;
            _name.TextChanged += (_, _) => _rename.IsEnabled = PcInfo.IsName(_name.Text.Trim()) && !string.Equals(_name.Text.Trim(), _shown?.NextName, StringComparison.OrdinalIgnoreCase);
            _waiting.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _waitingRow.Children.Add(_waiting);
            _waitingRow.Children.Add(Buttons(Action("RestartPc", "Str_Launcher_Restart", () => { if (Agreed(Loc("Str_Pc_RestartAsk"), "Str_Launcher_Restart")) Restart(); })));
            _waitingRow.Visibility = Visibility.Collapsed;

            var all = new StackPanel();
            all.Children.Add(Section(null, Row("Str_Pc_PcName", _name), Buttons(_rename), _waitingRow));
            all.Children.Add(Section(null, NamedRow("Windows", _windows), Row("Str_Pc_Processor", _processor), Row("Str_Col_ProcMemory", _memory), Row("Str_Pc_Graphics", _graphics),
                Buttons(Action("CopyPcInfo", "Str_Card_Copy", Copy), WindowsButton("Accounts", "Str_Pc_Accounts", "yourinfo"))));
            Children.Add(all);
        }

        internal override string Id => "about";
        internal override string NameKey => "Str_Pc_About";
        internal override int Glyph => 0xE946;
        internal override string WindowsPage => "about";

        internal override void Refresh() => Run(() => true, () => Source(), Show);

        private void Show(PcInfo info)
        {
            bool typing = _shown != null && _name.Text != _shown.NextName && info.NextName == _shown.NextName;   // so a name being typed stays
            _shown = info;
            if (!typing) _name.Text = info.NextName;
            (_windows.Text, _processor.Text, _memory.Text, _graphics.Text) = (info.Windows, info.Processor, info.Memory, info.Graphics);
            bool waiting = !string.Equals(info.Name, info.NextName, StringComparison.OrdinalIgnoreCase);
            _waitingRow.Visibility = Shown(waiting);
            _waiting.Text = waiting ? string.Format(Loc("Str_Pc_NameWaiting"), BidiText.Isolate(info.NextName)) : "";
        }

        private void Copy()
        {
            if (_shown is not { } pc) return;
            string text = string.Join(Environment.NewLine, new[] { pc.Name, pc.Windows, pc.Processor, pc.Memory, pc.Graphics }.Where(line => line.Length > 0));
            try { Clipboard.SetText(text); }
            catch (System.Runtime.InteropServices.ExternalException) { /* another program has the clipboard open */ }
        }
    }
}
