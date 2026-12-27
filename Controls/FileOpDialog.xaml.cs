using KillerShell.Controls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using KillerShell.Services;

using KillerShell.Shell;

namespace KillerShell
{
    // Progress + conflict UI for Services/FileOps.
    //
    // The window OWNS the operation: you hand it the work, it runs it on a background thread and
    // returns the result when it closes. That is what keeps the conflict prompt honest - the
    // worker genuinely blocks on the answer, so nothing is copied while the question is on
    // screen, and "apply to the rest" is a real decision rather than a retroactive one.
    //
    // Threading: FileOps runs on a task. Progress is posted (fire and forget, so a slow repaint
    // never throttles the copy); a conflict is Invoked (blocking, because the worker cannot
    // proceed without the answer) and the worker then waits on an event the buttons set.
    public partial class FileOpDialog : Window
    {
        private readonly CancellationTokenSource _cts = new();
        private readonly PauseGate _gate = new();
        private readonly string _opLabelKey;

        // Set once "do this for the rest" is ticked; every later collision answers from here
        // without troubling the user again.
        private ConflictChoice? _applyAll;

        private ConflictChoice _answer = ConflictChoice.Cancel;
        private readonly ManualResetEventSlim _answered = new(false);

        // True once the worker has finished and asked us to close, so OnClosing can tell a real
        // completion apart from the user shutting the window mid-copy.
        private bool _finished;

        public FileOpResult Result { get; private set; } = new FileOpResult();
        internal ArchiveWriteResult ArchiveResult { get; private set; } = new ArchiveWriteResult();

        private FileOpDialog(string opLabelKey)
        {
            InitializeComponent();
            _opLabelKey = opLabelKey;
            try
            {
                var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(
                    new System.Uri("pack://application:,,,/Resources/ksh-icon.ico"),
                    System.Windows.Media.Imaging.BitmapCreateOptions.None,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                TitleIcon.Source = decoder.Frames[0];
            }
            catch { TitleIcon.Visibility = Visibility.Collapsed; }
            DialogFade.Follow(this, RootBorder);
            SourceInitialized += (_, _) => MainWindow.ApplyThemeBorder(this);
            // Replace overwrites the file already there: the danger red, and never what Enter presses.
            KillerFamily.Theming.DangerButton.Paint(ReplaceButton);
            // Esc is Cancel, during the copy and at a conflict alike.
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                Cancel_Click(this, new RoutedEventArgs());
                e.Handled = true;
            };

            OpLabel.Text = TryFindResource(opLabelKey) as string ?? string.Empty;
        }

        // ── Entry points ─────────────────────────────────────────

        /// <summary>Copy or move into a folder. Blocks until the operation ends or is canceled.</summary>
        public static FileOpResult CopyOrMove(Window owner, IEnumerable<string> sources,
                                              string targetDir, bool move)
        {
            var list = new List<string>(sources);
            var dlg = new FileOpDialog(move ? "Str_Fo_Moving" : "Str_Fo_Copying") { Owner = owner };

            dlg.Start(() => FileOps.CopyOrMove(list, targetDir, move,
                                               dlg.AskConflict, dlg.ReportProgress, dlg._cts.Token));
            return dlg.Result;
        }

        /// <summary>Permanent delete. Recycling does not come through here - it is one shell
        /// call with no progress of ours to show (Services/FileOps.cs Recycle).</summary>
        public static FileOpResult Delete(Window owner, IEnumerable<string> paths)
        {
            var list = new List<string>(paths);
            var dlg = new FileOpDialog("Str_Fo_Deleting") { Owner = owner };

            dlg.Start(() => FileOps.Delete(list, dlg.ReportProgress, dlg._cts.Token,
                                           removed: _ => dlg.WaitWhilePaused()));
            return dlg.Result;
        }

        /// <summary>Takes the last file operation back, or does it again (Services/FileUndo.cs).</summary>
        internal static FileOpResult Undo(Window owner, UndoStep step, IRecycleBin bin, bool redo)
        {
            var dlg = new FileOpDialog(Shell.MainWindow.UndoLabelKey(step.Kind, redo)) { Owner = owner };
            // Only moving files back can wait partway. The rest is one request to the Recycle Bin.
            if (step.Changes.All(change => change.Kind != ChangeKind.Moved)) dlg.PauseButton.Visibility = Visibility.Collapsed;
            dlg.Start(() => FileUndo.Run(step, bin, paths => ShellOperation.OnShellThread(() => FileOps.Recycle(paths)),
                                         dlg.ReportProgress, dlg._cts.Token));
            return dlg.Result;
        }

