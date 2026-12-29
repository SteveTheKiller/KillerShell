using System.Windows;
using KillerFamily.Windowing;

// KillerShell's own dialogs at the app's size (Controls/DialogScale.cs). Each asks for it as it opens, so no caller has to
// think of it. A new dialog gets the same two lines. ConfirmDialog and FileDialog do it in the kit.
namespace KillerShell
{
    public partial class EventDetailsDialog
    {
        internal void FitAppSize() => DialogScale.Apply(this);
        public new bool? ShowDialog() { FitAppSize(); return base.ShowDialog(); }
    }

    public partial class FileOpDialog
    {
        internal void FitAppSize() => DialogScale.Apply(this);
        public new bool? ShowDialog() { FitAppSize(); return base.ShowDialog(); }
    }

    public partial class FolderPickerDialog
    {
        // Its list gives way, so it stops at the screen's edge and not at a smaller size.
        internal void FitAppSize() => DialogScale.Apply(this, (FrameworkElement)Content, DialogScale.Of(Owner), shrinks: true);
        public new bool? ShowDialog() { FitAppSize(); return base.ShowDialog(); }
    }

    public partial class MapDriveDialog
    {
        internal void FitAppSize() => DialogScale.Apply(this);
        public new bool? ShowDialog() { FitAppSize(); return base.ShowDialog(); }
    }

    public partial class ProcessDetailsDialog
    {
        internal void FitAppSize() => DialogScale.Apply(this);
        public new bool? ShowDialog() { FitAppSize(); return base.ShowDialog(); }
    }

    public partial class RegistryInputDialog
    {
        internal void FitAppSize() => DialogScale.Apply(this);
        public new bool? ShowDialog() { FitAppSize(); return base.ShowDialog(); }
    }

    public partial class RegistryValueEditDialog
    {
        internal void FitAppSize() => DialogScale.Apply(this);
        public new bool? ShowDialog() { FitAppSize(); return base.ShowDialog(); }
    }

    public partial class RenameDialog
    {
        internal void FitAppSize() => DialogScale.Apply(this);
        public new bool? ShowDialog() { FitAppSize(); return base.ShowDialog(); }
    }

    public partial class RunDialog
    {
        internal void FitAppSize() => DialogScale.Apply(this);
        public new bool? ShowDialog() { FitAppSize(); return base.ShowDialog(); }
    }

    public partial class ServiceDetailsDialog
    {
        internal void FitAppSize() => DialogScale.Apply(this);
        public new bool? ShowDialog() { FitAppSize(); return base.ShowDialog(); }
    }

    public partial class TerminalProfilesDialog
    {
        internal void FitAppSize() => DialogScale.Apply(this);
        public new bool? ShowDialog() { FitAppSize(); return base.ShowDialog(); }
    }
}

namespace KillerShell.Controls
{
    public partial class AppSettingsDialog
    {
        // The size it has, or would have, at 100%.
        private Size _plainSize = Size.Empty;

        /// <summary>Draws the window at the app's size, before it opens and again each time that changes while it is open.</summary>
        internal void FitAppSize(double scale)
        {
            if (_plainSize.IsEmpty) _plainSize = new Size(Width, Height);
            DialogScale.Apply(this, (FrameworkElement)Content, scale, shrinks: true);
            // The kit goes by the size it saw first, and this window can have been dragged to another since.
            double drawn = DialogScale.Drawn(this);
            (Width, Height) = (_plainSize.Width * drawn, _plainSize.Height * drawn);
            if (IsLoaded) WorkAreaFit.Fit(this, keepMargin: false);
        }

        /// <summary>Takes the wheel over the title's wordmark. The main window sizes the app with it (Shell/AppSettings.cs).</summary>
        internal System.Action<System.Windows.Input.MouseWheelEventArgs>? SizeWheel { get; set; }

        private void TitleParts_MouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => SizeWheel?.Invoke(e);

        /// <summary>Keeps the size it was dragged to, and returns what that is at 100%.</summary>
        internal Size TakeSize(Size now)
        {
            double drawn = DialogScale.Drawn(this);
            return _plainSize = new Size(now.Width / drawn, now.Height / drawn);
        }
    }
}
