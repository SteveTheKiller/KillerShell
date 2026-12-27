using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using KillerFamily.Windowing;
using KillerShell.Services;

// A new window opens at the size and place of the last one closed, snapped size included, instead
// of the same large default every time. A snapped window, like a maximized one, has square
// corners, so its close button's hover is square too. Partial of MainWindow; the saved value is
// Services/SavedWindowBounds.cs.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        private bool _squareCorners;

        /// <summary>
        /// Before the first show (Chrome.cs SourceInitialized): the last window's bounds, kept
        /// inside the monitor they land on. A handed-off program that asked for a maximized window and
        /// Start with Windows' minimized one set that after this, so restoring them brings them here.
        /// </summary>
        private void RestoreWindowBounds()
        {
            if (DemoMode) return;
            var screens = SavedWindowBounds.ReadScreens(out double oldScale);
            if (!SavedWindowBounds.TryPlace(Services.ThemeManager.GetSetting(SavedWindowBounds.Setting), screens, oldScale,
                                            new Size(MinWidth, MinHeight), out Rect place, out bool maximized)) return;
            WindowStartupLocation = WindowStartupLocation.Manual;
            // In screen pixels, twice: moving onto a monitor with another scale makes Windows resize the window for
            // that scale, and the second call puts back the size that was asked for.
            var hwnd = new WindowInteropHelper(this).Handle;
            for (int pass = 0; pass < 2; pass++)
                SetWindowPos(hwnd, IntPtr.Zero, (int)place.X, (int)place.Y, (int)place.Width, (int)place.Height,
                             SWP_NOZORDER | SWP_NOACTIVATE);
            WorkAreaFit.Fit(this, keepMargin: false);
            if (maximized && WindowState == WindowState.Normal) WindowState = WindowState.Maximized;
        }

        private bool _lastSeenMaximized;   // before it was minimized

        /// <summary>TreePanel.cs OnPropertyChanged calls it for every new state, also before the window is shown.</summary>
        private void NoteWindowState()
        {
            if (WindowState != WindowState.Minimized) _lastSeenMaximized = WindowState == WindowState.Maximized;
        }

        /// <summary>Whether the next window opens maximized: this one is, or would be again once it isn't minimized anymore.</summary>
        internal bool ReopensMaximized => _lastSeenMaximized;

        /// <summary>
        /// On close: where this window is in screen pixels, snapped size included (RestoreBounds is the size
        /// before the snap), or its ordinary size when maximized.
        /// </summary>
        private void SaveWindowBounds()
        {
            if (DemoMode) return;
            try
            {
                Rect pixels;
                if (WindowState == WindowState.Normal)
                {
                    if (!GetWindowRect(new WindowInteropHelper(this).Handle, out RECT now)) return;
                    pixels = new Rect(now.left, now.top, Math.Max(0, now.right - now.left), Math.Max(0, now.bottom - now.top));
                }
                else
                {
                    if (RestoreBounds.IsEmpty) return;
                    var dpi = VisualTreeHelper.GetDpi(this);
                    pixels = Rect.Transform(RestoreBounds, new Matrix(dpi.DpiScaleX, 0, 0, dpi.DpiScaleY, 0, 0));
                }
                if (pixels.Width <= 0 || pixels.Height <= 0) return;
                Services.ThemeManager.SetSetting(SavedWindowBounds.Setting,
                    SavedWindowBounds.Format(pixels, SavedWindowBounds.ReadScreens(out _), ReopensMaximized));
            }
            catch { /* a window size is never worth a failed close */ }
        }

        /// <summary>
        /// Windows draws a maximized or snapped window square. A snapped window is Normal but fills
        /// the work area's height flush against one side. Compared in device pixels against the
        /// monitor, as KillerNotes does: the old RestoreBounds-versus-Left/Top test in DIPs drifted
        /// on mixed-DPI monitors, called a floating window snapped, and squared it, and a square
        /// window gets no Windows 11 drop shadow.
        /// </summary>
        private bool IsSnapped() => IsSnapped(out _);

        /// <param name="fillsScreen">Snapped to the whole work area, which gets no edge.</param>
        private bool IsSnapped(out bool fillsScreen)
        {
            fillsScreen = false;
            return IsLoaded && Controls.DwmChrome.IsSnapped(this, out fillsScreen);
        }

        private bool _snappedFillsScreen;

        /// <summary>Square window corners and close hover while maximized or snapped, rounded otherwise.
        /// Also re-checks the window edge, since a snap changes it without a state change.</summary>
        private void SyncWindowCorners(bool force = false)
        {
            bool square = WindowState == WindowState.Maximized | IsSnapped(out bool fillsScreen);
            if (!force && square == _squareCorners && fillsScreen == _snappedFillsScreen) return;
            _squareCorners = square;
            _snappedFillsScreen = fillsScreen;
            ApplyWindowCorners(this, rounded: !square && WindowState == WindowState.Normal);
            SyncElevationHaloCorners();   // Elevation.cs - the admin ring squares with the window
            SyncWindowEdge();             // Chrome.Extras.cs
            if (CloseBtn == null) return;
            if (square) CloseBtn.Resources["CaptionCloseCornerRadius"] = new CornerRadius(0);
            else CloseBtn.Resources.Remove("CaptionCloseCornerRadius");
        }
    }
}
