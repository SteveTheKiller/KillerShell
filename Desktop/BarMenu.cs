using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerFamily.Controls;

namespace KillerShell.Desktop
{
    /// <summary>The bar's KillerShell button and the card it opens. Everything on the card starts an
    /// ordinary KillerShell window in a process of its own, so nothing it does can hold up the bar.</summary>
    internal sealed class BarMenu : Button
    {
        private static readonly BitmapSource Art = Artwork();

        private readonly Controls.AppIcon _icon = new() { Source = Art };
        private BarShape _shape = null!;
        private ContextMenu? _card;

        internal BarMenu()
        {
            Content = _icon;
            Padding = new Thickness(0);
            Margin = new Thickness(1);
            HorizontalContentAlignment = HorizontalAlignment.Center;
            ToolTip = "KillerShell";
            AutomationProperties.SetName(this, "KillerShell");
            AutomationProperties.SetAutomationId(this, "BarMenu");
            SetResourceReference(StyleProperty, "BarButton");
            Click += (_, _) => Open();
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
        private static BitmapSource Artwork()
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

        private void Open()
        {
            if (_card is { IsOpen: true }) return;
            var card = CardBuilder.Menu();
            bool used = false;
            CardTile Window(int glyph, string key, string arguments)
                => new(char.ConvertFromUtf32(glyph), Text(key), null, () => { used = true; Start("--new-window " + arguments); });
            card.Items.Add(CardBuilder.Header("KillerShell"));
            card.Items.Add(CardBuilder.Slot(CardBuilder.TileStrip(card, "KillerShell", 3,
            [
                Window(0xE78B, "Str_Sys_NewWindow", ""),
                Window(0xE756, "Str_Ks_ScopeTerminal", "--shell powershell"),
                Window(0xE9D9, "Str_TabTitle_Processes", "--processes"),
                Window(0xE713, "Str_Sys_Settings", "--settings"),
                new CardTile(char.ConvertFromUtf32(0xE71D), Text("Str_Taskbar_WindowsStart"), null, () => { used = true; DesktopNative.PressWindowsKey(); }),
            ]), new Thickness(0)));
            card.PlacementTarget = this;
            PlaceBesideBar(card);

            // The card is the one thing here that takes the focus. Arrows and Escape need it, and it is
            // how Windows tells the card that a click landed somewhere else.
            IntPtr before = DesktopNative.GetForegroundWindow();
            IntPtr bar = ((System.Windows.Interop.HwndSource)PresentationSource.FromVisual(this)).Handle;
            card.Closed += (_, _) =>
            {
                _card = null;
                // A tile runs just after its card closes. What it opens takes the focus itself, and
                // only a window started from the one in front is allowed to.
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    if (!used && DesktopNative.GetForegroundWindow() == bar) DesktopNative.SetForegroundWindow(before);
                }));
            };
            _card = card;
            DesktopNative.SetForegroundWindow(bar);
            card.IsOpen = true;
        }

        /// <summary>Eight pixels off the bar and in from the end of it the button is at. Windows keeps the
        /// whole popup on the screen, its empty shadow margin included, so that margin shrinks to the same
        /// eight pixels at the bar's end.</summary>
        private void PlaceBesideBar(ContextMenu card)
        {
            const double Inset = 8;
            card.ApplyTemplate();
            var halo = new Thickness();
            if (card.Template?.FindName("MenuRoot", card) is FrameworkElement root)
            {
                halo = root.Margin;
                if (_shape.Upright) halo.Top = Inset;
                else halo.Left = Inset;
                root.Margin = halo;
            }
            card.HorizontalOffset = card.VerticalOffset = 0;   // the style's own are for a menu at the mouse
            card.Placement = PlacementMode.Custom;
            card.CustomPopupPlacementCallback = (popup, target, _) =>
            {
                double scale = target.Width / ActualWidth;   // both sizes arrive in screen pixels
                bool mirrored = FlowDirection == FlowDirection.RightToLeft;
                double haloLeft = mirrored ? halo.Right : halo.Left, haloRight = mirrored ? halo.Left : halo.Right;
                // Where the popup's corner goes, measured from the button's own top left corner.
                // The button stays in the middle of a bar that has grown a row, so the way out of the bar is longer.
                var bar = Window.GetWindow(this)!;
                double gap = Inset + (_shape.Upright ? bar.ActualWidth - ActualWidth : bar.ActualHeight - ActualHeight) / 2;
                double x = _shape.Edge == BarEdge.Left ? target.Width + (gap - haloLeft) * scale
                         : _shape.Edge == BarEdge.Right ? (haloRight - gap) * scale - popup.Width
                         : mirrored ? target.Width + Margin.Left * scale - popup.Width : -Margin.Left * scale;
                double y = _shape.Edge == BarEdge.Top ? target.Height + (gap - halo.Top) * scale
                         : _shape.Edge == BarEdge.Bottom ? (halo.Bottom - gap) * scale - popup.Height
                         : -Margin.Top * scale;
                // WPF measures a mirrored button's offset from its top right corner (FlyoutPlacement.ScreenX).
                return [new CustomPopupPlacement(new Point(mirrored ? x - target.Width : x, y), PopupPrimaryAxis.None)];
            };
        }

        private static string Text(string key) => Shell.MainWindow.LocStatic(key);

        private static void Start(string arguments)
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
