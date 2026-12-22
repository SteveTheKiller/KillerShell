using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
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

        private readonly TextBlock _status = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1, 2, 0, 0) };
        private readonly TextBlock _checked = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1, 4, 0, 0) };
        private readonly TextBlock _policy = Note("Str_Pc_Policy"), _hours = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _check, _all;
        private readonly StackPanel _wanted = new(), _optional = new(), _past = new(), _restartCard, _wantedCard, _optionalCard, _pastCard;
        private readonly Grid _hoursRow;
        private readonly CheckBox _products;
        private IUpdateStore? _store;

        // Written by the work in the background and read when it shows.
        private volatile IReadOnlyList<PcUpdate>? _found;
        private volatile string? _doing;   // the key of what is going on, or null
        private volatile bool _failed;
        private bool _looked, _blocked;

        internal UpdatePage()
        {
            _status.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _checked.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            _hours.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            AutomationProperties.SetAutomationId(_status, "UpdateStatus");
            AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
            _check = Action("CheckUpdates", "Str_Pc_CheckUpdates", () => Look(online: true));
            _all = Action("InstallAll", "Str_Pc_InstallAll", () => Install([.. (_found ?? []).Where(update => !update.Optional).Select(update => update.Id)]));
            _products = Check("OtherProducts", "Str_Pc_OtherProducts", on => Change(store => store.SetOtherProducts(on)));
            _hoursRow = Row("Str_Pc_ActiveHours", _hours);
            _policy.Margin = new Thickness(1, 4, 0, 0);

            _restartCard = Section(null, Note("Str_Pc_RestartNeeded"),
                Buttons(Action("RestartForUpdates", "Str_Launcher_Restart", () => { if (Agreed(Loc("Str_Pc_RestartAsk"), "Str_Launcher_Restart")) Restart(); })));
            _wantedCard = Section(null, _wanted, Buttons(_all));   // the status line above already says what these are
            _optionalCard = Section("Str_Pc_OptionalUpdates", _optional);
            _pastCard = Section("Str_Pc_UpdateHistory", _past);
            foreach (var card in new[] { _restartCard, _wantedCard, _optionalCard, _pastCard }) card.Visibility = Visibility.Collapsed;
            var all = new StackPanel();
            all.Children.Add(Section(null, _status, _checked, _policy, Buttons(_check)));
            all.Children.Add(_restartCard);
            all.Children.Add(_wantedCard);
            all.Children.Add(_optionalCard);
            all.Children.Add(Section(null, _hoursRow, _products,
                Buttons(WindowsButton("ActiveHours", "Str_Pc_ActiveHoursChange", "windowsupdate-activehours"), WindowsButton("PauseUpdates", "Str_Pc_PauseUpdates", "windowsupdate"))));
            all.Children.Add(_pastCard);
            Children.Add(all);
        }

        internal override string Id => "update";
        internal override string NameKey => "Str_Pc_Update";
        internal override int Glyph => 0xE895;
        internal override string WindowsPage => "windowsupdate";

        internal override void Refresh() => Change(_ => true);

        private void Change(Func<IUpdateStore, bool> change) => Run(() => change(_store ??= Store()), () => _store!.Read(), Show);

        /// <summary>Looks for updates. The first visit only asks this PC what it already knows, which takes a moment and no connection.</summary>
        private void Look(bool online) => Work("Str_Pc_Checking", store =>
        {
            var found = store.Find(online);
            _failed = found == null && online;
            if (found != null) _found = found;
        });

        private void Install(IReadOnlyList<string> ids) => Work("Str_Pc_Installing", store =>
        {
            _failed = !store.Install(ids);
            _found = store.Find(online: false) ?? _found;
        });

        private void Work(string doing, Action<IUpdateStore> work)
        {
            _doing = doing;
            _failed = false;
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

        private void ShowDoing()
        {
            string? doing = _doing;
            // What there is to say with nothing going on: a failure, or whether there is anything to install.
            string? say = doing ?? (_failed ? "Str_Pc_UpdateFailed" : _found is not { } found ? null : found.All(update => update.Optional) ? "Str_Pc_UpToDate" : "Str_Pc_Available");
            _status.Text = say == null ? "" : Loc(say);
            _check.IsEnabled = _wantedCard.IsEnabled = _optionalCard.IsEnabled = doing == null && !_blocked;
        }

        private void Show(WindowsUpdateState state)
        {
            _blocked = state.Blocked;
            ShowDoing();
            _checked.Text = state.PausedUntil is { } end ? string.Format(Loc("Str_Pc_PausedUntil"), BidiText.Isolate(end.ToString("g")))
                : state.Checked is { } when ? string.Format(Loc("Str_Pc_LastCheck"), BidiText.Isolate(when.ToString("g"))) : "";
            _checked.Visibility = Shown(_checked.Text.Length > 0);
            _policy.Visibility = Shown(state.Managed);
            _restartCard.Visibility = Shown(state.Restart);
            Put(_products, state.OtherProducts);
            _products.IsEnabled = !_blocked;
            _hoursRow.Visibility = Shown(state.ActiveHours != null);
            if (state.ActiveHours is { } hours) _hours.Text = BidiText.Isolate($"{Hour(hours.From)} - {Hour(hours.To)}");

            List(_wanted, _wantedCard, update => !update.Optional);
            List(_optional, _optionalCard, update => update.Optional);
            _past.Children.Clear();
            foreach (var one in state.History)
            {
                string day = BidiText.Isolate(one.When.ToString("d"))!;
                _past.Children.Add(Line(one.Title, Dim(one.Worked ? day : day + "  " + Loc("Str_Pc_Failed"))));
            }
            _pastCard.Visibility = Shown(state.History.Count > 0);

            if (_looked) return;
            _looked = true;
            Look(online: false);
        }

        private void List(StackPanel list, StackPanel card, Func<PcUpdate, bool> which)
        {
            list.Children.Clear();
            foreach (var update in (_found ?? []).Where(which))
                list.Children.Add(Line(update.Title, Action("Install:" + update.Id, "Str_Btn_DoInstall", () => Install([update.Id]))));
            card.Visibility = Shown(list.Children.Count > 0);
        }

        private static string Hour(int hour) => DateTime.Today.AddHours(hour % 24).ToString("t");

        private static TextBlock Dim(string text)
        {
            var dim = new TextBlock { Text = text, FontSize = 12 };
            dim.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            return dim;
        }

        /// <summary>An update's name, which is long, with what goes with it at the end of the line.</summary>
        private static Grid Line(string title, FrameworkElement end)
        {
            var line = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = new TextBlock { Text = BidiText.Isolate(title), FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            name.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            end.VerticalAlignment = VerticalAlignment.Center;
            SetColumn(end, 1);
            line.Children.Add(name);
            line.Children.Add(end);
            return line;
        }
    }
}
