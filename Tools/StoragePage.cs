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
        private readonly PcRow _bin;
        private readonly Button _empty;
        private int _items;

        internal StoragePage()
        {
            _empty = Slow("EmptyBin", "Str_Menu_EmptyBin", 0xE74D, () =>
            {
                if (!Agreed(string.Format(Loc("Str_Dlg_BinEmptyMsg"), _items.ToString("N0")), "Str_Btn_Delete")) return false;
                Run(Bin.Empty, Read, Show);
                return true;
            });
            _empty.IsEnabled = false;   // until the bin has been read
            _bin = Named(new PcRow(0xE74D, "TextBrush", _empty), "Str_Nav_RecycleBin");
            Children.Add(Stack(
                Card(_drives, Buttons(Action("StorageAnalyzer", "Str_Rail_StorageOpen", 0xEB05, () => Analyze()), Action("DiskCleanup", "Str_Pc_DiskCleanup", 0xEA99, () => CleanUp()),
                    WindowsButton("StorageSense", "Str_Pc_StorageSense", 0xE9F5, "storagepolicies"))),
                Card(_bin)));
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
                var row = Called(new PcRow(0xEDA2).Below(Bar(1 - (double)drive.Free / drive.Total)), drive.Name);
                row.Under = string.Format(Loc("Str_Drive_FreeOf"), BidiText.Isolate(StorageAnalysisLogic.FormatSize(drive.Free)), BidiText.Isolate(StorageAnalysisLogic.FormatSize(drive.Total)));
                row.Picture(IconCache.PeriodArt("drive_icon"));
                _drives.Children.Add(row);
            }
            _items = state.Items;
            _bin.Under = string.Concat(BidiText.Isolate(StorageAnalysisLogic.FormatSize(state.Size)));
            _empty.IsEnabled = state.Items > 0;
            BinState.LookAgain();
        }

        /// <summary>The file copy window's bar: two columns, as wide as the parts they stand for.</summary>
        private static Border Bar(double used)
        {
            used = Math.Max(0, Math.Min(1, used));
            var fill = new Border { CornerRadius = new CornerRadius(2) };
            fill.SetResourceReference(Border.BackgroundProperty, "AccentFillBrush");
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
