using System;
using System.Windows;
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
        /// inside the monitor they land on. A window already opening maximized or minimized (a
        /// handed-off program that asked for it, Start with Windows) keeps that state.
        /// </summary>
        private void RestoreWindowBounds()
        {
            if (DemoMode) return;
            if (!SavedWindowBounds.TryParse(Services.ThemeManager.GetSetting(SavedWindowBounds.Setting),
                                            out Rect bounds, out bool maximized)) return;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = bounds.X;
            Top = bounds.Y;
            Width = bounds.Width;
            Height = bounds.Height;
            WorkAreaFit.Fit(this, keepMargin: false);
            if (maximized && WindowState == WindowState.Normal) WindowState = WindowState.Maximized;
        }

        /// <summary>
        /// On close: where this window is, snapped size included (Left, Top and Actual* follow the
        /// snap; RestoreBounds is the size before it), or its ordinary size when maximized.
        /// </summary>
        private void SaveWindowBounds()
        {
            if (DemoMode) return;
            try
            {
                Rect bounds = WindowState == WindowState.Normal
                    ? new Rect(Left, Top, ActualWidth, ActualHeight)
                    : RestoreBounds;
                if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0) return;
                Services.ThemeManager.SetSetting(SavedWindowBounds.Setting,
                    SavedWindowBounds.Format(bounds, WindowState == WindowState.Maximized));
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
