using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class TaskCardWindowTests
{
    [Fact]
    public Task TheTaskbarCardMovesAWindowBackOntoTheScreen()
        => RuntimeComponentProcess.Run(nameof(TaskCardMoveScenario), 120000);
}

/// <summary>Another program's window, parked off the screen, and the Move tile on its taskbar button's card.</summary>
public static class TaskCardMoveScenario
{
    private const byte Escape = 0x1B, Enter = 0x0D, Right = 0x27;

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.Dark);
        var screen = DesktopNative.Screens().First(s => s.IsMain);
        var status = new TrayStatus(SoundState.None, new NetworkState(NetworkKind.Wired, true, ""), null);
        using var program = Start(out IntPtr window);
        try
        {
            BarTrayScenario.Open(screen, new BarShape(BarEdge.Bottom, 40), status, bar =>
            {
                bar.ShowWindows(new One(window), everywhere: true, grouped: false, [], []);
                BarTrayScenario.Pump(250);
                var parked = DesktopNative.BoundsOf(window);
                Assert.True(parked.Right < screen.Bounds.Left, $"The window starts on the screen, at {parked.Left}.");

                // An ordinary window: Restore doesn't apply, so it leaves its place to Move and the card stays two rows of three.
                WithCard(bar, card =>
                {
                    BarTrayScenario.Save(BarTrayScenario.Root(card), "task-card-move");
                    Assert.Equal(["Minimize", "Maximize", "Move", "New window", "Pin to taskbar", "Close"], Tiles(card).Select(AutomationProperties.GetName));
                    Assert.True(Tile(card, "Move").IsEnabled);
                    Press(card, "Move");
                });
                Assert.Equal(window, DesktopNative.GetForegroundWindow());
                for (int i = 0; i < 10; i++) Key(Right);
                Assert.True(DesktopNative.BoundsOf(window).Left > parked.Left, "The Right arrow didn't move the window.");
                Key(Escape);
                Assert.Equal(parked, DesktopNative.BoundsOf(window));

                WithCard(bar, card => Press(card, "Move"));
                for (int i = 0; i < 400 && DesktopNative.BoundsOf(window).Left < screen.Bounds.Left + 40; i++) Key(Right, 10);
                Key(Enter);
                var moved = DesktopNative.BoundsOf(window);
                Assert.True(moved.Left >= screen.Bounds.Left && moved.Left < screen.Bounds.Right, $"The arrows left the window at {moved.Left}.");
                Assert.Equal((parked.Width, parked.Height), (moved.Width, moved.Height));
                Key(Right);
                Assert.Equal(moved, DesktopNative.BoundsOf(window));   // Enter ended it

                // Windows can't move a maximized or a minimized window either.
                WindowControl.Maximize(window);
                BarTrayScenario.Pump(700);
                WithCard(bar, card =>
                {
                    Assert.Equal(["Restore", "Minimize", "Move", "New window", "Pin to taskbar", "Close"], Tiles(card).Select(AutomationProperties.GetName));
                    Assert.False(Tile(card, "Move").IsEnabled);
                });
                WindowControl.Minimize(window);
                BarTrayScenario.Pump(700);
                WithCard(bar, card =>
                {
                    Assert.Equal(["Restore", "Maximize", "Move", "New window", "Pin to taskbar", "Close"], Tiles(card).Select(AutomationProperties.GetName));
                    Assert.False(Tile(card, "Move").IsEnabled);
                });
            });
        }
        finally { program.Kill(); }
    }

    private static Process Start(out IntPtr window)
    {
        const string script = "Add-Type -AssemblyName System.Windows.Forms; $f = New-Object Windows.Forms.Form; $f.Text = 'Parked'; $f.StartPosition = 'Manual'; " +
            "$f.Location = New-Object Drawing.Point(-900, 200); $f.Size = New-Object Drawing.Size(400, 300); " +
            "$f.Add_Shown({ [Console]::Out.WriteLine($f.Handle.ToInt64()) }); [Windows.Forms.Application]::Run($f)";
        var program = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -STA -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        window = new IntPtr(long.Parse(program.StandardOutput.ReadLine()!));
        return program;
    }

    private static void WithCard(BarWindow bar, Action<ContextMenu> check)
    {
        var button = Inside<TaskButton>(bar).Single();
        button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = Mouse.MouseUpEvent });
        BarTrayScenario.Pump(350);
        var card = PresentationSource.CurrentSources.OfType<PresentationSource>().Select(s => s.RootVisual).OfType<DependencyObject>()
            .SelectMany(Inside<ContextMenu>).Single(menu => menu.IsOpen);
        try { check(card); }
        finally
        {
            card.IsOpen = false;
            BarTrayScenario.Pump(300);
        }
    }

    private static List<Button> Tiles(ContextMenu card) => [.. Inside<Button>(card)];

    private static Button Tile(ContextMenu card, string name) => Tiles(card).Single(tile => AutomationProperties.GetName(tile) == name);

    private static void Press(ContextMenu card, string name) => Tile(card, name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Key(byte key, int wait = 60)
    {
        uint extended = key == Right ? 1u : 0u;
        keybd_event(key, 0, extended, UIntPtr.Zero);
        keybd_event(key, 0, extended | 2u, UIntPtr.Zero);
        BarTrayScenario.Pump(wait);
    }

    private static IEnumerable<T> Inside<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T found) yield return found;
            foreach (var deeper in Inside<T>(child)) yield return deeper;
        }
    }

    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    private sealed class One(IntPtr window) : IOpenWindows
    {
        public IReadOnlyList<OpenWindow> Windows { get; } = [new(window, "Parked", IntPtr.Zero, false, new TaskApp("test.parked", "Parked program", ""))];
        public IReadOnlyList<OpenWindow> Recent => Windows;
        public IntPtr InFront => IntPtr.Zero;
        public event Action? Changed { add { } remove { } }
        public void Dispose() { }
    }
}
