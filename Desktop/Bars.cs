using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using KillerShell.Services;
using Microsoft.Win32;

namespace KillerShell.Desktop
{
    /// <summary>The taskbar process's windows: one bar on each chosen screen, all showing one list of
    /// open windows and all following the theme, language and screens as they change.</summary>
    internal static class Bars
    {
        private static readonly string[] Look = ["Theme", .. BarAccent.Keys, "FilmGrain", "Locale"];

        private static readonly List<BarWindow> Open = [];
        private static IOpenWindows _windows = null!;
        private static WindowIcons _icons = null!;
        private static TrayStatus _status = null!;
        private static Launcher _launcher = null!;
        private static BarClipboard _clipboard = null!;
        private static ClipboardCard? _clipboardCard, _demoCard;   // made when they are asked for
        private static KeyHook _keys = null!;
        private static Switcher? _switcher;
        private static DispatcherTimer _settle = null!;
        private static IReadOnlyList<TaskApp> _pins = [];
        private static bool _grouped, _everywhere;
        private static string _look = "";

        internal static void Start(Application app)
        {
            LoadLook();
            RepairPins();
            App.ScrollLongCardTitles();
            Controls.TextInputMenu.Register();   // the menu's search box
            _windows = new OpenWindows();
            _icons = new WindowIcons();
            _status = new TrayStatus();
            var apps = new InstalledApps();
            apps.Refresh();
            _clipboard = new BarClipboard(ClipboardHistory.AccountFolder, ClipSettings.Account, () => DateTime.UtcNow, BarShortcut.Clipboard, DesktopSession.ClipboardDrop(),
                look => new WindowsClipboard(look), error => App.WriteCrashLog("clipboard history", error)) { Open = OpenClipboard };
            _launcher = new Launcher(apps, name => DemoBar.IsOn ? DemoBar.Saved(name, App.GetSetting) : App.GetSetting(name),
                (name, value) => { if (!DemoBar.IsOn) App.SetSetting(name, value); }, new LauncherSources(() => _windows.Windows, RecentFiles.Now, FileIndex.Find, () => _clipboard.Opener) { NotOpened = name => MenuBar()?.NotOpened(name) });
            _windows.Changed += ShowWindows;
            _windows.Changed += () => Starts.Now.Look(_windows.Windows, _windows.InFront);
            Starts.Now.Look(_windows.Windows, _windows.InFront);
            Starts.Now.Changed += () => { _launcher.ShowStarts(); foreach (var bar in Open) bar.ShowStarts(); };
            _keys = new KeyHook(answer => app.Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() =>
            {
                if (answer == KeyAnswer.Run) _launcher.ShowRun("");
                else if (answer == KeyAnswer.Menu) ToggleMenu();
                else if (answer == KeyAnswer.Files) Launcher.StartTool("newwindow");
                else if (answer == KeyAnswer.Terminal) Launcher.StartTool("terminal");
                else if (answer == KeyAnswer.Clipboard) _clipboard.Opener?.Invoke(Here(), default);
                else _switcher?.Press(answer);
            })));

            // Screens and settings both change in bursts. The last of a burst is the one to act on.
            _settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _settle.Tick += (_, _) => { _settle.Stop(); CatchUp(); };
            void Ask() => app.Dispatcher.BeginInvoke(new Action(() => { _settle.Stop(); _settle.Start(); }));
            SystemEvents.DisplaySettingsChanged += (_, _) => Ask();
            SettingsWatch.Start(App.RegKey, Ask);
            NightLight.Start(app);
            BinState.Changed += Desks.RedrawBin;
            WindowsBin.Follow(app);
            Desks.CoverChanged = FollowWindowsTaskbar;
            ShowBars();
            BarOrder.Start(() =>
            {
                WindowsTaskbarWindows.LookAgain();
                foreach (var bar in Open) bar.StayOnTop();
            });
            app.Exit += (_, _) => StopListening();

