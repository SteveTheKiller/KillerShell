using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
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

        public static readonly DependencyProperty FirstTabOpenProperty = DependencyProperty.Register(
            nameof(FirstTabOpen), typeof(bool), typeof(PcSettingsDialog), new PropertyMetadata(true));
        /// <summary>The pane's corner is square under the first tab, which runs down into its side.</summary>
        public bool FirstTabOpen => (bool)GetValue(FirstTabOpenProperty);

        private void BuildTabs()
        {
            RadioButton? before = null;
            foreach (var page in Settings.Pages)
            {
                var tab = new RadioButton { GroupName = "PcSettingsTabs", Style = (Style)FindResource("SettingsTab"), MinWidth = 0 };
                tab.SetResourceReference(ContentControl.ContentProperty, page.NameKey);
                tab.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, page.NameKey);
                AppSettingsDialog.SetTabGlyph(tab, ((char)page.Glyph).ToString());
                string id = page.Id;
                tab.Checked += (_, _) =>
                {
                    SetValue(FirstTabOpenProperty, Settings.Pages[0].Id == id);
                    Settings.Open(id);
                };
                SettingsTabs.Children.Add(tab);
                // Each tab's Tag is the tab after it, which drops this one's divider while it is open.
                if (before != null) before.Tag = tab;
                before = tab;
            }
            // Where each tab's foot curves into the pane. The first stands on the pane's side and has no curve there.
            foreach (RadioButton tab in SettingsTabs.Children)
            {
                tab.ApplyTemplate();
                var face = (TabSurfaceBorder)tab.Template.FindName("Face", tab);
                face.FootEdge = SettingsPane;
                face.FootShade = TabsShadow;
                face.FlareLeft = tab != SettingsTabs.Children[0];
            }
            Settings.PageChanged += ShowTab;
            ShowTab();
        }

        private void ShowTab()
        {
            for (int i = 0; i < Settings.Pages.Count; i++)
                if (Settings.Pages[i] == Settings.Page) ((RadioButton)SettingsTabs.Children[i]).IsChecked = true;
        }

        // The window is never narrower than its row of tabs, whose names are longer in some languages.
        private void FitTabs()
        {
            SettingsTabs.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double edges = ActualWidth > 0 ? ActualWidth - SettingsPane.ActualWidth : 48;
            MinWidth = Math.Max(640, Math.Ceiling(SettingsTabs.DesiredSize.Width + edges));
            if (Width < MinWidth) Width = MinWidth;
        }

        private void Windows_Click(object sender, RoutedEventArgs e) => ShellOpen.Open("ms-settings:" + Settings.Page.WindowsPage);

        internal PcSettingsDialog()
        {
            InitializeComponent();
            if (!DialogChrome.SetTitleIcon(TitleIcon)) TitleIcon.Visibility = Visibility.Collapsed;
            BuildTabs();
            Body.Child = Settings;
            ContentRendered += (_, _) => FitTabs();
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
            Settings.Relocalize();
            Dispatcher.BeginInvoke(new Action(FitTabs), System.Windows.Threading.DispatcherPriority.Loaded);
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
