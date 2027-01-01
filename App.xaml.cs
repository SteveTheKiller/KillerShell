using KillerShell.Controls;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;
using KillerShell.Shell;
// App inherits Application.MainWindow (a Window property), which shadows the bare type name
// KillerShell.Shell.MainWindow for member access (though not for "new MainWindow()", which
// resolves to the type since a property can't be constructed). This alias sidesteps the clash.
using AppMainWindow = KillerShell.Shell.MainWindow;

namespace KillerShell
{
    public partial class App : Application
    {
        static App()
        {
            KillerFamily.Controls.SelectedWords.DrawOverSelection();
            Services.BundledFonts.KeepInMemory();   // before any text, in every process alike
            Controls.RedoKey.Register();

            // The colors only KillerShell has, with a Windows contrast theme on: an error, a mark for "fine" or "look here" and
            // the administrator word are in the contrast theme's text color, and the bar over an admin tool takes its window color.
            KillerFamily.Accessibility.HighContrastResources.Add(KillerFamily.Accessibility.ContrastColor.WindowText,
                "OkBrush", "WarnBrush", "MenuDangerBrush", "ElevatedTagBrush", "ModeButtonTextBrush", "UnpickedWordBrush", "TabMarkBrush", "TabHoverNameBrush", "DetailsCloseBrush");
            KillerFamily.Accessibility.HighContrastResources.Add(KillerFamily.Accessibility.ContrastColor.Highlight, "PickedWordBrush");
            KillerFamily.Accessibility.HighContrastResources.Add(KillerFamily.Accessibility.ContrastColor.HighlightText, "ModeButtonHoverTextBrush");
            KillerFamily.Accessibility.HighContrastResources.Add(KillerFamily.Accessibility.ContrastColor.Window, "ToolBarBrush");
            Desktop.BarColors.RegisterContrast();
        }

        internal const string RegKey = @"Software\KillerShell";

        // ============================================================
        // Paths (install system ported from KillerScan)
        // ============================================================

        private static IDisposable? _demo;   // has the taskbar show made up things too, until this process ends

        private static readonly string AppName    = "KillerShell";

        /// <summary>Names the app for the kit's dialog chrome. The Trash Polka ink cache keys its folder on this
        /// name and stays off without it, which made every switch to Trash Polka redraw the ink from scratch.</summary>
        internal static void ConfigureDialogChrome()
        {
            Controls.DialogChrome.AppName = Services.AppInfo.DisplayName;
            Controls.DialogChrome.WordmarkSplit = 6;
        }

        /// <summary>Card header lines fade at the card's edge, scroll to their end once a second after the card opens,
        /// and again under the pointer, like a tab title. The taskbar's cards do it too.</summary>
        internal static void ScrollLongCardTitles()
            => KillerFamily.Controls.CardBuilder.LineScroll = clip =>
            {
                Controls.TabTitleScroll.SetHoverSource(clip, clip);
                Controls.TabTitleScroll.PlayWhenShown(clip);
            };

        private static readonly string ExeName    = "KillerShell.exe";
        private static readonly string InstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", AppName);
        private static readonly string InstallExe = Path.Combine(InstallDir, ExeName);

        // Machine-wide ("all users") install target. Used by the /silent path that winget, choco
        // and RMMs call, and by the Install for all users checkbox on the install prompt.
        private static readonly string MachineInstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName);
        private static readonly string MachineInstallExe = Path.Combine(MachineInstallDir, ExeName);

