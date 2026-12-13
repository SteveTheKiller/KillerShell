using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;

namespace KillerShell.Shell
{
    // The network as listings, and drive letters for shares. Partial of MainWindow.
    //
    // Network lists the saved places and the computers, and a computer lists its shares. Neither is a folder, so both travel the
    // way This PC does (Browse.cs). A share is a real folder, but deleting or renaming one is refused for the same reason as for
    // a drive (FileOps.IsWhole).
    public partial class MainWindow
    {
        /// <summary>The network this window works with. Tests put a made-up one here.</summary>
        internal static INetwork Network { get; set; } = new WindowsNetwork();

        internal const string NetworkPlace = NetworkPlaces.GroupPath;

        internal static bool IsNetwork(string? path) => string.Equals(path, NetworkPlace, StringComparison.Ordinal);

        /// <summary>A place that can be listed but is not a folder on disk: a saved place of its own, or a computer.</summary>
        internal static bool IsListingOnly(string? path) => IsPlaceSentinel(path) || WindowsNetwork.ComputerOf(path) != null;

        /// <summary>A drive letter belongs to the half of an administrator's account that made it, so one made
        /// in an administrator window would not show anywhere else.</summary>
        private static bool CanMapDrives => !DemoMode && !Desktop.DesktopSession.IsAdministratorHalf();

        // ── Computers ────────────────────────────────────────────

        private static readonly List<string> _computers = [];   // the last ones that answered
        private bool _findingComputers;

        private static SearchResult NetworkRow(string path, string name, int order)
            => new() { FilePath = path, FileName = name, Directory = string.Empty, IsDirectory = true, Seq = order };

        private static List<SearchResult> NetworkRows(IEnumerable<string> computers)
            => DemoMode ? [] : [.. NetworkPlaces.Read().Select((place, order) => NetworkRow(place.Path, place.Name, order)),
                                .. computers.Select((computer, order) => NetworkRow(computer, computer.TrimStart('\\'), 1000 + order))];

        private IEnumerable<(FilePane Pane, SearchTab Tab)> NetworkPanes()
            => LivePanes().ToList().Where(pane => pane.Active is { IsBrowsing: true } tab && IsNetwork(tab.CurrentFolder)).Select(pane => (pane, pane.Active));

