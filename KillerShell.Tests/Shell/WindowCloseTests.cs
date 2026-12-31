using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Models;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Shell;

[Trait("Category", "Window")]
public sealed class WindowCloseTests
{
    [Theory]
    [InlineData("window")]
    [InlineData("tray")]
    [InlineData("tray-exit")]
    [InlineData("key")]        // Ctrl+Q does what Exit on the icon does
    [InlineData("key-exit")]
    [InlineData("two-panes")]
    [InlineData("discard")]
    [InlineData("clean")]
    [InlineData("generic")]
    [InlineData("generic-cancel")]
    [InlineData("generic-cancel-watcher")]
    [InlineData("session-ending")]
    [InlineData("update")]
    [InlineData("update-edited")]
    public async Task ClosingRespectsUnsavedDocuments(string scenario)
    {
        // Each WPF Application needs its own process, including when other UI tests run first.
        string assembly = typeof(WindowCloseTests).Assembly.Location.Replace("'", "''");
        string application = typeof(MainWindow).Assembly.Location.Replace("'", "''");
        string assertions = typeof(Assert).Assembly.Location.Replace("'", "''");
        string script = "$ErrorActionPreference = 'Stop'; try { " +
            "[Reflection.Assembly]::LoadFrom('" + application + "') | Out-Null; " +
            "[Reflection.Assembly]::LoadFrom('" + assertions + "') | Out-Null; " +
            "[Reflection.Assembly]::LoadFrom('" + assembly + "') | Out-Null; " +
            "[KillerShell.Tests.Shell.WindowCloseScenario]::Run('" + scenario + "'); exit 0 " +
            "} catch { [Console]::Error.WriteLine($_.Exception.ToString()); exit 1 }";
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -NonInteractive -STA -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        })!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60000))
        {
            process.Kill();
            Assert.Fail("The window-close scenario did not finish.");
        }
        Assert.True(process.ExitCode == 0, $"Scenario {scenario} exited with {process.ExitCode}.\n" + await output + await errors);
    }
}