        /// <summary>Runs one whole-archive rewrite behind the same cancellable progress UI used
        /// by ordinary file operations. Closing or canceling the dialog reaches the writer's
        /// token; ArchiveWriter then deletes its temporary file and leaves the original intact.</summary>
        internal static ArchiveWriteResult RewriteArchive(
            Window owner,
            Func<Action<int, int, string>, CancellationToken, ArchiveWriteResult> work,
            string labelKey = "Str_Status_ArchiveWriting")
        {
            var dlg = new FileOpDialog(labelKey) { Owner = owner };
            // The status resource contains the live percentage. The progress bar carries that
            // value here, so use a neutral initial value instead of showing a raw {0} token.
            dlg.OpLabel.Text = string.Format(dlg.OpLabel.Text, "0");
            dlg.PauseButton.Visibility = Visibility.Collapsed;   // a rewrite keeps the archive open throughout
            dlg.StartArchive(() => work(dlg.ReportArchiveProgress, dlg._cts.Token),
                labelKey == "Str_Status_ArchiveExtracting");
            return dlg.ArchiveResult;
        }

        /// <summary>
        /// Runs <paramref name="work"/> on a task and shows the dialog until it finishes.
        /// </summary>
        private void Start(Func<FileOpResult> work)
        {
            // Started from Loaded rather than here: a fast operation would otherwise finish and
            // call Close() before ShowDialog() had run, and ShowDialog on an already-closed
            // window throws. Deferring means the order is always show, then work, then close.
            Loaded += (_, _) => RunWork(work);
            ShowDialog();
        }

        private void RunWork(Func<FileOpResult> work)
        {
            Task.Run(() =>
            {
                FileOpResult r;
                try { using (FileJob.Begin()) r = work(); }
                catch (OperationCanceledException) { r = new FileOpResult { Canceled = true }; }
                catch (Exception ex)
                {
                    r = new FileOpResult();
                    r.Failed.Add((string.Empty, ex.Message));
                }

                Dispatcher.Invoke(() =>
                {
                    Result    = r;
                    _finished = true;
                    Close();
                });
            });
        }

        private void StartArchive(Func<ArchiveWriteResult> work, bool cancelBeforePublication)
        {
            Loaded += (_, _) => Task.Run(() =>
            {
                ArchiveWriteResult r;
                try { r = work(); }
                catch (OperationCanceledException)
                {
                    r = new ArchiveWriteResult { ErrorKey = "Str_Status_ArchiveCanceled" };
                }
                catch (Exception ex)
                {
                    r = new ArchiveWriteResult
                    {
                        ErrorKey = "Str_Status_ArchiveWriteFailed",
                        ErrorDetail = ex.Message,
                    };
                }

                Dispatcher.Invoke(() =>
                {
                    if (cancelBeforePublication && _cts.IsCancellationRequested && r.Ok)
                        r = new ArchiveWriteResult { ErrorKey = "Str_Status_ArchiveCanceled" };
                    ArchiveResult = r;
                    _finished = true;
                    Close();
                });
            });
            ShowDialog();
        }

        // ── Progress (worker thread) ─────────────────────────────