        /// <summary>Asks Windows which computers are there. They answer one by one, so each is listed as it does.</summary>
        private void FindComputers()
        {
            if (DemoMode || _findingComputers) return;
            _findingComputers = true;
            var thread = new Thread(() =>
            {
                var answered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool finished = false;
                try
                {
                    finished = Network.Computers().All(computer => { answered.Add(computer); return Dispatcher.Invoke(() => ShowComputer(computer)); });
                }
                catch (Exception error) when (error is COMException or OperationCanceledException) { }   // canceled: the window closed
                Dispatcher.BeginInvoke(new Action(() => ComputersFound(answered, finished)));
            }) { IsBackground = true, Name = "Network computers" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        /// <summary>False once no pane shows the network, which ends the search.</summary>
        private bool ShowComputer(string computer)
        {
            if (!_computers.Contains(computer, StringComparer.OrdinalIgnoreCase)) _computers.Add(computer);
            var showing = NetworkPanes().ToList();
            foreach (var (pane, tab) in showing)
            {
                if (tab.Results.Any(row => string.Equals(row.FilePath, computer, StringComparison.OrdinalIgnoreCase))) continue;
                tab.Results.Add(NetworkRow(computer, computer.TrimStart('\\'), 1000 + tab.Results.Count));
                pane.ResultsHeader.Text = string.Format(Loc("Str_Lbl_ResultsCount"), tab.Results.Count);
            }
            return showing.Count > 0;
        }

        private void ComputersFound(HashSet<string> answered, bool finished)
        {
            _findingComputers = false;
            if (finished) _computers.RemoveAll(computer => !answered.Contains(computer));
            foreach (var (pane, tab) in NetworkPanes().ToList())
            {
                if (finished)
                    foreach (var gone in tab.Results.Where(row => WindowsNetwork.ComputerOf(row.FilePath) is { } computer && !answered.Contains(computer)).ToList())
                        tab.Results.Remove(gone);
                pane.ResultsHeader.Text = string.Format(Loc("Str_Lbl_ResultsCount"), tab.Results.Count);
                ShowNetworkStatus(tab);
            }
        }

        private void ShowNetworkStatus(SearchTab tab)
        {
            if (_findingComputers) SetTabStatusKey(tab, "Str_Net_Looking");
            else if (_computers.Count == 0 && !DemoMode) SetTabStatusKey(tab, "Str_Net_NoneFound");
            else SetTabStatusKey(tab, "Str_Status_Listed", tab.Results.Count.ToString("N0"));
        }

        // ── Shares ───────────────────────────────────────────────

        /// <summary>A computer's shares, signing in first when it won't say. Null when it can't be listed.</summary>
        private async Task<List<SearchResult>?> ListShares(string computer, bool mayAsk)
        {
            var shares = await Task.Run(() => Network.Shares(computer));
            if (mayAsk && WindowsNetwork.NeedsSignIn(shares.Error) && await SignIn(computer + @"\IPC$") == 0)
                shares = await Task.Run(() => Network.Shares(computer));
            return shares.Error == 0 ? [.. shares.Names.Select((name, order) => NetworkRow(computer + "\\" + name, name, order))] : null;
        }

        /// <summary>For a folder on a share that wouldn't open: asks for an account when that is why. True when it opens now.</summary>
        private async Task<bool> SignedInFor(string folder)
        {
            if (WindowsNetwork.ShareOf(folder) is not { } share) return false;
            int error = await Task.Run(() => Network.Check(folder));
            return WindowsNetwork.NeedsSignIn(error) && await SignIn(share) == 0 && await Task.Run(() => Network.Check(folder)) == 0;
        }

        private Task<int> SignIn(string share)
        {
            var window = new WindowInteropHelper(this).Handle;
            return OnOwnThread(() => Network.Connect(window, null, share, keep: false, otherAccount: false));
        }

        /// <summary>Windows' sign-in window needs an STA thread, and a computer that isn't there takes seconds to say so.</summary>
        internal static Task<int> OnOwnThread(Func<int> work)
        {
            var done = new TaskCompletionSource<int>();
            var thread = new Thread(() =>
            {
                try { done.SetResult(work()); }
                catch (Exception error) { done.SetException(error); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return done.Task;
        }

        // ── Drive letters ────────────────────────────────────────

        /// <summary>The drive this path is the top of, when the letter stands for a share.</summary>
        private static string? MappedDrive(string? path)
            => path is { Length: 3 } && path[1] == ':' && CanMapDrives && Network.Mapped(path) != null ? path : null;

        /// <summary>The share this path is, when a letter can be given to it.</summary>
        private static string? MappableShare(string? path)
            => path != null && CanMapDrives && string.Equals(WindowsNetwork.ShareOf(path), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) ? path.TrimEnd('\\') : null;

        internal async void MapDrive(string share = "")
        {
            var dialog = new MapDriveDialog(share, WindowsNetwork.FreeLetters()) { Owner = this };
            dialog.ShowDialog();
            if (dialog.Mapped is not { } letter) return;
            await ShowDrivesAgain();   // Drives.cs
            GoToFolder(letter + "\\");
        }

        internal async Task DisconnectDrive(string root)
        {
            var tab = _active;
            string letter = root.TrimEnd('\\'), name = Network.Mapped(letter) is { } share ? $"{share} ({letter})" : letter;

            // This window's own watchers hold the share open, so they go first.
            StopWatchingDrive(root);   // Drives.cs
            int error = await Task.Run(() => Network.Disconnect(letter, force: false));
            if (error is WindowsNetwork.InUse or WindowsNetwork.OpenFiles)
            {
                var dialog = new ConfirmDialog(string.Format(Loc("Str_Status_EjectBusy"), name), Loc("Str_Net_InUse"), Loc("Str_Menu_Disconnect")) { Owner = this };
                dialog.DefaultToCancel();   // something unsaved can be lost
                dialog.ShowDialog();
                if (dialog.Confirmed) error = await Task.Run(() => Network.Disconnect(letter, force: true));
            }
            if (error != 0) { WatchDriveAgain(root); SetTabStatus(tab, new Win32Exception(error).Message); return; }
            await ShowDrivesAgain();
            SetTabStatusKey(tab, "Str_Net_Disconnected", name);
        }
    }
}