public static class WindowCloseScenario
{
    // Called by the isolated STA process through its public test entry point.
    public static void Run(string scenario)
    {
        // Routed input normally runs under this context, including asynchronous pane navigation.
        var originalContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        bool byKey = scenario.StartsWith("key", StringComparison.Ordinal);
        bool trayExit = scenario is "tray" or "key";
        bool twoPanes = scenario == "two-panes";
        bool acceptClose = scenario == "discard" || scenario == "clean";
        var settings = new Dictionary<string, string>
        {
            ["EscQuit"] = "quit",
            ["RememberTabs"] = "0",
            ["CheckForUpdatesOnStartup"] = "0",
            ["CloseToTray"] = byKey || scenario.StartsWith("tray", StringComparison.Ordinal) ? "1" : "0"
        };
        int taskbarsClosed = 0;
        MainWindow.CloseTaskbar = () => taskbarsClosed++;
        if (scenario.StartsWith("generic", StringComparison.Ordinal)) settings.Remove("EscQuit");
        if (byKey) settings["ShowWhatsNew"] = "0";   // that card keeps every shortcut waiting
        ThemeManager.GetSetting = key => settings.TryGetValue(key, out string value) ? value : null;
        ThemeManager.SetSetting = (key, value) => settings[key] = value;
        Application.ResourceAssembly = typeof(MainWindow).Assembly;
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        var app = new SessionApplication { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Exception? dispatcherFailure = null;
        app.DispatcherUnhandledException += (_, e) =>
        {
            dispatcherFailure ??= e.Exception;
            e.Handled = true;
        };
        foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/KillerShell;component/" + resource)
            });
        ThemeManager.Initialize();
        MainWindow? window = null;
        var editors = new List<TextEditor>();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        int discardPrompts = 0;
        bool closed = false;
        bool blockedEditsDuringFade = false;
        bool finishing = false;
        timer.Tick += (_, _) =>
        {
            foreach (ConfirmDialog dialog in app.Windows.OfType<ConfirmDialog>().ToArray())
            {
                dialog.Opacity = 0;
                bool discard = ((TextBlock)dialog.FindName("HeadingText")).Text == (string)app.FindResource("Str_Dlg_DiscardMsg");
                if (discard) discardPrompts++;
                bool accept = finishing || acceptClose || ((twoPanes || scenario.StartsWith("update", StringComparison.Ordinal)) && discardPrompts == 1)
                    || (!discard && !scenario.StartsWith("generic-cancel", StringComparison.Ordinal));
                Click(dialog, accept ? "OkButton" : "CancelButton");
            }
        };
        try
        {
            window = new MainWindow { Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
            window.Closed += (_, _) => closed = true;
            window.Closing += (_, _) => blockedEditsDuringFade |= !window.IsEnabled;
            window.Show();
            Pump(TimeSpan.FromMilliseconds(200));
            if (scenario == "generic-cancel-watcher")
            {
                timer.Start();
                VerifyCanceledCloseKeepsLiveState(window);
                Assert.False(closed);
                return;
            }
            // The icon is there for as long as KillerShell runs, not only while a window is hidden.
            // The key needs no icon, so those two cases also run on a desktop without a notification area.
            if (!byKey) Assert.True(IconShown(), "KillerShell is running and has no notification area icon.");
            if (scenario is "tray-exit" or "key-exit")
            {
                Assert.Equal((true, 0), (window.IsVisible, taskbarsClosed));
                Exit(window);
                Pump(TimeSpan.FromMilliseconds(1000));
                Assert.True(closed);
                return;
            }
            editors.Add(NewDocument(window, "LeftPane"));
            if (twoPanes)
            {
                window.SplitPane();
                editors.Add(NewDocument(window, "RightPane"));
                Pump(TimeSpan.FromMilliseconds(500));
            }
            if (scenario == "clean") editors[0].IsModified = false;
            timer.Start();
            if (scenario.StartsWith("update", StringComparison.Ordinal))
            {
                // Update asks once, then the app stays usable while the new version gets ready.
                var shell = (KillerShell.Features.About.IAboutShell)window;
                Assert.True(shell.ConfirmShutdown());
                Assert.Equal(1, discardPrompts);
                bool edited = scenario == "update-edited";
                if (edited) editors[0].Text = "typed after agreeing";
                bool exited = shell.ExitForUpdate();
                Pump(TimeSpan.FromMilliseconds(300));
                Assert.Equal((!edited, !edited, edited ? 2 : 1), (exited, closed, discardPrompts));
                if (edited) Assert.Equal("typed after agreeing", editors[0].Text);
                return;
            }
            if (scenario == "session-ending")
                Assert.True(app.EndSession().Cancel, "Cancel must veto session ending before shutdown starts.");
            else
                window.Close();
            Pump(TimeSpan.FromMilliseconds(500));
            if (trayExit)
            {
                // A close-to-tray choice saved by an earlier version no longer hides the window: closing asks.
                Assert.Equal(1, discardPrompts);
                Assert.True(window.IsVisible);
                if (byKey) editors[0].TextArea.Focus();
                Exit(window);
                Pump(TimeSpan.FromMilliseconds(500));
            }
            Assert.Equal(scenario == "clean" || scenario == "generic-cancel" ? 0 : twoPanes || trayExit ? 2 : 1, discardPrompts);
            if (acceptClose)
            {
                Assert.True(blockedEditsDuringFade, "Approved close must block typing during the fade.");
                Assert.True(closed, "Accepting discard or closing a clean editor must finish closing.");
                return;
            }
            Assert.False(closed);
            Assert.True(window.IsEnabled, "A canceled close must leave the window editable.");
            foreach (var editor in editors)
            {
                Assert.Equal("unsaved close regression", editor.Text);
                Assert.True(editor.IsModified);
            }
            Assert.False(settings.ContainsKey("Tabs"), "Cancel must not persist an exit session.");
            if (trayExit && !byKey)
            {
                TrayAction("Str_Tray_Open");
                Assert.True(window.IsVisible && IconShown(), "A canceled tray exit took the window or the icon away.");
            }
            if (twoPanes)
            {
                window.Close();
                Pump(TimeSpan.FromMilliseconds(300));
                Assert.Equal(3, discardPrompts);
                Assert.False(closed, "Canceling a later document must not approve a future close.");
            }
        }
        finally
        {
            finishing = true;
            settings["CloseToTray"] = "0";
            if (window != null && !closed)   // an update ended the application with the window
            {
                foreach (var editor in editors) editor.IsModified = false;
                window.Close();
            }
            Pump(TimeSpan.FromMilliseconds(300));
            timer.Stop();
            app.Shutdown();
            Pump(TimeSpan.FromMilliseconds(100));
            SynchronizationContext.SetSynchronizationContext(originalContext);
            if (dispatcherFailure != null) throw new InvalidOperationException("The window dispatcher failed.", dispatcherFailure);
        }
        Assert.Equal(scenario is "tray-exit" or "key-exit" ? 1 : 0, taskbarsClosed);   // only Exit closes the KillerShell taskbar too

        void Exit(MainWindow shown)
        {
            if (!byKey) { TrayAction("Str_Tray_Exit"); return; }
            Assert.True(KillerShell.Tests.Terminal.PaneKeyboardScenario.Raise(Keyboard.FocusedElement as UIElement ?? shown, Key.Q, ModifierKeys.Control).Handled);
        }
    }

