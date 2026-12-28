using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace KillerShell.Controls
{
    /// <summary>
    /// Settings, opened by Ctrl+, or the gear under Theme on the rail. For KillerShell's own settings the window holds
    /// the controls and nothing else: Shell/AppSettings.cs fills them and acts on every click, because those
    /// settings belong to the main window. The tabs are in AppSettingsDialog.Sidebar.cs, the search in AppSettingsDialog.Search.cs.
    /// </summary>
    public partial class AppSettingsDialog : Window
    {
        public AppSettingsDialog()
        {
            InitializeComponent();
            DialogFade.Follow(this, RootBorder);
            if (!DialogChrome.SetTitleIcon(TitleIcon)) TitleIcon.Visibility = Visibility.Collapsed;
            BuildSidebar();
            SourceInitialized += (_, _) =>
            {
                Shell.MainWindow.ApplyThemeBorder(this);
                KillerFamily.Windowing.WorkAreaFit.Fit(this, keepMargin: !HasOwnSize && !_tight);
            };
            KillerFamily.Theming.DangerButton.Paint(ClearDataButton);
            // Ctrl+, closes the window it opened. Esc is the Close button's, so an open list can take it first.
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.OemComma || Keyboard.Modifiers != ModifierKeys.Control) return;
                Close();
                e.Handled = true;
            };
            // The red is copied out of the theme, so it is taken again from the new one.
            Action themed = () => Dispatcher.BeginInvoke(new Action(() => KillerFamily.Theming.DangerButton.Paint(ClearDataButton)));
            Services.ThemeManager.ThemeChanged += themed;
            Closed += (_, _) => Services.ThemeManager.ThemeChanged -= themed;
        }

        /// <summary>The icon in front of a tab's name.</summary>
        public static readonly DependencyProperty TabGlyphProperty = DependencyProperty.RegisterAttached(
            "TabGlyph", typeof(string), typeof(AppSettingsDialog), new PropertyMetadata(""));
        public static string GetTabGlyph(DependencyObject tab) => (string)tab.GetValue(TabGlyphProperty);
        public static void SetTabGlyph(DependencyObject tab, string value) => tab.SetValue(TabGlyphProperty, value);

        /// <summary>The kit's drawn icon in front of a box's name, where the icon font may have none. Such a box has no TabGlyph.</summary>
        public static readonly DependencyProperty TabDrawingProperty = DependencyProperty.RegisterAttached(
            "TabDrawing", typeof(KillerFamily.Controls.IconDrawing), typeof(AppSettingsDialog), new PropertyMetadata(KillerFamily.Controls.IconDrawing.None));
        public static KillerFamily.Controls.IconDrawing GetTabDrawing(DependencyObject box) => (KillerFamily.Controls.IconDrawing)box.GetValue(TabDrawingProperty);
        public static void SetTabDrawing(DependencyObject box, KillerFamily.Controls.IconDrawing value) => box.SetValue(TabDrawingProperty, value);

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
            double drawn = KillerFamily.Windowing.DialogScale.Drawn(this);   // the halo grows with the app's size
            bool left = p.X <= (halo.Left + ResizeGrabInside) * drawn, right = p.X >= ActualWidth - (halo.Right + ResizeGrabInside) * drawn;
            bool top = p.Y <= (halo.Top + ResizeGrabInside) * drawn, bottom = p.Y >= ActualHeight - (halo.Bottom + ResizeGrabInside) * drawn;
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
            var before = RenderSize;
            SendMessage(new WindowInteropHelper(this).Handle, 0x00A1, new IntPtr(edge), IntPtr.Zero);   // back once the edge is let go
            if (RenderSize != before) SizedByHand?.Invoke();
        }

        /// <summary>Called when an edge was dragged.</summary>
        internal Action? SizedByHand { get; set; }

        /// <summary>It opens with a size it was given before, and not its usual one.</summary>
        internal bool HasOwnSize { get; set; }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }
}
