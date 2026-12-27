using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Controls;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// A menu fades in once, from nothing, in the place where it stays (Services/Motion.cs, FollowMenus). The template's own
/// fade starts first, and the app's takes over before a frame is drawn. Every composed frame of several opens is read here.
/// </summary>
[Trait("Category", "Window")]
public sealed class MenuGlideWindowTests
{
    [Fact]
    public Task AMenuFadesInOnceAndNeverGlides() => RuntimeComponentProcess.Run(nameof(MenuGlideScenario));
}

public static class MenuGlideScenario
{
    private struct Frame { internal double Ms, Opacity, Away; }

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        Motion.FollowMenus();
        var failures = new List<string>();
        foreach (var (enabled, travel) in new[] { (true, 1.0), (true, 0.0), (false, 1.0) })
        {
            Anim.Enabled = enabled;
            Anim.Travel = travel;
            for (int open = 1; open <= 8; open++)
            {
                var frames = Open(app.Dispatcher);
                string trace = $"motion {enabled}, travel {travel}, open {open}: "
                    + string.Join(" | ", frames.Take(8).Select(f => $"{f.Ms:0}ms {f.Opacity:0.00} {f.Away:0.0}px"));
                Console.WriteLine(trace);
                if (frames.Count == 0 || frames[frames.Count - 1].Opacity < 1) failures.Add("never fully shown, " + trace);
                // Opacity only grows: a drop means a second fade started over the first.
                for (int i = 1; i < frames.Count; i++)
                    if (frames[i].Opacity < frames[i - 1].Opacity - 0.001) { failures.Add("the fade started again, " + trace); break; }
                if (frames.Any(f => f.Away > 0.01)) failures.Add("it glided, " + trace);
                if (!enabled && frames.Any(f => f.Opacity > 0.001 && f.Opacity < 0.999)) failures.Add("faded with motion off, " + trace);
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    private static List<Frame> Open(Dispatcher dispatcher)
    {
        var menu = new ContextMenu { Placement = PlacementMode.AbsolutePoint, HorizontalOffset = 200, VerticalOffset = 200, StaysOpen = true };
        for (int i = 0; i < 12; i++) menu.Items.Add(new MenuItem { Header = "Item " + i, InputGestureText = "Ctrl+" + i });
        var frames = new List<Frame>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var loop = new DispatcherFrame();
        void Read(object? sender, EventArgs e)
        {
            if (menu.IsLoaded && menu.Template?.FindName("MenuRoot", menu) is UIElement root)
            {
                var at = root.RenderTransform?.Value ?? Matrix.Identity;
                frames.Add(new Frame { Ms = clock.Elapsed.TotalMilliseconds, Opacity = root.Opacity, Away = Math.Abs(at.OffsetX) + Math.Abs(at.OffsetY) });
            }
            if (clock.ElapsedMilliseconds > 700) loop.Continue = false;
        }
        CompositionTarget.Rendering += Read;
        menu.IsOpen = true;
        Dispatcher.PushFrame(loop);
        CompositionTarget.Rendering -= Read;
        menu.IsOpen = false;
        dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        return frames;
    }
}
