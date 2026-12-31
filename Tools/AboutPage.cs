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
        private readonly PcRow _nameRow, _waiting;
        private PcInfo? _shown;

        internal AboutPage()
        {
            _name.MaxLength = 15;
            _name.FlowDirection = FlowDirection.LeftToRight;
            _rename = Action("RenamePc", "Str_Btn_Rename", 0xE8AC, () => { string name = _name.Text.Trim(); Run(() => Rename(name), () => Source(), Show); }, main: true);
            _rename.IsEnabled = false;
            _name.TextChanged += (_, _) => _rename.IsEnabled = PcInfo.IsName(_name.Text.Trim()) && !string.Equals(_name.Text.Trim(), _shown?.NextName, StringComparison.OrdinalIgnoreCase);
            _waiting = new PcRow((0xE777, "restart"), "PrimaryBrush", Action("RestartPc", "Str_Launcher_Restart", (0xE777, "restart"), () => { if (Agreed(Loc("Str_Pc_RestartAsk"), "Str_Launcher_Restart")) Restart(); })) { Visibility = Visibility.Collapsed };
            _nameRow = Set(0xE977, "Str_Pc_PcName", With(_name, _rename));

            Children.Add(Stack(Card(_nameRow, _waiting),
                Card(FactFor(0xE8A9, "Windows", _windows), Fact(0xE950, "Str_Pc_Processor", _processor), Fact(0xE964, "Str_Col_ProcMemory", _memory), Fact(0xE7F4, "Str_Pc_Graphics", _graphics),
                    Buttons(Action("CopyPcInfo", "Str_Card_Copy", 0xE8C8, Copy), WindowsButton("Accounts", "Str_Pc_Accounts", 0xE77B, "yourinfo")))));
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
            _waiting.Visibility = Shown(waiting);
            _waiting.Title.Text = waiting ? string.Format(Loc("Str_Pc_NameWaiting"), BidiText.Isolate(info.NextName)) : "";
            _nameRow.Picture(IconCache.PeriodArt("my_pc_icon"));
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
