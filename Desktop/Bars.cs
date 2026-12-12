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
        private static readonly string[] Look =
            ["Theme", "DarkAccent", "LightAccent", "BlackAccent", "98SEAccent", ThemeAccentRules.SettingKey("TrashPolka"), "FilmGrain", "Locale"];

        private static readonly List<BarWindow> Open = [];
        private static IOpenWindows _windows = null!;
        private static WindowIcons _icons = null!;
        private static DispatcherTimer _settle = null!;
        private static string _look = "";

        internal static void Start(Application app)
        {
            LoadLook();
            _windows = new OpenWindows();
            _icons = new WindowIcons();
            _windows.Changed += () => { foreach (var bar in Open) bar.ShowWindows(_windows); };

            // Screens and settings both change in bursts. The last of a burst is the one to act on.
            _settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _settle.Tick += (_, _) => { _settle.Stop(); CatchUp(); };
            void Ask() => app.Dispatcher.BeginInvoke(new Action(() => { _settle.Stop(); _settle.Start(); }));
            SystemEvents.DisplaySettingsChanged += (_, _) => Ask();
            SettingsWatch.Start(App.RegKey, Ask);
            ShowBars();

            // Win+Alt+S. Win+T is Windows' own taskbar, and Win+Alt+T belongs to its Game Bar. Again
            // moves to the next bar.
            const int Hotkey = 0x312, AltWindowsOnce = 0x4009;
            DesktopNative.RegisterHotKey(IntPtr.Zero, 1, AltWindowsOnce, 'S');
            ComponentDispatcher.ThreadPreprocessMessage += (ref MSG message, ref bool handled) =>
            {
                if (message.message != Hotkey || Open.Count == 0) return;
                int current = Open.FindIndex(bar => bar.IsActive);
                Open[(current + 1) % Open.Count].TakeKeyboard();
                handled = true;
            };
        }

        private static string Saved() => string.Join("|", Look.Select(name => App.GetSetting(name) ?? ""));

        /// <summary>The saved theme and language. Nothing is saved back (ThemeManager.SetSetting stays
        /// unset here), so a bar starting at sign-in can't overwrite what a window just chose.</summary>
        private static void LoadLook()
        {
            _look = Saved();
            ThemeManager.GetSetting = App.GetSetting;
            KillerFamily.Accessibility.AccessibleControls.Initialize();
            LayoutDirection.Install();
            RenderModeService.Apply();
            App.ConfigureDialogChrome();
            Controls.DialogChrome.IconUri = new Uri("pack://application:,,,/Resources/ksh-icon.ico");
            Shell.MainWindow.PublishGrainTile();
            LocaleManager.Initialize();
            Controls.ThemeMotif.EnableForAllWindows();
            ThemeManager.Initialize();
            FilmGrain.Initialize();
        }

        private static void CatchUp()
        {
            string saved = Saved();
            if (saved != _look)
            {
                _look = saved;
                LocaleManager.Initialize();
                LocaleManager.Apply(LocaleManager.Current);   // turns the bars around for a right-to-left language
                ThemeManager.Initialize();
                FilmGrain.Initialize();
                ThemeManager.Apply(ThemeManager.Current);   // tells what draws itself that the theme changed
            }
            ShowBars();
        }

        private static void ShowBars()
        {
            var wanted = BarScreens.Pick(DesktopNative.Screens(), App.GetSetting(BarScreens.Setting));
            foreach (var bar in Open.Where(bar => wanted.All(s => s.Id != bar.ScreenId)).ToList())
            {
                Open.Remove(bar);
                bar.Close();
            }
            foreach (var bar in Open) bar.Place();
            foreach (var screen in wanted.Where(s => Open.All(bar => bar.ScreenId != s.Id)))
            {
                var bar = new BarWindow(screen, _icons);
                Open.Add(bar);
                bar.Show();
            }
            foreach (var bar in Open) bar.ShowWindows(_windows);
        }
    }
}
