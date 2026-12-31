using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Controls;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>Pointing at a taskbar button that is its icon alone says what it is, unless its preview does.</summary>
public sealed class TaskButtonNameTests
{
    [Fact]
    public Task AnIconAloneSaysItsNameWhenThereIsNoPreview() => RuntimeComponentProcess.Run(nameof(TaskButtonNameScenario));
}

public static class TaskButtonNameScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            using var icons = new WindowIcons();
            var strip = new TaskStrip(icons, (_, _, _) => { }) { Shape = new BarShape(BarEdge.Bottom, 40) };
            var program = new TaskApp("mixer", "Mixer", "");
            var open = new TaskGroup("1", program, [new OpenWindow(new IntPtr(1), "Drums - Mixer", IntPtr.Zero, false, program)]);
            var pinned = new TaskGroup("2", new TaskApp("notes", "Notes", ""), []);
            strip.Show([open, pinned], IntPtr.Zero);
            var buttons = strip.Children.OfType<TaskButton>().ToList();

            // The names are on the buttons, except on one that is only pinned.
            Assert.Equal((null, "Notes"), (Said(buttons[0]), Said(buttons[1])));

            strip.Shape = new BarShape(BarEdge.Bottom, 40) { Names = false };
            Assert.Equal(("Drums - Mixer", "Notes"), (Said(buttons[0]), Said(buttons[1])));
            strip.Shape = new BarShape(BarEdge.Left, 40);
            Assert.Equal("Drums - Mixer", Said(buttons[0]));

            // The preview is up by the time the name would come, and is enough.
            Assert.True(ToolTipService.GetInitialShowDelay(buttons[0]) > 400);
            Assert.False(buttons[0].NeedsItsName(previewIsUp: true));

            // A program that closed is only pinned again.
            strip.Show([open with { Windows = [] }, pinned], IntPtr.Zero);
            Assert.Equal("Mixer", Said(buttons[0]));
        }
        finally { app.Shutdown(); }
    }

    /// <summary>What WPF would show: the hint, unless the button turns it down.</summary>
    private static string? Said(TaskButton button)
    {
        var opening = (ToolTipEventArgs)Activator.CreateInstance(typeof(ToolTipEventArgs), BindingFlags.NonPublic | BindingFlags.Instance, null, [true], null)!;
        button.RaiseEvent(opening);
        return opening.Handled ? null : (button.ToolTip as string)?.Trim('\u200E', '\u200F', '\u2066', '\u2067', '\u2068', '\u2069');
    }
}
