using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using KillerShell.Desktop;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>Windows Update: what there is to install, a restart that is waiting, what was installed, and when Windows may do it by itself.</summary>
    internal sealed class UpdatePage : PcPage
    {
        /// <summary>Where the updates come from, and what restarts the PC. Tests put their own here.</summary>
        internal static Func<IUpdateStore> Store { get; set; } = () => new WindowsUpdates();
        internal static Action Restart { get; set; } = () => Power.Do(PowerAction.Restart);

        private readonly PcRow _status, _policy, _hours;
        private readonly Button _check, _all;
        private readonly StackPanel _wanted = new(), _optional = new(), _past = new();
        private readonly Controls.FoldSection _wantedPart, _optionalPart, _pastPart;
        private readonly Border _restartCard;
        private readonly CheckBox _products;
        private readonly Dictionary<string, (PcRow Row, string Kind)> _rows = new(StringComparer.OrdinalIgnoreCase);
        private volatile IUpdateStore? _store;

        // Written by the work in the background and read when it shows.
        private volatile IReadOnlyList<PcUpdate>? _found;
        private volatile string? _doing;   // the key of what is going on, or null
        private volatile bool _failed, _declined;
        private bool _looked, _blocked, _restart;
        private Button? _pressed;   // what is going on was started here, and its ring turns
        private PcRow? _at;         // or in the row of the update that Windows is at

        internal UpdatePage()
        {
            _check = Action("CheckUpdates", "Str_Pc_CheckUpdates", 0xE72C, () => Look(online: true));
            _status = new PcRow(0xE895, "MutedTextBrush", _check);
            AutomationProperties.SetAutomationId(_status.Title, "UpdateStatus");
            AutomationProperties.SetLiveSetting(_status.Title, AutomationLiveSetting.Polite);
            _policy = Named(new PcRow(0xE72E, "MutedTextBrush"), "Str_Pc_Policy");
            _restartCard = Card(Named(new PcRow((0xE777, "restart"), "PrimaryBrush",
                Action("RestartForUpdates", "Str_Launcher_Restart", (0xE777, "restart"), () => { if (Agreed(Loc("Str_Pc_RestartAsk"), "Str_Launcher_Restart")) Restart(); }, main: true)), "Str_Pc_RestartNeeded"));

            _all = Action("InstallAll", "Str_Pc_InstallAll", 0xE896, () => Install([.. (_found ?? []).Where(update => !update.Optional).Select(update => update.Id)], _all!));
            _wantedPart = Section("Str_Pc_Available", _all, _wanted);
            _optionalPart = Section("Str_Pc_OptionalUpdates", _optional);
            _pastPart = Section("Str_Pc_UpdateHistory", _past);

            _hours = Named(new PcRow(0xE823), "Str_Pc_ActiveHours");
            _products = SwitchRow("OtherProducts", "Str_Pc_OtherProducts", on => Change(store => Took(store.SetOtherProducts(on)) != AdminAnswer.Failed));
            foreach (var hidden in new UIElement[] { _policy, _restartCard, _wantedPart, _optionalPart, _pastPart, _hours }) hidden.Visibility = Visibility.Collapsed;

            Children.Add(Part(Card(_status, _policy), _restartCard, _wantedPart, _optionalPart,
                Card(_hours, _products, Buttons(WindowsButton("ActiveHours", "Str_Pc_ActiveHoursChange", 0xE70F, "windowsupdate-activehours"), WindowsButton("PauseUpdates", "Str_Pc_PauseUpdates", 0xE769, "windowsupdate"))),
                _pastPart));

            static StackPanel Part(params UIElement[] parts)
            {
                var part = new StackPanel();
                foreach (var one in parts) part.Children.Add(one);
                return part;
            }

            static PcRow Named(PcRow row, string key)
            {
                row.Title.SetResourceReference(TextBlock.TextProperty, key);
                return row;
            }
        }

        internal override string Id => "update";
        internal override string NameKey => "Str_Pc_Update";
        internal override int Glyph => 0xE895;
        internal override string WindowsPage => "windowsupdate";

        internal override void Refresh() => Change(_ => true);

        /// <summary>Settings closes, and with it go the administrator's rights the updates may have been given.</summary>
        internal override void Shutdown()
        {
            base.Shutdown();
            _store?.Dispose();
        }

        // What is still in line when Settings closes doesn't start any more, or Windows would ask for an administrator out of nowhere.
        private void Change(Func<IUpdateStore, bool> change) => Run(() =>
        {
            var store = _store ??= Store();
            if (Closed) store.Dispose();
            return change(store);
        }, () => _store!.Read(), Show);

        /// <summary>Remembers a no to Windows' question, which the page tells apart from a failure.</summary>
        private AdminAnswer Took(AdminAnswer answer)
        {
            _declined = answer == AdminAnswer.Declined;
            return answer;
        }

        /// <summary>Looks for updates. The first visit only asks this PC what it already knows, which takes a moment and no connection.</summary>
        private void Look(bool online) => Work("Str_Pc_Checking", _check, null, store =>
        {
            var found = store.Find(online);
            _failed = found == null && online;
            if (found != null) _found = found;
        });

        private void Install(IReadOnlyList<string> ids, Button pressed)
            => Work("Str_Pc_Installing", pressed, ids.Count == 1 && _rows.TryGetValue(ids[0], out var only) ? only.Row : null, store =>
            {
                _failed = Took(store.Install(ids, step => Dispatcher.BeginInvoke(new Action(() => ShowStep(step))))) == AdminAnswer.Failed;
                _found = store.Find(online: false) ?? _found;
            });

        private void Work(string doing, Button pressed, PcRow? at, Action<IUpdateStore> work)
        {
            if (_doing != null) return;
            _doing = doing;
            _failed = _declined = false;
            (_pressed, _at) = (pressed, at);
            ShowDoing();
            Change(store =>
            {
                try { work(store); }
                catch (Exception error)
                {
                    App.WriteCrashLog("windows update", error);
                    _failed = true;
                }
                _doing = null;
                Dispatcher.BeginInvoke(new Action(ShowDoing));   // now, because reading the rest again may fail
                return true;   // a failure is told in the page's own words
            });
        }

        /// <summary>The update Windows is at, and how far it is. A screen reader isn't told, since that would never stop.</summary>
        private void ShowStep(UpdateStep step)
        {
            if (Closed || _doing == null || !_rows.TryGetValue(step.Id, out var at)) return;
            _at = at.Row;
            ShowDoing();
            _at.Under = string.Format(Loc(step.Installing ? "Str_Pc_InstallingAt" : "Str_Pc_DownloadingAt"), step.Percent);
        }

        private void ShowDoing()
        {
            if (Closed) return;
            string? doing = _doing;
            bool idle = doing == null;
            if (idle) (_pressed, _at) = (null, null);

            int waiting = (_found ?? []).Count(update => !update.Optional);
            // With nothing going on: what went wrong first, then what there is to do, and then that there is nothing.
            var (glyph, brush, say) = doing != null ? (doing == "Str_Pc_Checking" ? 0xE895 : 0xE896, "PrimaryBrush", Loc(doing))
                : _declined ? (0xE7BA, "MenuDangerBrush", Loc("Str_Pc_UpdateDeclined"))
                : _failed ? (0xE7BA, "MenuDangerBrush", Loc("Str_Pc_UpdateFailed"))
                : waiting > 0 ? (0xE896, "PrimaryBrush", string.Format(Loc("Str_Pc_ReadyToInstall"), waiting))
                : _restart ? (0xE777, "PrimaryBrush", Loc("Str_Pc_RestartWaits"))
                : _found != null ? (0xE73E, "OkBrush", Loc("Str_Pc_UpToDate")) : (0xE895, "MutedTextBrush", "");
            _status.Glyph.Show(glyph == 0xE777 ? (glyph, "restart") : glyph, brush);
            if (_status.Title.Text != say)
            {
                _status.Title.Text = say;
                (UIElementAutomationPeer.FromElement(_status.Title) ?? UIElementAutomationPeer.CreatePeerForElement(_status.Title))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }

            foreach (var (row, kind) in _rows.Values)
            {
                row.Glyph.Busy(row == _at);
                if (row != _at) row.Under = kind;
            }
            foreach (var button in new[] { _check, _all }) Busy(button, button == _pressed && _at == null);
            foreach (var button in _rows.Values.Select(one => (Button)one.Row.Tag).Concat([_check, _all]))
            {
                bool pressed = button == _pressed;
                button.IsEnabled = !_blocked && (idle || pressed);
                // The one that was pressed keeps the keyboard, so it only looks like the others once the ring is somewhere else.
                if (pressed && _at != null) button.Opacity = 0.5; else button.ClearValue(OpacityProperty);
                button.IsHitTestVisible = !pressed;
            }
        }

        private void Show(WindowsUpdateState state)
        {
            (_blocked, _restart) = (state.Blocked, state.Restart);
            _status.Under = state.PausedUntil is { } end ? string.Format(Loc("Str_Pc_PausedUntil"), BidiText.Isolate(end.ToString("g")))
                : state.Checked is { } when ? string.Format(Loc("Str_Pc_LastCheck"), BidiText.Isolate(when.ToString("g"))) : "";
            _policy.Visibility = Shown(state.Managed);
            _restartCard.Visibility = Shown(state.Restart);
            Put(_products, state.OtherProducts);
            _products.IsEnabled = !_blocked;
            _hours.Visibility = Shown(state.ActiveHours != null);
            if (state.ActiveHours is { } hours) _hours.Read = BidiText.Isolate($"{Hour(hours.From)} - {Hour(hours.To)}")!;

            _rows.Clear();
            List(_wanted, _wantedPart, update => !update.Optional);
            List(_optional, _optionalPart, update => update.Optional);
            // What comes next is filled: restarting, or else installing, or else checking.
            Fill(_all, !_restart);
            Fill(_check, !_restart && _wantedPart.Visibility != Visibility.Visible);
            ShowDoing();
            _past.Children.Clear();
            foreach (var one in state.History) _past.Children.Add(Past(one));
            _pastPart.Visibility = Shown(state.History.Count > 0);

            if (_looked) return;
            _looked = true;
            Look(online: false);
        }

        private void List(StackPanel list, StackPanel part, Func<PcUpdate, bool> which)
        {
            list.Children.Clear();
            foreach (var update in (_found ?? []).Where(which))
            {
                Button install = null!;
                install = Action("Install:" + update.Id, "Str_Btn_DoInstall", 0xE896, () => Install([update.Id], install));
                AutomationProperties.SetHelpText(install, update.Title);   // each row has the same button
                var (glyph, kind) = update.Kind switch
                {
                    PcUpdateKind.Security => (0xEA18, Loc("Str_Pc_KindSecurity")),
                    PcUpdateKind.Driver => (0xE950, Loc("Str_Pc_KindDriver")),
                    PcUpdateKind.Windows => (0xE770, "Windows"),
                    _ => (0xECAA, Loc("Str_Pc_KindOther")),
                };
                var row = new PcRow(glyph, "TextBrush", install) { Under = kind, Tag = install };
                row.Title.Text = BidiText.Isolate(update.Title);
                _rows[update.Id] = (row, kind);
                list.Children.Add(row);
            }
            part.Visibility = Shown(list.Children.Count > 0);
        }

        private static PcRow Past(PastUpdate one)
        {
            string date = BidiText.Isolate(one.When.ToString("d"))!;
            var day = new TextBlock { Text = one.Worked ? date : Loc("Str_Pc_Failed") + "  " + date, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            day.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            // On the screen the mark says that it is in, so it is read out as well.
            AutomationProperties.SetName(day, Loc(one.Worked ? "Str_Pc_InstalledOn" : "Str_Pc_Failed") + ", " + one.When.ToString("d"));
            var row = one.Worked ? new PcRow(0xE73E, "OkBrush", day) : new PcRow(0xE711, "MenuDangerBrush", day);
            row.Title.Text = BidiText.Isolate(one.Title);
            return row;
        }

        private static string Hour(int hour) => DateTime.Today.AddHours(hour % 24).ToString("t");
    }
}
