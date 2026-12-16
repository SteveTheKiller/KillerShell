using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerShell.Desktop
{
    /// <summary>The bar's KillerShell button, which opens the KillerShell menu (Launcher.cs). A KillerShell window
    /// opened from there is a process of its own, so nothing it does can hold up the bar.</summary>
    internal sealed class BarMenu : Button
    {
        private static readonly BitmapSource Art = Artwork();

        private readonly Controls.AppIcon _icon = new() { Source = Art };
        private readonly Launcher _launcher;
        private BarShape _shape = null!;

        /// <param name="launcher">The menu. Every bar opens the same one.</param>
        internal BarMenu(Launcher launcher)
        {
            _launcher = launcher;
            Content = _icon;
            Padding = new Thickness(0);
            Margin = new Thickness(1);
            HorizontalContentAlignment = HorizontalAlignment.Center;
            ToolTip = "KillerShell";
            AutomationProperties.SetName(this, "KillerShell");
            AutomationProperties.SetAutomationId(this, "BarMenu");
            SetResourceReference(StyleProperty, "BarButton");
            Click += (_, _) => Toggle();
        }

        /// <summary>The shell fills the bar at every size, one pixel in from its edges.</summary>
        internal BarShape Shape
        {
            set
            {
                _shape = value;
                _icon.Width = _icon.Height = Width = Height = value.Size - 2;
            }
        }

        /// <summary>The app's artwork without the empty margin its file has around it, which left the
        /// shell a fifth shorter than the bar.</summary>
        internal static BitmapSource Artwork()
        {
            var whole = new FormatConvertedBitmap(
                BitmapFrame.Create(new Uri("pack://application:,,,/Resources/app-icon-master.png"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad),
                PixelFormats.Bgra32, null, 0);
            int width = whole.PixelWidth, height = whole.PixelHeight, left = width, top = height, right = -1, bottom = -1;
            var pixels = new byte[width * height * 4];
            whole.CopyPixels(pixels, width * 4, 0);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    if (pixels[(y * width + x) * 4 + 3] < 25) continue;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = y;
                }
            var shell = new CroppedBitmap(whole, new Int32Rect(left, top, right - left + 1, bottom - top + 1));
            shell.Freeze();
            return shell;
        }

        /// <summary>Opens the menu as a click does, or puts it away again.</summary>
        internal void Toggle() => _launcher.Toggle(this, _shape);

        /// <summary>Opens a page of KillerShell's own PC Settings tab.</summary>
        internal static void OpenPcSettings(string page) => Start("--new-window " + Shell.MainWindow.PcSettingsFlag + ":" + page);

        internal static void Start(string arguments)
        {
            try
            {
                using var current = Process.GetCurrentProcess();
                using var started = Process.Start(new ProcessStartInfo(current.MainModule!.FileName, arguments.Trim())
                {
                    UseShellExecute = false,
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                });
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { /* the exe is being replaced */ }
        }
    }
}
