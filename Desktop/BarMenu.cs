using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using KillerFamily.Controls;

namespace KillerShell.Desktop
{
    /// <summary>The bar's KillerShell button and the card it opens. Everything on the card starts an
    /// ordinary KillerShell window in a process of its own, so nothing it does can hold up the bar.</summary>
    internal sealed class BarMenu : Button
    {
        private ContextMenu? _card;

        internal BarMenu()
        {
            // The shell nearly fills the bar, with two pixels above and below it.
            const double Edge = 2, IconSize = BarWindow.BarHeight - 2 * Edge;
            var icon = new Controls.AppIcon { Width = IconSize, Height = IconSize };
            Controls.DialogChrome.SetTitleIcon(icon);
            Content = icon;
            Width = IconSize + 2 * Edge;
            Padding = new Thickness(0);
            Margin = new Thickness(Edge);
            HorizontalContentAlignment = HorizontalAlignment.Center;
            ToolTip = "KillerShell";
            AutomationProperties.SetName(this, "KillerShell");
            AutomationProperties.SetAutomationId(this, "BarMenu");
            SetResourceReference(StyleProperty, "BarButton");
            Click += (_, _) => Open();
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
            PlaceAboveBar(card);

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

        /// <summary>Eight pixels above the bar and in from the screen's edge. Windows keeps the whole
        /// popup on the screen, its empty shadow margin included, so that margin shrinks to the same
        /// eight pixels on the edge side.</summary>
        private void PlaceAboveBar(ContextMenu card)
        {
            const double Inset = 8;
            card.ApplyTemplate();
            double foot = 0;
            if (card.Template?.FindName("MenuRoot", card) is FrameworkElement root)
            {
                foot = root.Margin.Bottom;
                root.Margin = new Thickness(Inset, root.Margin.Top, root.Margin.Right, foot);
            }
            card.Placement = PlacementMode.Custom;
            card.CustomPopupPlacementCallback = (popup, target, _) =>
            {
                double scale = target.Width / ActualWidth;   // both sizes arrive in screen pixels
                return [new CustomPopupPlacement(new Point(
                    Controls.FlyoutPlacement.ScreenX(-Margin.Left * scale, popup.Width, this),
                    (foot - Margin.Top - Inset) * scale - popup.Height), PopupPrimaryAxis.None)];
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
