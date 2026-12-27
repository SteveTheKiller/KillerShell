using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A dialog fades out with the answer it was given, whatever is pressed meanwhile, and with animations off it is gone at
/// once. Settings opens again while its old window still fades.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class DialogFadeWindowTests
{
    [Fact]
    public Task ADialogKeepsItsAnswerWhileItFades() => RuntimeComponentProcess.Run(nameof(DialogFadeScenario), 120000);
}

public static class DialogFadeScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        double speed = Anim.Speed;
        try
        {
            Anim.Travel = 1;
            Anim.Speed = Motion.SlowestSpeed;
            Anim.Enabled = true;
            var (dialog, closed) = Open(window);
            Press(dialog.InputBox, Key.Enter);
            Assert.True(dialog.Confirmed);
            Assert.True(dialog.IsVisible && !closed(), "It is gone without a fade.");
            Press(dialog.InputBox, Key.Escape);
            Assert.True(dialog.Confirmed, "Esc during the fade took the answer back.");
            ShellWindowFixture.PumpUntil(closed, diagnostic: () => "The dialog never closed.");
            Assert.True(dialog.Confirmed);

            window.ShowAppSettings();
            var first = MainWindow.PcSettingsWindow!;
            Views.Pump(800);
            Assert.Equal(1, first.RootBorder.Opacity);
            first.Close();
            window.ShowAppSettings();
            var second = MainWindow.PcSettingsWindow!;
            Assert.NotSame(first, second);
            Views.Pump(800);
            Assert.False(first.IsVisible);
            Assert.Same(second, MainWindow.PcSettingsWindow);

            Anim.Enabled = false;
            second.Close();
            Assert.Null(MainWindow.PcSettingsWindow);
            (dialog, closed) = Open(window);
            Assert.Equal(1, dialog.RootBorder.Opacity);
            dialog.Close();
            Assert.True(closed(), "With animations off it still takes time to close.");
        }
        finally
        {
            Anim.Speed = speed;
            Anim.Enabled = true;
        }
    }

    private static (RegistryInputDialog Dialog, Func<bool> Closed) Open(Window owner)
    {
        var dialog = new RegistryInputDialog("Name", "Example", "Rename") { Owner = owner };
        bool closed = false;
        dialog.Closed += (_, _) => closed = true;
        dialog.Show();
        Views.Pump(800);
        return (dialog, () => closed);
    }

    private static void Press(UIElement box, Key key)
    {
        var source = PresentationSource.FromVisual(box)!;
        var preview = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        box.RaiseEvent(preview);
        if (!preview.Handled) box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
    }
}
