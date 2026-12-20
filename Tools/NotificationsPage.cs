using System;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>Whether notifications come at all, and what they do when they come.</summary>
    internal sealed class NotificationsPage : PcPage
    {
        /// <summary>Where the switches come from. Tests put their own here.</summary>
        internal static Func<INotificationStore> Store { get; set; } = () => new WindowsNotifications();

        private readonly CheckBox _on, _sound, _lock;
        private readonly StackPanel _more = new();
        private INotificationStore? _store;

        internal NotificationsPage()
        {
            _on = Check("NotifyOn", "Str_Pc_NotifyOn", on => Change(store => store.SetOn(on)));
            _sound = Check("NotifySound", "Str_Pc_NotifySound", on => Change(store => store.SetSound(on)));
            _lock = Check("NotifyLock", "Str_Pc_NotifyLock", on => Change(store => store.SetLockScreen(on)));
            _more.Children.Add(_sound);
            _more.Children.Add(_lock);
            var all = new StackPanel();
            all.Children.Add(Section(null, _on, _more,
                Buttons(WindowsButton("NotifyApps", "Str_Pc_ChooseApps", "notifications"), WindowsButton("DoNotDisturb", "Str_Pc_Dnd", "notifications"))));
            Children.Add(all);
        }

        internal override string Id => "notifications";
        internal override string NameKey => "Str_Tray_Notifications";
        internal override int Glyph => 0xEA8F;
        internal override string WindowsPage => "notifications";

        internal override void Refresh() => Change(_ => true);

        private void Change(Func<INotificationStore, bool> change) => Run(() => change(_store ??= Store()), () => _store!.Read(), Show);

        private void Show(NotificationState state)
        {
            Put(_on, state.On);
            Put(_sound, state.Sound);
            Put(_lock, state.LockScreen);
            _more.IsEnabled = state.On;
        }
    }
}
