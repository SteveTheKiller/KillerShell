using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;

namespace KillerShell.Shell
{
    // APP-OWNED: the icon rows of Settings: Killer icons or Windows' own for files and folders, and the color of the Killer ones. Every
    // window shows what is saved, so a change goes to the others by message, as a theme does (SharedTheme.cs). The KillerShell desktop
    // watches the settings itself.
    public partial class MainWindow
    {
        private static readonly uint WM_KS_FOLDERCOLOR = RegisterWindowMessage("KillerShell_FolderColorChanged");

        internal void WireIconRow(Controls.AppSettingsDialog dlg) => OnChoice(dlg.KillerIconsBox, on =>
        {
            if (on == KillerIcons.Enabled) return;
            KillerIcons.Set(on);
            ShowIconChoice(dlg);
            ShowNewIcons();
        });

        /// <summary>Which icons are chosen. Windows' own have no color to pick.</summary>
        private static void ShowIconChoice(Controls.AppSettingsDialog dlg)
        {
            dlg.KillerIconsBox.IsChecked = KillerIcons.Enabled;
            dlg.FolderColorRows.IsEnabled = KillerIcons.Enabled;
            dlg.FolderColorRows.Opacity = KillerIcons.Enabled ? 1 : 0.4;   // as the family's buttons gray
        }

        internal void ShowFolderColors(Controls.AppSettingsDialog dlg)
        {
            ShowIconChoice(dlg);
            dlg.FolderColorRows.Visibility = Shown(!FlatChrome);   // 98SE has its own folders
            dlg.FolderColorDots.Children.Clear();
            foreach (var (name, top, bottom) in FolderColors.All)
            {
                var fill = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top), (Color)ColorConverter.ConvertFromString(bottom), 90);
                fill.Freeze();
                var dot = new AccentDot
                {
                    Style = (Style)dlg.FindResource("CardSwatch"),
                    Background = fill,
                    Tag = name == FolderColors.Current ? "on" : null,
                    ToolTip = Loc("Str_Color_" + name),
                };
                AutomationProperties.SetName(dot, Loc("Str_Color_" + name));
                AutomationProperties.SetHelpText(dot, Loc("Str_Settings_FolderColor"));
                dot.Click += (_, _) =>
                {
                    App.SetSetting(FolderColors.Setting, name);
                    FolderColorChanged();
                    ShowFolderSamples(dlg);
                    foreach (AccentDot other in dlg.FolderColorDots.Children) other.Tag = other == dot ? "on" : null;
                };
                dlg.FolderColorDots.Children.Add(dot);
            }
            ShowFolderSamples(dlg);
        }

        /// <summary>A few folders and files in the color picked, so it can be judged without leaving the window.</summary>
        private static void ShowFolderSamples(Controls.AppSettingsDialog dlg)
        {
            dlg.FolderColorSamples.Children.Clear();
            foreach (string name in new[] { "folder_icon", "documents_folder_icon", "pictures_folder_icon", "text_document_icon", "script_document_icon" })
            {
                var sample = new Image { Source = IconCache.Art(name, 32), Width = 32, Height = 32, Margin = new Thickness(0, 0, 8, 0) };
                RenderOptions.SetBitmapScalingMode(sample, BitmapScalingMode.HighQuality);
                dlg.FolderColorSamples.Children.Add(sample);
            }
        }

        private void FolderColorChanged()
        {
            if (IconsRefreshed()) ShowNewIcons();
        }

        /// <summary>Reads the choice and the color again. Both are read, whatever the first one says.</summary>
        private static bool IconsRefreshed() => FolderColors.Refresh() | KillerIcons.Refresh();

        /// <summary>Repaints this window and tells the others.</summary>
        private void ShowNewIcons()
        {
            RepaintIcons();
            PostMessage(AllTopLevelWindows, WM_KS_FOLDERCOLOR, new IntPtr(Process.GetCurrentProcess().Id), IntPtr.Zero);
        }

        /// <summary>Another window changed the choice or the color.</summary>
        internal void FolderColorArrived()
        {
            if (!IconsRefreshed()) return;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(RepaintIcons));
            if (_appSettings is { } dlg) ShowFolderColors(dlg);
        }
    }
}