        private void ReportProgress(FileOpProgress p)
        {
            // Snapshot: the worker mutates the same instance as it goes, so posting it directly
            // would let the UI read a half-updated set of numbers.
            string file  = p.CurrentFile;
            int    done  = p.ItemsDone,  total = p.ItemsTotal;
            long   bDone = p.BytesDone, bTotal = p.BytesTotal;

            // BeginInvoke, not Invoke: a copy must never wait on a repaint.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                CurrentFile.Text = file;

                // Bytes are the honest measure when there are bytes to count; a delete has none,
                // so it falls back to the item count.
                double ratio = bTotal > 0 ? (double)bDone / bTotal
                             : total  > 0 ? (double)done  / total
                             : 0;
                ratio = Math.Max(0, Math.Min(1, ratio));

                BarFill.Width = new GridLength(ratio, GridUnitType.Star);
                BarRest.Width = new GridLength(1 - ratio, GridUnitType.Star);

                string fmt = TryFindResource("Str_Fo_OfCount") as string ?? "{0} of {1}";
                CountLabel.Text = string.Format(fmt, done.ToString("N0"), total.ToString("N0"))
                                + (bTotal > 0 ? "   " + Services.BidiText.LeftToRight(Human(bDone) + " / " + Human(bTotal)) : string.Empty);
            }));
            WaitWhilePaused();
        }

        private void WaitWhilePaused()
        {
            if (!_gate.IsPaused) return;
            using (FileJob.Wait()) _gate.WaitWhilePaused(_cts.Token);
        }

        private void Pause_Click(object sender, RoutedEventArgs e)
        {
            _gate.Toggle();
            OpLabel.Text = TryFindResource(_gate.IsPaused ? "Str_Fo_Paused" : _opLabelKey) as string ?? string.Empty;
            PauseButton.SetResourceReference(ContentProperty, _gate.IsPaused ? "Str_Btn_Resume" : "Str_Btn_Pause");
        }

        private void ReportArchiveProgress(int done, int total, string current)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                CurrentFile.Text = current;
                double ratio = total > 0 ? (double)done / total : 0;
                ratio = Math.Max(0, Math.Min(1, ratio));
                BarFill.Width = new GridLength(ratio, GridUnitType.Star);
                BarRest.Width = new GridLength(1 - ratio, GridUnitType.Star);
                string fmt = TryFindResource("Str_Fo_OfCount") as string ?? "{0} of {1}";
                CountLabel.Text = string.Format(fmt, done.ToString("N0"), total.ToString("N0"));
            }));
        }

        // ── Conflict (called ON the worker thread) ───────────────

        private ConflictChoice AskConflict(ConflictInfo info)
        {
            if (_applyAll.HasValue) return _applyAll.Value;
            if (_cts.IsCancellationRequested) return ConflictChoice.Cancel;

            using var waiting = FileJob.Wait();     // nothing is copied while the question is open
            _answered.Reset();
            Dispatcher.Invoke(() => ShowConflict(info));

            _answered.Wait();                       // buttons (or Cancel) set this
            Dispatcher.Invoke(ShowProgress);
            return _answer;
        }

        private void ShowConflict(ConflictInfo info)
        {
            string fmt = TryFindResource("Str_Fo_ConflictTitle") as string ?? "{0} already exists here";
            ConflictTitle.Text = string.Format(fmt, Path.GetFileName(info.TargetPath));

            TargetInfo.Text = Describe(info.TargetPath, info.TargetSize, info.TargetModified, info.IsDirectory);
            SourceInfo.Text = Describe(info.SourcePath, info.SourceSize, info.SourceModified, info.IsDirectory);

            ApplyAll.IsChecked = false;

            ProgressView.Visibility    = Visibility.Collapsed;
            ProgressButtons.Visibility = Visibility.Collapsed;
            ConflictView.Visibility    = Visibility.Visible;
            ConflictButtons.Visibility = Visibility.Visible;
        }

        private void ShowProgress()
        {
            ConflictView.Visibility    = Visibility.Collapsed;
            ConflictButtons.Visibility = Visibility.Collapsed;
            ProgressView.Visibility    = Visibility.Visible;
            ProgressButtons.Visibility = Visibility.Visible;
        }

        private void Answer(ConflictChoice choice)
        {
            if (ApplyAll.IsChecked == true) _applyAll = choice;
            _answer = choice;
            _answered.Set();
        }

        private void Replace_Click(object sender, RoutedEventArgs e)  => Answer(ConflictChoice.Replace);
        private void Skip_Click(object sender, RoutedEventArgs e)     => Answer(ConflictChoice.Skip);
        private void KeepBoth_Click(object sender, RoutedEventArgs e) => Answer(ConflictChoice.KeepBoth);

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            _cts.Cancel();

            // If a conflict is on screen the worker is parked on the event, and canceling the
            // token alone would never wake it - it is not inside a copy loop to notice.
            _answer = ConflictChoice.Cancel;
            _answered.Set();
        }

        // ── Window plumbing ──────────────────────────────────────

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // Closing mid-operation means cancel, not abandon: the worker still owns open file
            // handles. Hold the window until it winds down and closes us itself.
            if (!_finished)
            {
                e.Cancel = true;
                _cts.Cancel();
                _answer = ConflictChoice.Cancel;
                _answered.Set();
                return;
            }

            base.OnClosing(e);
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DialogChrome.Drag(this, e);

        // ── Formatting ───────────────────────────────────────────

        // Each line is marked on its own, so its parts stay in order in a right-to-left window.
        internal static string Describe(string path, long size, DateTime modified, bool isDirectory)
        {
            string details = isDirectory ? "" : Human(size);
            if (modified != default)
                details += (isDirectory ? "" : "   ") + Services.DisplayTime.Minutes(modified);
            string line = Services.BidiText.Isolate(path)!;
            return details.Length == 0 ? line : line + Environment.NewLine + Services.BidiText.LeftToRight(details);
        }

        private static string Human(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            double v = bytes / 1024.0;
            if (v < 1024) return v.ToString("0.#") + " KB";
            v /= 1024;
            if (v < 1024) return v.ToString("0.#") + " MB";
            v /= 1024;
            return v.ToString("0.##") + " GB";
        }
    }
}
