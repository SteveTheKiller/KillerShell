using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Interop;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;
using static KillerShell.Tests.Terminal.BarTrayScenario;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class BarOnTopWindowTests
{
    [Fact]
    public Task TheBarMakesWayForAnAppThatFillsTheScreenAndComesBack()
        => RuntimeComponentProcess.Run(nameof(BarOnTopScenario), 120000);
}

/// <summary>Where the bar is while other windows come and go, and that it puts itself right when it isn't there.</summary>
public static class BarOnTopScenario
{
    private const int NoSize = 1, NoMove = 2, NoOrder = 4, NoActivate = 0x10;
    private static readonly IntPtr AtTheBack = new(1);

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.Dark);
        var screen = DesktopNative.Screens().First(s => s.IsMain);
        void WithBar(Action<BarWindow> check) => Open(screen, new BarShape(BarEdge.Bottom, 40),
            new TrayStatus(SoundState.None, new NetworkState(NetworkKind.None, false, ""), null), check);

        WithBar(bar => ComesBackWhenWindowsWontRaiseIt(bar, screen));
        WithBar(PutsItselfRight);
        WithBar(bar => ShowsWithTheKeyboardOnIt(bar, screen));
        WithBar(bar => StaysOnTop(bar, screen));
        WithDesktop(() => WithBar(StaysInFrontOfTheDesktop));
        StopsListening();
    }

    /// <summary>A call from Windows while the taskbar's process ends is a crash.</summary>
    private static void StopsListening()
    {
        int looks = 0;
        void AnotherWindowInFront() { NotifyWinEvent(3, GetDesktopWindow(), 0, 0); Pump(600); }   // EVENT_SYSTEM_FOREGROUND
        BarOrder.Start(() => looks++);
        AnotherWindowInFront();
        Assert.NotEqual(0, looks);
        BarOrder.Stop();
        looks = 0;
        AnotherWindowInFront();
        Assert.Equal(0, looks);
    }

    /// <summary>On some PCs a bar that went to the back can't get above the other windows again: Windows takes the call and
    /// leaves it where it is.</summary>
    private static void ComesBackWhenWindowsWontRaiseIt(BarWindow bar, DesktopNative.Screen screen)
    {
        var handle = new WindowInteropHelper(bar).Handle;
        using var _ = new WontRaise(handle);
        foreach (bool said in new[] { true, false })
        {
            using (var full = Full("full screen", screen))
            {
                ToFront(full);
                Say(handle, full: true);
                Pump(900);
                Assert.False(Shows(handle), "The bar is over an app that fills the screen.");
            }
            if (said) Say(handle, full: false);
            Pump(900);
            Assert.True(Shows(handle), $"The app that filled the screen is gone, and so is the bar (said: {said}).");
        }
    }

    /// <summary>Whatever another program does to it, with nothing else happening that would have the bar look.</summary>
    private static void PutsItselfRight(BarWindow bar)
    {
        var handle = new WindowInteropHelper(bar).Handle;
        var place = DesktopNative.BoundsOf(handle);
        void After(string what, Action done)
        {
            done();
            Pump(2600);
            Assert.True(Shows(handle), $"The bar was {what}, and stayed that way.");
            Assert.Equal(place, DesktopNative.BoundsOf(handle));
        }
        After("put behind the other windows", () => DesktopNative.SetWindowPos(handle, AtTheBack, 0, 0, 0, 0, NoSize | NoMove | NoActivate));
        After("hidden", () => ShowWindow(handle, 0));
        After("moved", () => DesktopNative.SetWindowPos(handle, IntPtr.Zero, 20, 20, 0, 0, NoSize | NoOrder | NoActivate));
    }

    /// <summary>The shortcut puts the keyboard on the bar over a full screen app too, and it can't be used unseen.</summary>
    private static void ShowsWithTheKeyboardOnIt(BarWindow bar, DesktopNative.Screen screen)
    {
        var handle = new WindowInteropHelper(bar).Handle;
        using var full = Full("full screen", screen);
        ToFront(full);
        Say(handle, full: true);
        Pump(900);
        Assert.False(Shows(handle), "The bar is over an app that fills the screen.");
        DesktopNative.TakeTurn();
        bar.TakeKeyboard();
        Pump(900);
        Assert.Equal(handle, DesktopNative.GetForegroundWindow());
        Assert.True(Shows(handle), "The bar has the keyboard and can't be seen.");
        DesktopNative.GiveKeyboardTo(full.Handle);
        Pump(900);
        Assert.False(Shows(handle), "The keyboard is back in the app that fills the screen, and the bar is still over it.");
    }

    /// <summary>KillerShell's own desktop covers the whole screen. A bar that Windows won't raise still belongs in front of it.</summary>
    private static void StaysInFrontOfTheDesktop(BarWindow bar)
    {
        var handle = new WindowInteropHelper(bar).Handle;
        using var _ = new WontRaise(handle);
        DesktopNative.SetWindowPos(handle, AtTheBack, 0, 0, 0, 0, NoSize | NoMove | NoActivate);
        Assert.Contains(Desks.Windows, desk => desk.IsInFrontOf(handle));
        Pump(2600);
        Assert.DoesNotContain(Desks.Windows, desk => desk.IsInFrontOf(handle));
    }

    private static void WithDesktop(Action check)
    {
        string root = Path.Combine(Path.GetTempPath(), "KsBarDesk" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string? before = App.GetSetting(Desks.Setting);
        var folders = Desks.Folders;
        try
        {
            Desks.Folders = () => (root, root);
            App.SetSetting(Desks.Setting, "1");
            Desks.Follow();
            for (int i = 0; i < 40 && !Desks.Cover; i++) Pump(100);
            Assert.True(Desks.Cover, "The desktop didn't show.");
            check();
        }
        finally
        {
            App.SetSetting(Desks.Setting, "0");
            Desks.Follow();
            App.SetSetting(Desks.Setting, before ?? "");
            Desks.Folders = folders;
            Pump(300);
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Windows on such a PC: a window that isn't above the others stays where it is when it asks to be.</summary>
    private sealed class WontRaise : IDisposable
    {
        private readonly HwndSource _source;

        internal WontRaise(IntPtr window) => (_source = HwndSource.FromHwnd(window)!).AddHook(Refuse);

        private static IntPtr Refuse(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int changing = 0x46;   // WM_WINDOWPOSCHANGING, whose WINDOWPOS is two handles, four numbers and the flags
            if (message != changing || Marshal.ReadIntPtr(lParam, IntPtr.Size) == AtTheBack || (DesktopNative.ExtendedStyle(window) & 8) != 0) return IntPtr.Zero;
            int flags = 2 * IntPtr.Size + 4 * sizeof(int);
            Marshal.WriteInt32(lParam, flags, Marshal.ReadInt32(lParam, flags) | NoOrder);
            return IntPtr.Zero;
        }

        public void Dispose() => _source.RemoveHook(Refuse);
    }

    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int how);
    [DllImport("user32.dll")] private static extern void NotifyWinEvent(int what, IntPtr window, int item, int child);
    [DllImport("user32.dll")] private static extern IntPtr GetDesktopWindow();
}