            // Pressed again, the shortcut moves to the next bar.
            BarShortcut.Taskbar.Claim();
            FollowClipboard();
            ComponentDispatcher.ThreadPreprocessMessage += (ref MSG message, ref bool handled) =>
            {
                if (BarShortcut.Clipboard.IsPressed(message))
                {
                    _clipboard.Opener?.Invoke(Here(), default);
                    handled = true;
                    return;
                }
                if (!BarShortcut.Taskbar.IsPressed(message) || Open.Count == 0) return;
                int current = Open.FindIndex(bar => bar.IsActive);
                Open[(current + 1) % Open.Count].TakeKeyboard();
                handled = true;
            };
        }

        /// <summary>Nothing is saved unless a pin of KillerShell's own needs it.</summary>
        private static void RepairPins()
        {
            if (System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName is not { } running) return;
            string pins = App.GetSetting(TaskPins.Setting) ?? "", order = App.GetSetting(TaskOrder.Setting) ?? "";
            string pinsNow = TaskPins.Repair(pins, System.IO.File.Exists, running), orderNow = TaskOrder.Repair(order, running);
            if (pinsNow != pins) App.SetSetting(TaskPins.Setting, pinsNow);
            if (orderNow != order) App.SetSetting(TaskOrder.Setting, orderNow);
        }

        /// <summary>Everything Windows calls here for stops, or it still calls while the process ends (BarOrder.Stop).</summary>
        private static void StopListening()
        {
            BarOrder.Stop();
            Desks.StopListening();
            _keys.Listen(false, false, false, false, false, false);
            _windows.Dispose();
            _clipboard.Dispose();   // last, because it waits for what is still to be written
        }

        private static void OpenClipboard(DesktopNative.Rect screen, IntPtr before)
        {
            var card = DemoBar.IsOn
                ? _demoCard ??= DemoBar.Card()
                : _clipboardCard ??= new ClipboardCard(_clipboard.History, ClipSettings.Account, App.GetSetting, App.SetSetting);
            card.Toggle(screen, before);
        }

        private static void FollowClipboard()
        {
            _clipboard.Follow();
            if (_clipboard.Opener == null) _clipboardCard?.Dismiss(giveBack: true);
        }

        private static string? Read(string name) => BarAccent.Read(name, App.GetSetting);

        private static string Saved() => string.Join("|", Look.Select(name => Read(name) ?? ""));

        /// <summary>The saved theme and language. Nothing is saved back (ThemeManager.SetSetting stays
        /// unset here), so a bar starting at sign-in can't overwrite what a window just chose.</summary>
        private static void LoadLook()
        {
            _look = Saved();
            AppTheme.Configure();
            ThemeManager.GetSetting = Read;
            KillerFamily.Accessibility.AccessibleControls.Initialize();
            LayoutDirection.Install();
            RenderModeService.Apply();
            App.ConfigureDialogChrome();
            Controls.DialogChrome.IconUri = new Uri("pack://application:,,,/Resources/ksh-icon.ico");
            Controls.AppMark.Art = KillerFamily.Controls.WordmarkArt.Own;
            Shell.MainWindow.PublishGrainTile();
            using (var drawn = DesktopSession.Drawn()) drawn.Set();   // the graphics driver answers (DesktopStart.cs)
            LocaleManager.Initialize();
            Controls.ThemeMotif.EnableForAllWindows();
            ThemeManager.Initialize();
            FilmGrain.Initialize();
        }

        private static void CatchUp()
        {
            string saved = Saved();
            bool icons = FolderColors.Refresh() | KillerIcons.Refresh();   // both are read, whatever the first one says
            if (saved == _look) { if (icons) Desks.Redraw(); }
            else
            {
                _look = saved;
                LocaleManager.Initialize();
                LocaleManager.Apply(LocaleManager.Current);   // turns the bars around for a right-to-left language
                ThemeManager.Initialize();
                FilmGrain.Initialize();
                ThemeManager.Apply(ThemeManager.Current);   // tells what draws itself that the theme changed
                foreach (var bar in Open) bar.RefreshIcons();   // a pinned server's is another one in 98SE
                Desks.Redraw();
            }
            FollowClipboard();
            ShowBars();
        }

        private static void ShowBars()
        {
            var wanted = BarScreens.Pick(DesktopNative.Screens(), App.GetSetting(BarScreens.Setting));
            foreach (var bar in Open.Where(bar => wanted.All(s => s.Id != bar.ScreenId)).ToList())
            {
                Open.Remove(bar);
                bar.Leave();
            }
            foreach (var bar in Open) bar.Place(BarShape.Read(App.GetSetting, bar.ScreenId));
            foreach (var screen in wanted.Where(s => Open.All(bar => bar.ScreenId != s.Id)))
            {
                var bar = new BarWindow(screen, BarShape.Read(App.GetSetting, screen.Id), _icons, _status, _launcher, Move);
                Open.Add(bar);
                bar.Show();
            }
            bool tray = TrayLook.Shown(App.GetSetting(TrayLook.Setting));
            foreach (var bar in Open) bar.ShowTray(tray);

            // Without a bar there is nowhere to open the menu, and Windows' own has to work.
            bool menuKey = App.GetSetting(WinKeys.MenuSetting) == "1";
            foreach (var bar in Open) bar.ShowKeys(menuKey);
            bool altTab = Switcher.LookOf(App.GetSetting(SwitchKeys.AltTabSetting)) != null, winTab = Switcher.LookOf(App.GetSetting(SwitchKeys.WinTabSetting)) != null;
            if (altTab || winTab) _switcher ??= new Switcher(_windows, _icons, App.GetSetting);   // made ahead of the first press
            _keys.Listen(menuKey && Open.Count > 0, App.GetSetting(WinKeys.RunSetting) == "1", App.GetSetting(WinKeys.AppsSetting) == "1", _clipboard.TakesWinV, altTab, winTab);
            _everywhere = App.GetSetting(BarScreens.AllWindowsSetting) == "1";
            _grouped = App.GetSetting(TaskGroups.Setting) == "1";
            _pins = BarConnections.Today(TaskPins.Load(App.GetSetting(TaskPins.Setting)), App.GetSetting);
            // The windows' own places stay; the programs' come from what was saved, which only a drag changes.
            var saved = TaskOrder.Load(App.GetSetting(TaskOrder.Setting));
            if (!saved.SequenceEqual(_order.Where(key => key.StartsWith("app ", StringComparison.Ordinal)))) _order = saved;
            ShowWindows();
            Desks.Follow();
            FollowWindowsTaskbar();
        }

        /// <summary>The screen of the window in front.</summary>
        private static DesktopNative.Rect Here() => DesktopNative.ScreenOf(DesktopNative.BoundsOf(DesktopNative.GetForegroundWindow()));

        private static void ToggleMenu()
        {
            if (Open.Count == 0) return;
            var here = Here();
            if (_launcher.ToggleCenter(here)) return;
            MenuBar()!.ToggleMenu();
        }

        /// <summary>The bar whose menu a key opens, or null when there is none.</summary>
        private static BarWindow? MenuBar()
        {
            if (Open.Count == 0) return null;
            var here = Here();
            string chosen = BarScreens.ForMenu([.. Open.Select(bar => bar.ScreenId)],
                main: DesktopNative.Screens().FirstOrDefault(screen => screen.IsMain)?.Id,
                here: Open.FirstOrDefault(bar => DesktopNative.ScreenOf(bar.FullPlace).Equals(here))?.ScreenId);
            return Open.First(bar => bar.ScreenId == chosen);
        }

        /// <summary>Off this thread, because it waits for Explorer's answer.</summary>
        internal static void FollowWindowsTaskbar() => System.Threading.Tasks.Task.Run(WindowsTaskbar.Follow);

        /// <summary>A button was dragged past another. Pinned and open buttons go in any order, and a program's place
        /// is kept for next time.</summary>
        private static void Move(TaskGroup moved, TaskGroup beside, bool after)
        {
            var shown = TaskOrder.Apply(TaskGroups.Of(_windows.Windows, _grouped, _pins), _order);
            _order = TaskOrder.Move(_order, shown, moved.Key, beside.Key, after);
            App.SetSetting(TaskOrder.Setting, TaskOrder.Save(_order));
            ShowWindows();
        }

        // What the user dragged the buttons into. Windows' places last while they are open; programs' are saved.
        private static IReadOnlyList<string> _order = [];

        private static void ShowWindows()
        {
            var pins = DemoBar.Pins(_pins, DemoBar.IsOn);
            foreach (var bar in Open) bar.ShowWindows(_windows, _everywhere, _grouped, pins, _order);
        }
    }
}