        private static readonly string StartMenuDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
        private static readonly string StartMenuLnk = Path.Combine(StartMenuDir, $"{AppName}.lnk");
        private static readonly string DesktopLnk   = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppName}.lnk");

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
        private const uint SHCNE_ASSOCCHANGED = 0x08000000;
        private const uint SHCNF_IDLIST       = 0x0000;

        /// <summary>Tells Explorer to drop what it remembers of verbs and associations.</summary>
        internal static void NotifyAssociationsChanged()
        {
            try { SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero); } catch { }
        }

        // ============================================================
        // Startup
        // ============================================================

        protected override void OnStartup(StartupEventArgs e)
        {
            HookCrashLogging();   // CrashLog.cs - first, so it covers startup itself
            // The motif cache builder: a windowless child the main window starts at idle priority (Controls/ThemeMotif.cs).
            // It runs before anything else, so the child never claims the single instance or opens a window.
            if (e.Args.Length > 0 && e.Args[0] == Controls.ThemeMotif.CacheBuilderArgument) KillerFamily.Shell.DrawingGuard.TryOut();
            if (Controls.ThemeMotif.TryRunCacheBuilder(e.Args, Services.AppInfo.DisplayName) is int builderExit)
            {
                Shutdown(builderExit);
                return;
            }
            // Pictures of videos and documents, drawn away from any window (Services/FileThumbnailHelper.cs).
            if (Services.FileThumbnailHelper.TryRun(e.Args) is int thumbnailExit)
            {
                Shutdown(thumbnailExit);
                return;
            }
            // The administrator's side of the Windows Update page (Services/UpdateRights.cs). It lives as long as Settings is
            // open, so its work is off this thread, which has to answer Windows. It comes before anything that draws.
            if (Services.UpdateHelper.Is(e.Args))
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                System.Threading.Tasks.Task.Run(() =>
                {
                    int code = Services.UpdateHelper.Run(e.Args);
                    Dispatcher.BeginInvoke(new Action(() => Shutdown(code)));
                });
                return;
            }
            // Fades, glides and their speed, in every process alike: the taskbar and the desktop leave just below.
            Services.Motion.Start(this);
            // The background keeper, the taskbar and the request to stop them (Desktop/DesktopStart.cs).
            if (Desktop.DesktopStart.TryRun(this, e.Args)) return;
            Services.TrayWake.UseForUpdateRelaunch();   // the updated app opens a window, never wakes a tray copy
            // The new version's copy, finishing an update without a window (Services/FinishUpdate.cs).
            if (Services.FinishUpdate.Run(e.Args, new Services.UpdateComputer()) is int updated)
            {
                // An all-users copy usually starts without the rights to bring its file types up to date. This one has them.
                if (updated == KillerFamily.Deployment.InstallerExitCodes.Success && SameVersion(MachineInstallExe, ExePath)) RefreshFileTypes(machine: true, MachineInstallExe);
                Shutdown(updated);
                return;
            }
            KillerFamily.Accessibility.AccessibleControls.Initialize();
            KillerFamily.Theming.AccentShadow.Initialize();
            Controls.SharpEdges.Install();
            Controls.AltDrag.Register();   // Alt+drag moves any window (Controls/AltDrag.cs)
            var cliArgs = KillerFamily.CommandLine.CommandLineEntry.GetArguments(e.Args,
                ["search", "list", "info", "read", "processes", "services", "events", "registry", "drives", "hash", "storage", "version", "--version", "-v", "/version"],
                argumentCommands: ["search", "list", "info", "read", "events", "registry", "hash", "storage"]);
            if (cliArgs != null)
            {
                Services.CliConsole.AttachToParent();
                using var output = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true };
                using var error = new StreamWriter(Console.OpenStandardError(), new System.Text.UTF8Encoding(false)) { AutoFlush = true };
                Console.SetOut(output);
                Console.SetError(error);
                if (cliArgs.Length > 0 && cliArgs[0] == "version") cliArgs[0] = "--version";
                Shutdown(KillerShell.Cli.Program.Main(cliArgs));
                return;
            }

            base.OnStartup(e);

            // Silent install: KillerShell.exe /silent
            // No UI. With admin rights (winget/choco/RMM) it installs machine-wide to Program
            // Files; without them (the Microsoft Store) it installs for the current user.
            // Dispatched before any window, theme or layout hook is registered: the install needs
            // none of them, and winget's validation runs exactly this path.
            if (e.Args.Length > 0 &&
                string.Equals(e.Args[0], "/silent", StringComparison.OrdinalIgnoreCase))
            {
                Shutdown(DoSilentInstall());
                return;
            }

            // The next two come before anything is drawn. The first picture waits for the graphics driver, and one that
            // hangs there would keep a file or folder from a window that is open and well.
            // The taskbar or Start icon while a KillerShell is hidden in the notification
            // area (Close to system tray, About card): bring that one back instead of starting a
            // second copy. Only a launch with no arguments does this; --new-window, --cwd, --edit
            // and the Run value's --minimized still open their own window (Services/TrayWake.cs).
            if (Services.TrayWake.ComesForward(e.Args))
            {
                Shutdown();
                return;
            }
            // A file or folder from Explorer opens as a tab in the KillerShell window already open (Services/FolderToTab.cs).
            if (Services.FolderToTab.TryHandOver(e.Args))
            {
                Shutdown();
                return;
            }

            ScrollLongCardTitles();
            // Every window (dialogs, pickers) takes the family UI face from the active theme unless it
            // sets its own, so no dialog falls back to the system Segoe UI.
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
            {
                if (s is Window w && DependencyPropertyHelper.GetValueSource(w, System.Windows.Controls.Control.FontFamilyProperty).BaseValueSource == BaseValueSource.Default)
                    w.SetResourceReference(System.Windows.Controls.Control.FontFamilyProperty, "UiFont");
                // Settings opened from the taskbar, and messages without a main window, have buttons of their own.
                if (s is Window { ShowInTaskbar: true } shown) Services.PackageIdentity.GoByFile(shown);
            }));
            ContextMenuFlip.Register();   // Controls/ContextMenuFlip.cs - menus that open upward
            Controls.TextInputMenu.Register();   // the right-click card of every text box
            // Right-to-left languages turn every window, menu and tooltip around (LayoutDirection.cs).
            Services.LayoutDirection.Install();
            KillerFamily.Controls.WheelScroll.Register();   // Controls/WheelScroll.cs - the family wheel step
            Services.ScrollTips.Register();     // no tooltip opens while its view scrolls
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            // The GPU draws unless a remote session or a screen-sharing agent is running, where a
            // hardware-rendered window can come up black (Services/RenderModeService.cs).
            Services.RenderModeService.Apply();
            // The first drawing, for the install and uninstall dialogs too, which open before any main window. A graphics
            // driver that hangs in it doesn't hang KillerShell (Services/FirstDrawing.cs).
            Services.FirstDrawing.Run(() => AppMainWindow.PublishGrainTile(), e.Args);

            // Standalone installer dialogs need the saved language before their early return.
            // The kit's LocaleManager persists through the ThemeManager hooks.
            Services.AppTheme.Configure();
            Services.ThemeManager.GetSetting = GetSetting;
            Services.ThemeManager.SetSetting = SetSetting;
            // The file window shows the Killer icons in the color picked in Settings, as the lists do.
            Services.KillerIcons.FileOf = name => Services.FolderColors.FileOf(name, Services.FolderColors.Current);
            Controls.PixelArt.Maker = Services.IconColors.Make;
            // The kit keeps the Windows region format for dates and numbers, as KillerShell always
            // has, and maps the old saved "Cs" and "It" names itself.
            // The confirm dialog's title icon, the same multi-size .ico the main title bar uses.
            Controls.DialogChrome.IconUri = new Uri("pack://application:,,,/Resources/ksh-icon.ico");
            Controls.AppMark.Art = KillerFamily.Controls.WordmarkArt.Own;   // the icon and the name in one piece
            Services.LocaleManager.Initialize();

            // Uninstall flags (Add/Remove Programs runs /uninstall; package managers run
            // /uninstall-silent, the registered QuietUninstallString, which shows no UI)
            if (e.Args.Length > 0 &&
                (string.Equals(e.Args[0], "/uninstall", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(e.Args[0], "/uninstall-silent", StringComparison.OrdinalIgnoreCase)))
            {
                TaskbarIdentity.UseUninstall();
                int uninstalled = Uninstall(string.Equals(e.Args[0], "/uninstall-silent", StringComparison.OrdinalIgnoreCase), e.Args);
                if (Services.RemoteConnections.GoWith(uninstalled, e.Args, copyStays: UserInstallExists() || MachineInstallExists()))
                {
                    ForgetConnections();
                    Desktop.ClipboardSwitch.Account.Clear();   // the taskbar has been closed, and wrote its last before that
                }
                Shutdown(uninstalled);
                return;
            }

            // Elevated half of the dual-install repair: removes the machine-wide copy.
            if (e.Args.Length > 0 &&
                string.Equals(e.Args[0], "/remove-machine-conflict", StringComparison.OrdinalIgnoreCase))
            {
                Shutdown(RemoveMachineInstallConflict());
                return;
            }

            if (e.Args.Length > 0 && e.Args[0] == Services.ProcessRestart.ElevatedArgument)
            {
                Shutdown(Services.ProcessRestart.RunElevatedHelper(e.Args));
                return;
            }

            // Elevated retry of a recycle this user was refused: KillerShell.exe --recycle "<p>"...
            // Started by RecycleElevated (Elevation.cs) with the runas verb. It does the one job
            // and exits WITHOUT a window - the window that asked is still open behind it, and its
            // folder watcher picks the deletion up on its own.
            if (e.Args.Length > 1 &&
                string.Equals(e.Args[0], "--recycle", StringComparison.OrdinalIgnoreCase))
            {
                // Refused before any file is touched. No DLL search limit here: the shell's own
                // recycle pulls in shell extensions this mode has always loaded.
                if (!Services.ElevatedStart.IsEnvironmentClean()) { Shutdown(1); return; }
                var targets = new System.Collections.Generic.List<string>();
                for (int i = 1; i < e.Args.Length; i++) targets.Add(e.Args[i]);

                // Silent, because there is no window here to pump the shell's progress dialog.
                // The exit code is this process's ONLY channel back to the window that started
                // it - Controlled Folder Access blocks by BINARY, not by token, so an elevated
                // retry can be refused exactly like the first attempt, and always exiting 0
                // made that look identical to a successful delete.
                var recycled = Services.FileOps.Recycle(targets, silent: true);
                Shutdown(recycled.Succeeded > 0 ? 0 : 1);
                return;
            }

            // Consume even incomplete save commands. Never treat a legacy source path as input.
            if (e.Args.Length > 0 &&
                string.Equals(e.Args[0], "--elevated-save", StringComparison.OrdinalIgnoreCase))
            {
                Shutdown(Services.ElevatedSave.Run(e.Args));
                return;
            }

            // Elevated half of an update to a machine-wide install (Services/TrustedUpdate.cs).
            // Started by UpdateService.StartSwap from the installed exe, so the code running
            // elevated is the copy only an administrator could have placed. No window.
            if (e.Args.Length > 0 &&
                string.Equals(e.Args[0], Services.TrustedUpdate.HelperArgument, StringComparison.OrdinalIgnoreCase))
            {
                Shutdown(Services.TrustedUpdate.Apply(e.Args));
                return;
            }

            // An update leaves the replaced image set aside while it is still running.
            try { Services.VerifiedFile.DeleteSetAside(Process.GetCurrentProcess().MainModule!.FileName); } catch { }

            // Demo / screenshot mode: KillerShell.exe --demo fills tabs with fabricated
            // results so marketing screenshots never leak real file names. It also shows
            // the About card in its signed state (About.cs) so captures taken from an
            // unsigned local build match the released one.
            AppMainWindow.DemoMode = Array.Exists(e.Args, a =>
                string.Equals(a, "--demo", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "/demo",  StringComparison.OrdinalIgnoreCase));
            if (AppMainWindow.DemoMode) _demo = Desktop.DesktopSession.Demo();

            // A bare path on the command line. Explorer's "Open in KillerShell" verbs and the
            // file associations (Associations.cs) both launch us as `KillerShell.exe "<path>"`,
            // and without this the app would come up on Home and quietly ignore what it was
            // asked to open. Collected here, consumed once the window exists - a folder needs
            // the tree built before it can be navigated, and a file needs an editor tab.
            AppMainWindow.StartupPaths.AddRange(AppMainWindow.PathsIn(e.Args));

            // The package identity the notification drawer needs, once per user and version (Services/PackageIdentity.cs).
            // A window's process does it, not the taskbar's or the desktop's, which all start together at sign-in.
            if (!Array.Exists(e.Args, a => a is "--taskbar" or "--desktop"))
                Services.PackageIdentity.EnsureRegistered(typeof(App).Assembly.GetName().Version!.ToString());

            // An update helper killed before its cleanup leaves its finished one-time task behind.
            System.Threading.Tasks.Task.Run(() => Services.UpdateTaskSweep.Run());

            // Persist the theme/accent choice in HKCU so it survives restarts.
            Services.ThemeManager.GetSetting = GetSetting;
            Services.ThemeManager.SetSetting = SetSetting;

            // An elevated window themes itself separately, and defaults to Bruised in red - see
            // ThemeManager.ThemeKey. Has to be set before Initialize, which is what reads it.
            Services.ThemeManager.Elevated = AppMainWindow.IsElevated;

            ConfigureDialogChrome();

            // Trash Polka's background ink on every dialog, picker and flyout, not just the main window.
            Controls.ThemeMotif.EnableForAllWindows();
            Services.ThemeManager.Initialize();    // restore saved theme before the window is built
            Shell.RailSizes.Init();
            KillerFamily.Layout.ShortcutHints.Initialize(GetSetting, SetSetting);
            Services.FilmGrain.Initialize();       // then the Film Grain choice, which outranks it

            // The taskbar failed too often and was turned off (Desktop/DesktopSession.cs).
            if (e.Args.Length > 0 && e.Args[0] == Desktop.DesktopSession.StoppedArgument)
            {
                new ConfirmDialog(AppMainWindow.LocStatic("Str_Taskbar_Stopped"), "", AppMainWindow.LocStatic("Str_Btn_OK"),
                    installer: true, notice: true).ShowDialog();
                Shutdown();
                return;
            }

            // Keep the file type icons in sync with whatever THIS build embeds. EnsureFileIcons
            // otherwise only ever runs from RegisterAssociations (Associations.cs), so anyone who
            // registered under an older build and never opens the Associations card again would
            // keep serving a stale, rebranded-away icon for every text file defaulted to
            // KillerShell forever (2026-08-03 - exactly this bug). Cheap: a file that matches the
            // embedded one is only read. A portable copy nobody has opted into associations for
            // still gets no write here - "never registers anything on its own" (Associations.cs
            // file header) covers refreshing the icons too, not just creating the association in
            // the first place.
            // And only for the copy the associations actually open files with: a portable copy run
            // beside an installed one has no business rewriting icon files next to itself.
            RefreshFileTypes(machine: false, ExePath);
            RefreshFileTypes(machine: true, ExePath);
            RefreshTerminalClass();   // DefaultTerminal.cs - installs from before the class existed

            // Started by COM for one console program, with KillerShell the default terminal
            // (DefaultTerminal.cs). That program's window is all this process is for.
            if (IsComServerStart(e.Args))
            {
                StartForConsoleHandoff();
                return;
            }

            OfferInstallConflictRepair();
            // Start with Windows (About card): keep the Run value pointing at this exe.
            KillerFamily.Deployment.StartupRegistration.Refresh(Services.AppInfo.DisplayName);
            KillerFamily.Deployment.StartupRegistration.Refresh(Desktop.DesktopSession.RunEntry, Desktop.DesktopSession.KeeperArgument);

            Services.NightLight.Start(this);   // every long-lived KillerShell process keeps the screens warm at night
            if (!AppMainWindow.DemoMode)
            {
                // What was copied too long ago goes, also when the taskbar that kept it hasn't run since.
                System.Threading.Tasks.Task.Run(Desktop.ClipboardSwitch.Account.Sweep);
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => Services.WindowsBin.Follow(this)));
            }

            // Asked for from the taskbar, the desktop or the menu: Settings comes up with no window behind it.
            string? page = AppMainWindow.PcSettingsPage(e.Args);
            if (page != null || AppMainWindow.SettingsAlone(e.Args))
            {
                // The window that opens it is never shown, so closing Settings has to end the program itself.
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                var opener = new AppMainWindow();
                if (page != null) opener.OpenPcSettings(page);
                else opener.ShowAppSettings(AppMainWindow.AppSettingsTab(e.Args)!);
                AppMainWindow.PcSettingsWindow!.Closed += (_, _) => Shutdown();
                return;
            }

            // What the last update left to say, and to clear away (Features/About/UpdateResult.cs).
            var update = AppMainWindow.DemoMode ? null : Features.About.UpdateResult.Take(e.Args);
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            MainWindow = new MainWindow();
            // Started from the Run value: open minimized on the taskbar. After SourceInitialized,
            // where the window takes its saved size and maximized state (WindowBounds.cs), so the
            // first restore comes back maximized when the last window was.
            if (KillerFamily.Deployment.StartupRegistration.HasMinimizedArgument(e.Args))
            {
                var window = MainWindow;
                window.SourceInitialized += (_, _) => KillerFamily.Deployment.StartupRegistration.StartMinimized(window);
            }
            MainWindow.Show();
            if (update != null)
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => Features.About.UpdateResult.Tell(update, MainWindow)));
            // Fills the motif disk cache in the background so a first switch to Trash Polka decodes instead of rendering.
            Controls.ThemeMotif.PrewarmWhenIdle(MainWindow);
            // Only from the window someone lives in: a folder opened after an Exit doesn't bring all of KillerShell back.
            if (!((AppMainWindow)MainWindow).KeepsNoSessionHere) System.Threading.Tasks.Task.Run(Desktop.TaskbarSwitch.StartIfMissing);
            // The Windows taskbar and desktop, when the programs that hid them were ended.
            Desktop.WindowsTaskbar.KeepPuttingBack();
        }

        // ============================================================
        // Preference store  (HKCU\Software\KillerShell)
        // ============================================================

        /// <summary>Where they are saved. Tests put a key of their own here, as with StartupRegistration.RunKeyPath.</summary>
        internal static string PreferencePath { get; set; } = RegKey;

        internal static string? GetSetting(string name)
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(PreferencePath);
                return k?.GetValue(name) as string;
            }
            catch { return null; }
        }

        internal static void SetSetting(string name, string value)
        {
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(PreferencePath);
                k?.SetValue(name, value);
            }
            catch { /* best-effort */ }
        }

        /// <summary>
        /// Values under RegKey that are NOT preferences. Written by the installer, read to decide
        /// whether this copy is portable, and so never cleared with the settings.
        /// </summary>
        private static readonly string[] InstallMarkers = ["Installed", "InstallPath", "Version"];

        /// <summary>
        /// What Clear all Data leaves, by value or subkey name: the install markers, and what the
        /// default terminal, folder and Windows taskbar settings replaced (DefaultTerminal.cs,
        /// Desktop/WindowsTaskbar.cs). Those are not preferences but what turning the settings off,
        /// or uninstalling, puts back. The clipboard history's switch stays too: it is on until it is
        /// turned off, so without it the history would start again for someone who doesn't want it.
        /// </summary>
        internal static bool SurvivesClearAllData(string valueName)
            => Array.IndexOf(InstallMarkers, valueName) >= 0 ||
               string.Equals(valueName, Desktop.WindowsTaskbar.Record, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(valueName, Desktop.WindowsTaskbar.Gone, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(valueName, Services.DefaultTerminalSetting.PreviousSetting, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(valueName, Services.ClipSettings.Setting, StringComparison.OrdinalIgnoreCase) ||
               valueName.StartsWith(Services.FolderOpenerSetting.PreviousSetting, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Subkeys under the app key that Clear all Data keeps. Capabilities is the file
        /// association registration (Associations.cs) that puts KillerShell in Default apps.
        /// </summary>
        internal static bool SurvivesClearAllDataSubKey(string subKeyName)
            => string.Equals(subKeyName, "Capabilities", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Clear all Data: every saved preference, the clipboard history, and the temp files KillerShell extracted
        /// while browsing archives. The user's own files are never touched, and neither is the install.
        /// </summary>
        /// <remarks>
        /// Deletes VALUES one at a time rather than the key. KillerPDF's equivalent can afford a
        /// single DeleteSubKeyTree because its preferences live in their own Settings subkey; this
        /// app writes them straight into the app key, next to the install markers, so deleting the
        /// tree would take Installed/InstallPath/Version with it and the installed copy would come
        /// back up believing it is portable - Install badge in the footer, offering to install
        /// itself over itself.
        /// </remarks>
        internal static void ClearAllData()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(RegKey, writable: true);
                if (k != null)
                {
                    foreach (var name in k.GetValueNames())
                    {
                        if (SurvivesClearAllData(name)) continue;
                        try { k.DeleteValue(name, throwOnMissingValue: false); } catch { }
                    }
                    // Nothing writes subkeys under here today, but a future feature might, and a
                    // preference hiding in one would survive a clear that only walked values.
                    foreach (var sub in k.GetSubKeyNames())
                    {
                        if (SurvivesClearAllDataSubKey(sub)) continue;
                        try { k.DeleteSubKeyTree(sub, throwOnMissingSubKey: false); } catch { }
                    }
                }
            }
            catch { }

            Desktop.ClipboardSwitch.Account.Clear();

            // Archive entries extracted for opening or dragging out (ArchiveProvider.cs).
            TryDeleteDir(Path.Combine(Path.GetTempPath(), AppName));
        }

        private static void TryDeleteDir(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
            catch
            {
                // A whole-folder delete fails if any one file is locked - an archive entry still
                // open in another app is the normal case here. Remove what can be removed so the
                // rest clears now rather than nothing clearing at all.
                try
                {
                    foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                        try { File.Delete(f); } catch { }
                }
                catch { }
            }
        }

        // ============================================================
        // Portable badge / install (public surface used by MainWindow)
        // ============================================================

        /// <summary>True when running from outside the installed location (i.e. portable mode).
        /// Must check the machine-wide path as well as the per-user one: a /silent install from
        /// winget, choco or an RMM lands in Program Files, and comparing only against the
        /// per-user path would report those copies as portable.</summary>
        internal static bool IsPortable()
        {
            string currentExe = Process.GetCurrentProcess().MainModule!.FileName;
            return !string.Equals(currentExe, InstallExe, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(currentExe, MachineInstallExe, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>True when KillerShell is already installed machine-wide.</summary>
        internal static bool MachineInstallExists() => File.Exists(MachineInstallExe);

        /// <summary>True when KillerShell is already installed for the current user.</summary>
        internal static bool UserInstallExists() => File.Exists(InstallExe);

        /// <summary>Repairs a machine that carries BOTH a per-user and a machine-wide install -
        /// the state where each Add/Remove Programs entry describes the other copy's version and
        /// launching gets whichever exe the shell resolves first. Detected at startup; offers to
        /// remove whichever copy is NOT running. Removing the machine copy needs elevation, so
        /// that path re-runs this exe with /remove-machine-conflict under UAC.</summary>
        private static void OfferInstallConflictRepair()
        {
            if (!File.Exists(InstallExe) || !File.Exists(MachineInstallExe)) return;
            string current = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            bool runningMachine = string.Equals(current, MachineInstallExe, StringComparison.OrdinalIgnoreCase);
            bool runningUser = string.Equals(current, InstallExe, StringComparison.OrdinalIgnoreCase);
            if (!runningMachine && !runningUser) return;

            // Runs after LocaleManager.Initialize (OnStartup), so the saved language is live here.
            // Two whole sentences rather than one with the scope spliced in: "per-user" and
            // "all-users" do not drop into the same slot in every language.
            var confirm = new ConfirmDialog(
                AppMainWindow.LocStatic(runningMachine ? "Str_Dlg_InstalledTwiceUser" : "Str_Dlg_InstalledTwiceMachine"),
                "", AppMainWindow.LocStatic("Str_Btn_Yes"), installer: true);
            confirm.ShowDialog();
            if (!confirm.Confirmed) return;

            try
            {
                if (runningMachine) RemovePerUserInstall();
                else
                {
                    // This user's taskbar moves to this copy, which keeps its Run entry from here on. The
                    // elevated helper can't see it when it runs as another account.
                    bool taskbar = Desktop.DesktopSession.IsRunningFrom(MachineInstallExe)
                        && Desktop.DesktopSession.Stop(MachineInstallExe);
                    try
                    {
                        using var p = Process.Start(Services.ElevatedRelaunch.Info(current, "/remove-machine-conflict"));
                        if (p == null) throw new IOException("The installation repair helper could not start.");
                        p.WaitForExit();
                        if (p.ExitCode != 0) throw new System.ComponentModel.Win32Exception(p.ExitCode);
                        try { Services.OtherCopy.LeaveStartup(MachineInstallExe, current); } catch { }
                    }
                    finally { if (taskbar) Desktop.DesktopSession.Start(current); }
                }
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
            catch (Exception ex) { ShowInstallConflictFailure(ex); }
        }

        private static int RemoveMachineInstallConflict()
        {
            try
            {
                if (!KillerFamily.Deployment.InstallerExitCodes.IsElevated())
                    return KillerFamily.Deployment.InstallerExitCodes.AccessDenied;
                RemoveInstallConflict(machine: true);
                return KillerFamily.Deployment.InstallerExitCodes.Success;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return KillerFamily.Deployment.InstallerExitCodes.FromException(ex);
            }
        }

        private static void ShowInstallConflictFailure(Exception error)
        {
            var owner = Current.MainWindow is { IsVisible: true } window ? window : null;
            new ConfirmDialog(AppMainWindow.LocStatic("Str_Status_OpFailed") + Environment.NewLine + error.Message,
                "", AppMainWindow.LocStatic("Str_Btn_OK"), installer: owner == null, notice: true)
                { Owner = owner }.ShowDialog();
        }

        /// <summary>How a copy that was just installed is started. It opens its own window: an older one may still be open
        /// at the same place, and would only come forward.</summary>
        internal static ProcessStartInfo InstalledCopy(string exe) => new(exe, Services.TrayWake.NoWakeArgument);

        /// <summary>Installs KillerShell, then relaunches from the installed location.
        /// For an all-users install the app re-runs itself elevated with /silent - the same
        /// machine-wide path winget and choco already use - so UAC only appears when the user
        /// actually asked for it. Returns false if that elevation was declined or failed.</summary>
        internal static bool InstallAndRelaunch(bool wantDesktop, bool allUsers)
        {
            // UI normally locks the machine-wide choice, but enforce the one-install rule here
            // too so another caller can never create a per-user copy beside Program Files.
            if (!allUsers && MachineInstallExists())
                return false;

            if (allUsers)
            {
                if (!RunElevatedSilentInstall()) return false;

                // Only ever one install: drop the per-user copy so there is a single Start Menu
                // entry and a single uninstall entry. Settings are deliberately left alone.
                try { RemovePerUserInstall(); }
                catch (Exception ex) { ShowInstallConflictFailure(ex); return false; }
                SetDesktopShortcut(wantDesktop, MachineInstallExe);

                Process.Start(InstalledCopy(MachineInstallExe));
                Application.Current.Shutdown();
                return true;
            }

            if (!DoInstall(wantDesktop)) return false;
            if (!File.Exists(InstallExe)) return false;
            Process.Start(InstalledCopy(InstallExe));
            Application.Current.Shutdown();
            return true;
        }

        /// <summary>Why an all-users install was turned down, or null when it wasn't. The elevated copy can only
        /// answer with an exit code, and Windows' own text for that number blames a system policy.</summary>
        internal static string? AllUsersInstallRefusal(bool signed, int exitCode, Func<string, string> words)
            => !signed ? words("Str_Dlg_UnsignedAllUsers")
                : exitCode == KillerFamily.Deployment.InstallerExitCodes.SecurityRejected ? words("Str_About_UpdateHelperRefused")
                : null;

        /// <summary>Re-run this exe elevated with /silent and wait for it to finish.</summary>
        private static bool RunElevatedSilentInstall()
        {
            try
            {
                // Looked at here too, so nobody approves the UAC prompt only to be refused after it.
                bool signed = Services.CodeSignature.GetSignerInfo().valid;
                if (AllUsersInstallRefusal(signed, 0, AppMainWindow.LocStatic) is { } unsigned)
                    throw new System.Security.SecurityException(unsigned);
                var psi = Services.ElevatedRelaunch.Info(Process.GetCurrentProcess().MainModule!.FileName, "/silent");   // UAC prompt
                using var p = Process.Start(psi);
                if (p == null) throw new IOException("The installation helper could not start.");
                p.WaitForExit();
                if (AllUsersInstallRefusal(signed, p.ExitCode, AppMainWindow.LocStatic) is { } refused)
                    throw new System.Security.SecurityException(refused);
                if (p.ExitCode != 0) throw new System.ComponentModel.Win32Exception(p.ExitCode);
                return File.Exists(MachineInstallExe);
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                return false;
            }
            catch (Exception ex) { ShowInstallConflictFailure(ex); return false; }
        }

        /// <summary>Remove a per-user install: files, shortcuts, and its HKCU install markers.
        /// Settings under the app's own registry key are deliberately left alone so theme,
        /// accent, locale and window placement survive the move to a machine-wide install.</summary>
        private static void RemovePerUserInstall()
        {
            bool taskbar = Desktop.DesktopSession.IsRunningFrom(InstallExe);
            Services.DesktopIcon.HandOver(DesktopLnk, MachineInstallExe, () => RemoveInstallConflict(machine: false));
            Desktop.DesktopSession.MoveRunEntry(MachineInstallExe);
            try { Services.OtherCopy.LeaveStartup(InstallExe, MachineInstallExe); } catch { }
            if (taskbar) Desktop.DesktopSession.Start(MachineInstallExe);
        }

        private static void RemoveInstallConflict(bool machine)
        {
            using var lease = KillerFamily.Deployment.InstallerExitCodes.Acquire(AppName, machine ? MachineInstallDir : InstallDir);
            const string uninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\KillerShell";
            var hive = machine ? Registry.LocalMachine : Registry.CurrentUser;
            var metadata = new Services.UninstallMetadata(hive, RegKey, uninstallKey);
            Services.InstallationConflictRemoval.Remove(machine, () =>
            {
                Services.CommandLinePath.UnregisterRequired(machine ? MachineInstallDir : InstallDir, machine);
                // The other install stays and carries "Open folders in KillerShell" on.
                if (!UnregisterAssociations(machine, keepFolderOpener: true)) throw new UnauthorizedAccessException();
                // Anyone else who turned folder opening on from the all-users copy would be left
                // with an open verb naming the deleted exe; put back what they had, as an
                // uninstall does. The account asking for this is already on its own copy.
                if (machine)
                {
                    TurnOffFolderOpenerForOtherUsers();      // DefaultTerminal.cs
                    // And the administrator running this, when it is not the account that asked:
                    // only an open verb that still runs the all-users copy is touched.
                    TurnOffFolderOpenerFor(MachineInstallExe);
                }
                // A per-user class left behind would win for this user and point at a deleted exe.
                // When the all-users copy is the one staying, point this user's class at it: an
                // all-users copy from before the class existed has none of its own until it runs
                // elevated. The same goes for the open verb, which is only ever this user's and
                // names one exe: a winget or RMM install over a per-user copy may not start the
                // all-users one for a long time.
                RemoveTerminalClass(machine, restoreDefault: false);   // DefaultTerminal.cs
                if (!machine)
                {
                    RegisterTerminalClass(machine: false, MachineInstallExe);
                    RepointFolderOpener(MachineInstallExe);
                }
                using (var key = hive.OpenSubKey(RegKey, writable: true))
                    foreach (string marker in InstallMarkers) key?.DeleteValue(marker, throwOnMissingValue: false);
                hive.DeleteSubKeyTree(uninstallKey, throwOnMissingSubKey: false);
            }, recovery =>
            {
                metadata.Restore();
                if (recovery == null) return;
                using var install = hive.CreateSubKey(RegKey);
                install.SetValue("RecoveryImagePath", recovery);
                using var entry = hive.CreateSubKey(uninstallKey);
                entry.SetValue("RecoveryImagePath", recovery);
            });
        }

        // ============================================================
        // Silent install, used by winget / choco / RMM and the Microsoft Store
        // ============================================================

        private static int DoSilentInstall()
        {
            try
            {
                // The same per-folder lease the update helpers take, so an install and an update of
                // one folder never publish over each other. With admin rights it is the machine folder.
                using var installLease = KillerFamily.Deployment.InstallerExitCodes.Acquire(AppName,
                    KillerFamily.Deployment.InstallerExitCodes.IsElevated() ? MachineInstallDir : InstallDir);

                // An unsigned or tampered exe must not be able to write itself into
                // Program Files, least of all while elevated.
                var (valid, _, _) = Services.CodeSignature.GetSignerInfo();
                if (!valid)
                {
                    Console.Error.WriteLine("Silent install refused: EXE has no valid Authenticode signature.");
                    return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
                }

                // Without admin rights, as the Microsoft Store runs installers, this is the normal
                // per-user install with no prompt. The app never needs admin rights.
                if (!KillerFamily.Deployment.InstallerExitCodes.IsElevated())
                {
                    InstallForCurrentUser(wantDesktop: null);   // nobody was asked about the desktop icon
                    return KillerFamily.Deployment.InstallerExitCodes.Success;
                }

                string installDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName);
                string installExe = Path.Combine(installDir, ExeName);
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName);
                string startMenuLnk = Path.Combine(startMenuDir, $"{AppName}.lnk");

                Directory.CreateDirectory(installDir);
                string src = Process.GetCurrentProcess().MainModule!.FileName;
                string? leftover = Services.InstallationImage.Publish(src, installExe);
                if (leftover != null) Console.Error.WriteLine(leftover);
                Services.CommandLinePath.Register(installDir, machine: true);

                Directory.CreateDirectory(startMenuDir);
                CreateShortcut(startMenuLnk, installExe);

                string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";

                using (var key = Registry.LocalMachine.CreateSubKey(@"Software\KillerShell"))
                {
                    key.SetValue("Installed",   1);
                    key.SetValue("InstallPath", installExe);
                    key.SetValue("Version",     version);
                }

                using (var key = Registry.LocalMachine.CreateSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\KillerShell"))
                {
                    key.SetValue("DisplayName",          AppName);
                    key.SetValue("DisplayVersion",       version);
                    key.SetValue("Publisher",            "Steve the Killer");
                    key.SetValue("InstallLocation",      installDir);
                    key.SetValue("DisplayIcon",          $"{installExe},0");
                    key.SetValue("UninstallString",      $"\"{installExe}\" /uninstall");
                    key.SetValue("QuietUninstallString", $"\"{installExe}\" /uninstall-silent");
                    key.SetValue("NoModify",             1);
                    key.SetValue("NoRepair",             1);
                }

                RegisterAssociations(machine: true, exe: installExe);
                RegisterTerminalClass(machine: true, installExe);   // DefaultTerminal.cs

                // `/silent` is also the winget/choco/RMM entry point, so duplicate cleanup
                // belongs here rather than only in the interactive caller. Settings survive.
                // It runs LAST and cannot fail the install: a per-user copy that is open, or a
                // per-user folder holding files the installer does not own, made it throw after
                // the machine keys were written and before associations and the terminal class,
                // leaving a half-registered machine install and an error code for the package
                // manager. The machine copy's own first launch offers the same removal again
                // (OfferInstallConflictRepair).
                try { RemovePerUserInstall(); }
                catch (Exception conflict)
                {
                    Console.Error.WriteLine("Installed for all users. The per-user copy was left in place: " + conflict.Message);
                }
                return KillerFamily.Deployment.InstallerExitCodes.Success;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Silent install failed: {ex.Message}");
                return KillerFamily.Deployment.InstallerExitCodes.FromException(ex);
            }
        }

        // ============================================================
        // Per-user install (the PORTABLE badge's Install button)
        // ============================================================

        private static bool DoInstall(bool wantDesktop)
        {
            try
            {
                InstallUnderLease(InstallDir, () => InstallForCurrentUser(wantDesktop));
                return true;
            }
            catch (Exception ex)
            {
                var owner = Current.MainWindow is { IsVisible: true } window ? window : null;
                new ConfirmDialog(string.Format(AppMainWindow.LocStatic("Str_Dlg_InstallFailed"), ex.Message),
                    "", AppMainWindow.LocStatic("Str_Btn_OK"),
                    installer: owner == null, notice: true) { Owner = owner }.ShowDialog();
                return false;
            }
        }

        /// <summary>
        /// Runs an install while holding the target folder's install lease.
        /// </summary>
        internal static void InstallUnderLease(string folder, Action install)
        {
            // Throws the localized "busy" error when an update or another install holds it.
            using var lease = KillerFamily.Deployment.InstallerExitCodes.Acquire(AppName, folder);
            install();
        }

        /// <summary>The per-user install itself, shared by the Install button and a silent install
        /// without admin rights. Failures propagate to the caller.</summary>
        private static void InstallForCurrentUser(bool? wantDesktop)
        {
            Directory.CreateDirectory(InstallDir);
            string src = Process.GetCurrentProcess().MainModule!.FileName;
            // A cleanup leftover (the previous copy still running) is retired on a later start.
            Services.InstallationImage.Publish(src, InstallExe);
            Services.CommandLinePath.Register(InstallDir, machine: false);

            Directory.CreateDirectory(StartMenuDir);
            CreateShortcut(StartMenuLnk, InstallExe);
            SetDesktopShortcut(wantDesktop, InstallExe);

            string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";

            using (var key = Registry.CurrentUser.CreateSubKey(RegKey))
            {
                key.SetValue("Installed",   1);
                key.SetValue("InstallPath", InstallExe);
                key.SetValue("Version",     version);
            }

            using (var key = Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\KillerShell"))
            {
                key.SetValue("DisplayName",          AppName);
                key.SetValue("DisplayVersion",       version);
                key.SetValue("Publisher",            "Steve the Killer");
                key.SetValue("InstallLocation",      InstallDir);
                key.SetValue("DisplayIcon",          $"{InstallExe},0");
                key.SetValue("UninstallString",      $"\"{InstallExe}\" /uninstall");
                key.SetValue("QuietUninstallString", $"\"{InstallExe}\" /uninstall-silent");
                key.SetValue("NoModify",             1);
                key.SetValue("NoRepair",             1);
            }
            RegisterAssociations(machine: false, exe: InstallExe);
            RegisterTerminalClass(machine: false, InstallExe);   // DefaultTerminal.cs
        }

        internal static void CreateShortcut(string lnkPath, string targetPath)
        {
            // Reflection over IDispatch instead of `dynamic` - avoids needing the
            // Microsoft.CSharp runtime binder reference this project doesn't carry.
            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType is null) return;
                object shell = Activator.CreateInstance(shellType)!;
                object shortcut = shellType.InvokeMember("CreateShortcut",
                    System.Reflection.BindingFlags.InvokeMethod, null, shell, [lnkPath])!;
                var sc = shortcut.GetType();
                sc.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty,
                    null, shortcut, [targetPath]);
                sc.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty,
                    null, shortcut, [Path.GetDirectoryName(targetPath)!]);
                sc.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod,
                    null, shortcut, null);
            }
            catch { /* best-effort */ }
        }

        private static void SetDesktopShortcut(bool? wanted, string targetPath)
            => Services.DesktopIcon.Set(DesktopLnk, wanted, targetPath);

        // ============================================================
        // Uninstall
        // ============================================================

        private static int? RelaunchMachineUninstallElevatedIfNeeded(bool machine, bool silent)
        {
            if (!machine) return null;
            // The elevated child may run as another account, which can't reach this user's taskbar, so
            // it is stopped from here and comes back if nothing was uninstalled.
            bool taskbarStopped = false, removed = false;
            try
            {
                using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                var principal = new System.Security.Principal.WindowsPrincipal(identity);
                if (principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
                    return null;

                Services.UninstallRemoval.ValidateMachineImage(MachineInstallExe);
                if (Desktop.DesktopSession.IsRunningFrom(MachineInstallExe))
                    taskbarStopped = Desktop.DesktopSession.Stop(MachineInstallExe);
                using var relay = new Services.UninstallRelay();
                using var child = Process.Start(Services.ElevatedRelaunch.Info(
                    MachineInstallExe, (silent ? "/uninstall-silent" : "/uninstall") + " --uninstall-relay " + relay.Name));
                if (child == null) return KillerFamily.Deployment.InstallerExitCodes.Failure;
                if (!relay.AuthenticateChild(child))
                    return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
                // The interactive child shows the uninstall confirmation itself, so a time limit
                // here would give up on a user who is still reading it, report Busy, and skip the
                // per-user cleanup below while the child went on to uninstall. Only the silent
                // route, which has no dialog, keeps one.
                if (silent ? !child.WaitForExit(120000) : !WaitForever(child))
                    return KillerFamily.Deployment.InstallerExitCodes.Busy;
                if (child.ExitCode == 0 && Directory.Exists(MachineInstallDir))
                    return KillerFamily.Deployment.InstallerExitCodes.Failure;
                // The elevated child put back the default terminal and folder opener of the
                // account it ran as, which over the shoulder is an administrator's. This is the
                // user who turned them on.
                if (child.ExitCode == 0)
                {
                    removed = true;
                    // The child took the package identity from its own account, once this process has finished.
                    Services.PackageIdentity.RemoveAfterExit();
                    // This user's own copy, if there is one, goes on using all of it.
                    string? stays = UserInstallExists() ? InstallExe : null;
                    if (stays == null)
                    {
                        RemoveTerminalClass(machine: false, restoreDefault: true);   // DefaultTerminal.cs
                        try { FolderOpenerSetting().TurnOff(); } catch { }
                    }
                    else RepointFolderOpener(stays);
                    // Likewise "Start with Windows": the child saw to the administrator's Run values, and this user's may
                    // still name the deleted exe.
                    try { Services.OtherCopy.LeaveStartup(MachineInstallExe, stays); } catch { }
                    Desktop.WindowsTaskbar.PutBackIfNobodyElseWill();
                    if (taskbarStopped && stays != null) Desktop.DesktopSession.Start(stays);
                }
                return child.ExitCode;
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                // UAC was declined. Leave the installation untouched.
                return KillerFamily.Deployment.InstallerExitCodes.Cancelled;
            }
            catch (Exception ex)
            {
                string message = string.Format(AppMainWindow.LocStatic("Str_Dlg_UninstallElevateFailed"), ex.Message);
                if (silent) Console.Error.WriteLine(message);
                else new ConfirmDialog(message, "", AppMainWindow.LocStatic("Str_Btn_OK"), installer: true, notice: true).ShowDialog();
                return KillerFamily.Deployment.InstallerExitCodes.FromException(ex);
            }
            finally
            {
                if (taskbarStopped && !removed && File.Exists(MachineInstallExe)) Desktop.DesktopSession.Start(MachineInstallExe);
            }
        }

        private static bool WaitForever(Process child) { child.WaitForExit(); return true; }

        // KillerShell is gone by now, so a registry that refuses doesn't make the uninstall a failed one.
        private static void ForgetConnections()
        {
            try
            {
                using var settings = Registry.CurrentUser.OpenSubKey(RegKey, writable: true);
                Services.RemoteConnections.Forget(settings);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { WriteCrashLog("uninstall", ex); }
        }

        private static int Uninstall(bool silent, string[] arguments)
        {
            try
            {
                bool machine = string.Equals(Process.GetCurrentProcess().MainModule?.FileName,
                                             MachineInstallExe, StringComparison.OrdinalIgnoreCase);
                bool relayed = arguments.Length == 3 && arguments[1] == "--uninstall-relay";
                if (arguments.Length != 1 && !relayed)
                    return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
                if (relayed && (!machine || !KillerFamily.Deployment.InstallerExitCodes.IsElevated()))
                    return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
                if (machine) Services.UninstallRemoval.ValidateMachineImage(MachineInstallExe);
                using var coordinator = relayed
                    ? Services.UninstallRelay.ConnectCoordinator(arguments[2], MachineInstallExe) : null;
                int? forwarded = RelaunchMachineUninstallElevatedIfNeeded(machine, silent);
                if (forwarded.HasValue) return forwarded.Value;
                using var uninstallLease = KillerFamily.Deployment.InstallerExitCodes.Acquire(AppName,
                    machine ? MachineInstallDir : InstallDir);

                if (!silent)
                {
                    var confirm = new ConfirmDialog(
                        AppMainWindow.LocStatic("Str_Dlg_UninstallConfirm"), "",
                        AppMainWindow.LocStatic("Str_Btn_Uninstall"), installer: true);
                    confirm.Destructive();
                    confirm.ShowDialog();
                    if (!confirm.Confirmed) return KillerFamily.Deployment.InstallerExitCodes.Cancelled;
                }

                const string uninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\KillerShell";
                var hive = machine ? Registry.LocalMachine : Registry.CurrentUser;
                // The other installed copy of this account, which keeps what the two share (Services/OtherCopy.cs).
                string own = machine ? MachineInstallExe : InstallExe;
                string? stays = machine ? (UserInstallExists() ? InstallExe : null) : (MachineInstallExists() ? MachineInstallExe : null);
                bool taskbar = stays != null && Desktop.DesktopSession.IsRunningFrom(own);
                var metadata = new Services.UninstallMetadata(hive, RegKey, uninstallKey);
                // The package identity goes with the app, once this process and the one that elevated it have finished (Services/PackageIdentity.cs).
                using var removal = Services.UninstallRemoval.Begin(machine,
                    new Services.UninstallRemoval.EnvironmentBoundary { WhenRemoved = () => Services.PackageIdentity.RemoveAfterExit(coordinator) }, coordinator);
                try
                {
                    string startMenuDir = machine
                        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName)
                        : StartMenuDir;
                    string targetDir = machine ? MachineInstallDir : InstallDir;
                    try { File.Delete(Path.Combine(startMenuDir, $"{AppName}.lnk")); }
                    catch (DirectoryNotFoundException) { /* The shortcut's parent is already absent. */ }
                    if (Directory.Exists(startMenuDir) && Directory.GetFileSystemEntries(startMenuDir).Length == 0)
                        Directory.Delete(startMenuDir, recursive: false);
                    // One shortcut for both copies.
                    if (stays != null && File.Exists(DesktopLnk)) SetDesktopShortcut(true, stays);
                    else
                        try { File.Delete(DesktopLnk); }
                        catch (DirectoryNotFoundException) { /* The desktop folder is already absent. */ }
                    Services.CommandLinePath.UnregisterRequired(targetDir, machine);
                    Services.OtherCopy.LeaveStartup(own, stays);
                    if (!UnregisterAssociations(machine, keepFolderOpener: stays != null)) throw new UnauthorizedAccessException();
                    if (machine && stays == null) UnregisterAssociations(machine: false);
                    if (machine) TurnOffFolderOpenerForOtherUsers();      // DefaultTerminal.cs
                    // Before RegKey goes: it holds the default terminal pair to put back.
                    RemoveTerminalClass(machine, restoreDefault: stays == null);    // DefaultTerminal.cs
                    if (machine && stays == null) RemoveTerminalClass(machine: false, restoreDefault: false);
                    if (stays != null)
                    {
                        // As when a second copy is removed for being one too many (RemoveInstallConflict).
                        if (!machine) RegisterTerminalClass(machine: false, stays);
                        RepointFolderOpener(stays);
                    }
                    Desktop.WindowsTaskbar.PutBackIfNobodyElseWill();      // so does how the Windows taskbar was
                    // An account's own settings are never in the machine's key.
                    Services.OtherCopy.RemoveSettings(hive, RegKey, InstallMarkers, stays: !machine && stays != null);
                    hive.DeleteSubKeyTree(uninstallKey, throwOnMissingSubKey: false);
                    removal.Commit();
                    Services.UpdateTaskSweep.Run();
                    if (taskbar && stays != null) Desktop.DesktopSession.Start(stays);
                }
                catch (Exception failure)
                {
                    var errors = new System.Collections.Generic.List<Exception> { failure };
                    try { removal.Rollback(failure); } catch (Exception error) { errors.Add(error); }
                    try
                    {
                        metadata.Restore();
                        if (removal.RecoveryImagePath is string recovery)
                        {
                            using var install = hive.CreateSubKey(RegKey);
                            install.SetValue("RecoveryImagePath", recovery);
                            using var entry = hive.CreateSubKey(uninstallKey);
                            entry.SetValue("RecoveryImagePath", recovery);
                        }
                    }
                    catch (Exception error) { errors.Add(error); }
                    if (errors.Count > 1) throw new AggregateException("Uninstall failed; recovery details follow.", errors);
                    throw;
                }
                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                return KillerFamily.Deployment.InstallerExitCodes.Success;
            }
            catch (Exception ex)
            {
                string message = Services.UninstallRemoval.FailureMessage(ex, AppMainWindow.LocStatic);
                if (silent) Console.Error.WriteLine(message);
                else new ConfirmDialog(message, "", AppMainWindow.LocStatic("Str_Btn_OK"), installer: true, notice: true).ShowDialog();
                return KillerFamily.Deployment.InstallerExitCodes.FromException(ex);
            }
        }
    }
}
