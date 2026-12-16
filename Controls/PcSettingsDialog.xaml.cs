using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using KillerShell.Services;
using KillerShell.Tools;

namespace KillerShell.Controls
{
    /// <summary>The window PC Settings opens in. It holds the pages and a status line.</summary>
    public partial class PcSettingsDialog : Window
    {
        internal PcSettingsControl Settings { get; } = new();

        /// <summary>What the status line says.</summary>
        internal string Message => Status.Text;

        internal PcSettingsDialog()
        {
            InitializeComponent();
            Relocalize();
            Body.Child = Settings;
            Settings.ReportStatus = key => Status.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, key);
            SourceInitialized += (_, _) =>
            {
                Shell.MainWindow.ApplyThemeBorder(this);
                KillerFamily.Windowing.WorkAreaFit.Fit(this);
            };
            Closed += (_, _) => Settings.Shutdown();
        }

        internal void Relocalize()
        {
            Caption.Content = DialogChrome.Wordmark(Shell.MainWindow.LocStatic("Str_TabTitle_PcSettings"));
            Settings.Relocalize();
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (HitTestEdge(e.GetPosition(this)) != 0) return;
            e.Handled = true;
            DialogChrome.Drag(this, e);
        }

        // Edge resize by hand, as FileDialog does it: a layered window has no frame of its own to drag.
        private const double ResizeGrabInside = 4;

        private int HitTestEdge(Point p)
        {
            Thickness halo = RootBorder.Margin;
            bool left = p.X <= halo.Left + ResizeGrabInside, right = p.X >= ActualWidth - halo.Right - ResizeGrabInside;
            bool top = p.Y <= halo.Top + ResizeGrabInside, bottom = p.Y >= ActualHeight - halo.Bottom - ResizeGrabInside;
            // WM_NCLBUTTONDOWN's hit codes.
            if (top) return left ? 13 : right ? 14 : 12;
            if (bottom) return left ? 16 : right ? 17 : 15;
            return left ? 10 : right ? 11 : 0;
        }

        private void Resize_MouseMove(object sender, MouseEventArgs e) => Cursor = HitTestEdge(e.GetPosition(this)) switch
        {
            10 or 11 => Cursors.SizeWE,
            12 or 15 => Cursors.SizeNS,
            13 or 17 => Cursors.SizeNWSE,
            14 or 16 => Cursors.SizeNESW,
            _ => Cursors.Arrow,
        };

        private void Resize_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState != MouseButtonState.Pressed || Mouse.LeftButton != MouseButtonState.Pressed) return;
            int edge = HitTestEdge(e.GetPosition(this));
            if (edge == 0) return;
            e.Handled = true;
            SendMessage(new WindowInteropHelper(this).Handle, 0x00A1, new IntPtr(edge), IntPtr.Zero);
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }
}
