using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Desktop;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>A drive and how full it is.</summary>
    internal sealed record DriveSpace(string Name, long Free, long Total);

    /// <summary>How full each drive is, the Recycle Bin, and the tools that make room.</summary>
    internal sealed class StoragePage : PcPage
    {
        /// <summary>Where the drives and the bin come from, and what starts a tool. Tests put their own here.</summary>
        internal static Func<IReadOnlyList<DriveSpace>> Drives { get; set; } = ReadDrives;
        internal static IRecycleBin Bin { get; set; } = new RecycleBin();
        internal static Action Analyze { get; set; } = () => BarMenu.Start("--new-window --storage");
        internal static Action CleanUp { get; set; } = () =>
        {
            try { using var started = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cleanmgr.exe")) { UseShellExecute = true }); }
            catch (Win32Exception) { /* taken out of this copy of Windows */ }
        };

        private sealed record State(IReadOnlyList<DriveSpace> Drives, int Items, long Size);

        private readonly StackPanel _drives = new();
        private readonly TextBlock _binSize = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _empty;
        private int _items;

        internal StoragePage()
        {
            _binSize.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _empty = Action("EmptyBin", "Str_Menu_EmptyBin", () =>
            {
                if (Agreed(string.Format(Loc("Str_Dlg_BinEmptyMsg"), _items.ToString("N0")), "Str_Btn_Delete")) Run(Bin.Empty, Read, Show);
            });
            _empty.IsEnabled = false;   // until the bin has been read
            var all = new StackPanel();
            all.Children.Add(Section(null, _drives,
                Buttons(Action("StorageAnalyzer", "Str_Rail_StorageOpen", () => Analyze()), Action("DiskCleanup", "Str_Pc_DiskCleanup", () => CleanUp()),
                    WindowsButton("StorageSense", "Str_Pc_StorageSense", "storagepolicies"))));
            all.Children.Add(Section("Str_Nav_RecycleBin", Row("Str_StRpt_Size", _binSize), Buttons(_empty)));
            Children.Add(all);
        }

        internal override string Id => "storage";
        internal override string NameKey => "Str_Pc_Storage";
        internal override int Glyph => 0xEDA2;
        internal override string WindowsPage => "storagesense";

        internal override void Refresh() => Run(() => true, Read, Show);

        private static State Read()
        {
            IReadOnlyList<BinItem> bin;
            try { bin = Bin.List(); }
            catch (IOException) { bin = []; }
            return new(Drives(), bin.Count, bin.Sum(item => item.Size));
        }

        private static IReadOnlyList<DriveSpace> ReadDrives()
        {
            var found = new List<DriveSpace>();
            foreach (var drive in DriveInfo.GetDrives())
                try
                {
                    if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable) || !drive.IsReady || drive.TotalSize <= 0) continue;
                    string letter = drive.Name.TrimEnd('\\');
                    found.Add(new(drive.VolumeLabel.Length > 0 ? $"{drive.VolumeLabel} ({letter})" : letter, drive.TotalFreeSpace, drive.TotalSize));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* taken out, or locked */ }
            return found;
        }

        private void Show(State state)
        {
            _drives.Children.Clear();
            foreach (var drive in state.Drives)
            {
                var room = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var free = new TextBlock
                {
                    FontSize = 12, Margin = new Thickness(0, 0, 0, 4),
                    Text = string.Format(Loc("Str_Drive_FreeOf"), BidiText.Isolate(StorageAnalysisLogic.FormatSize(drive.Free)), BidiText.Isolate(StorageAnalysisLogic.FormatSize(drive.Total))),
                };
                free.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                room.Children.Add(free);
                room.Children.Add(Bar(1 - (double)drive.Free / drive.Total));
                _drives.Children.Add(NamedRow(drive.Name, room));
            }
            _items = state.Items;
            _binSize.Text = StorageAnalysisLogic.FormatSize(state.Size);
            _empty.IsEnabled = state.Items > 0;
        }

        /// <summary>The file copy window's bar: two columns, as wide as the parts they stand for.</summary>
        private static Border Bar(double used)
        {
            used = Math.Max(0, Math.Min(1, used));
            var fill = new Border { CornerRadius = new CornerRadius(2) };
            fill.SetResourceReference(Border.BackgroundProperty, "PrimaryBrush");
            var parts = new Grid();
            parts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(used, GridUnitType.Star) });
            parts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - used, GridUnitType.Star) });
            parts.Children.Add(fill);
            var bar = new Border { Height = 8, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Child = parts };
            bar.SetResourceReference(Border.BackgroundProperty, "PaneBrush");
            bar.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
            return bar;
        }
    }
}