    private static void Click(FrameworkElement root, string name) =>
        ((Button)root.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void VerifyCanceledCloseKeepsLiveState(MainWindow window)
    {
        string folder = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var pane = (FrameworkElement)window.FindName("LeftPane");
            var address = (TextBox)pane.FindName("AddressBox");
            var results = (ItemsControl)pane.FindName("ResultsList");
            File.WriteAllText(Path.Combine(folder, "before.txt"), "before close");
            address.Text = folder;
            address.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, Key.Enter)
                { RoutedEvent = Keyboard.KeyDownEvent });
            WaitFor(() => results.Items.OfType<SearchResult>().Any(item => item.FileName == "before.txt"));
            string state = Environment.GetEnvironmentVariable("KS_STATE")!;
            Assert.True(File.Exists(state));
            string oldPalette = File.ReadAllText(state);

            window.Close();
            Pump(TimeSpan.FromMilliseconds(300));

            Assert.True(window.IsVisible);
            Assert.True(File.Exists(state), "Cancel must preserve the shell state file.");
            ThemeManager.ApplyAccent(ThemeManager.Current,
                ThemeManager.AccentChoiceFor(ThemeManager.Current) == Accent.Red ? Accent.Blue : Accent.Red);
            Assert.NotEqual(oldPalette, File.ReadAllText(state));
            File.WriteAllText(Path.Combine(folder, "after.txt"), "after canceled close");
            WaitFor(() => results.Items.OfType<SearchResult>().Any(item => item.FileName == "after.txt"));
        }
        finally { Directory.Delete(folder, true); }
    }

    private static void WaitFor(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition() && watch.Elapsed < TimeSpan.FromSeconds(5)) Pump(TimeSpan.FromMilliseconds(50));
        Assert.True(condition(), "The live folder listing did not update.");
    }

    private static TextEditor NewDocument(MainWindow window, string paneName)
    {
        Click(window, "NewDocRailBtn");
        var pane = (FrameworkElement)window.FindName(paneName);
        var editor = (TextEditor)((ContentControl)pane.FindName("EditorSlot")).Content;
        editor.Text = "unsaved close regression";
        Assert.True(editor.IsModified);
        return editor;
    }

    private sealed class SessionApplication : Application
    {
        public SessionEndingCancelEventArgs EndSession()
        {
            // Windows normally supplies these args; create the OS boundary without signing out.
            var args = (SessionEndingCancelEventArgs)Activator.CreateInstance(typeof(SessionEndingCancelEventArgs),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, new object[] { ReasonSessionEnding.Logoff }, null)!;
            OnSessionEnding(args);
            return args;
        }
    }

    private static void Pump(TimeSpan duration)
    {
        if (Dispatcher.CurrentDispatcher.HasShutdownStarted) return;
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = duration };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static HwndSource TrayWindow() => PresentationSource.CurrentSources.OfType<HwndSource>().Single(source =>
    {
        var title = new StringBuilder(256);
        GetWindowText(source.Handle, title, title.Capacity);
        return title.ToString() == AppInfo.DisplayName + "TrayIcon";
    });

    /// <summary>Asks the notification area itself whether it holds the icon.</summary>
    private static bool IconShown()
    {
        var icon = new NotifyIconId { Size = (uint)Marshal.SizeOf<NotifyIconId>(), Window = TrayWindow().Handle, Id = 1 };
        return Shell_NotifyIconGetRect(ref icon, out _) == 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconId { public uint Size; public IntPtr Window; public uint Id; public Guid Item; }

    [DllImport("shell32.dll")]
    private static extern int Shell_NotifyIconGetRect(ref NotifyIconId icon, out IconPlace place);

    [StructLayout(LayoutKind.Sequential)]
    private struct IconPlace { public int Left, Top, Right, Bottom; }

    private static void TrayAction(string resource)
    {
        var tray = TrayWindow();
        // Deliver the notification area's right-click callback to this process's own tray window.
        SendMessage(tray.Handle, 0x8051, IntPtr.Zero, new IntPtr(0x0205));
        // The tray card's tiles carry their full caption ("Open KillerShell", "Exit") as the accessible name.
        string caption = string.Format((string)Application.Current.FindResource(resource), AppInfo.DisplayName);
        var menu = PresentationSource.CurrentSources.OfType<HwndSource>()
            .SelectMany(source => Descendants(source.RootVisual)).OfType<ContextMenu>()
            .Single(candidate => candidate.IsOpen);
        var tile = CardMenus.Buttons(menu).Single(candidate => System.Windows.Automation.AutomationProperties.GetName(candidate) == caption);
        Assert.True(tile.IsEnabled, $"The tray card's {caption} tile is dimmed.");
        // Clicks the tile the way the mouse does: the kit closes the card, then runs the tile.
        tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject? root)
    {
        if (root == null) yield break;
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
}
