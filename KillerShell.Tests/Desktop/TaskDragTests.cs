using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A taskbar button dragged past others moves as a tab does: it stays under the pointer, the others slide over
/// to make room, and it slides into its place when it is let go. Measured on the strip itself, without a window; with
/// KILLERSHELL_UI_EVIDENCE set, a drag is saved as pictures.</summary>
public sealed class TaskDragTests
{
    [Fact]
    public Task AButtonStaysUnderThePointerAndTheOthersMakeRoom() => RuntimeComponentProcess.Run(nameof(TaskDragScenario), 120000);
}

public static class TaskDragScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            ThemeManager.Apply(Theme.Dark);
            foreach (var edge in new[] { BarEdge.Bottom, BarEdge.Left }) Moves(new BarShape(edge, 40));
            PassesSeveralAtOnce();
            PinsAreShorter();
            GoesToAnotherRow();
            AWindowOpensMeanwhile();
            Motionless(enabled: false, travel: 1);
            Motionless(enabled: true, travel: 0);
            foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 }) Draw(theme);
        }
        finally
        {
            Anim.Enabled = true;
            Anim.Travel = 1;
            app.Shutdown();
        }
    }

    private static void Moves(BarShape shape)
    {
        var bar = new Bar(shape, windows: 4, pins: 0);
        double length = bar.Slot(1) - bar.Slot(0);
        bar.Press(0);
        foreach (double by in new[] { 10.0, 0.3 * length, 0.45 * length })
        {
            bar.DragBy(by);
            Close(by, bar.Seen(0), $"{shape.Edge}: the button after the pointer moved {by}");
        }
        Assert.Equal("1234", bar.Order);
        Assert.Equal(1, bar.Buttons[0].Opacity);

        bar.DragBy(0.55 * length);
        Assert.Equal("2134", bar.Order);
        Close(0.55 * length, bar.Seen(0), shape.Edge + ": the button as it passes another");
        Close(length, bar.Seen(1), shape.Edge + ": the other one, which hasn't started yet");
        var way = bar.Watch(1);
        Assert.True(way.Any(at => at > 0.05 * length && at < 0.95 * length), shape.Edge + ": the other one is never between its two places.");
        Assert.True(way.Zip(way.Skip(1), (one, next) => next <= one + 0.01).All(on => on), shape.Edge + ": the other one turns back on its way.");
        Close(0, bar.Seen(1), shape.Edge + ": the other one, once it is there");
        Close(0.55 * length, bar.Seen(0), shape.Edge + ": the button, all that time");

        // The same place again changes nothing, and going back takes the same way.
        bar.DragBy(0.55 * length);
        Assert.Equal("2134", bar.Order);
        bar.DragBy(0.4 * length);
        Assert.Equal("1234", bar.Order);
        Close(0, bar.Seen(1), shape.Edge + ": the other one, as it starts back");
        bar.Watch(1);
        Close(length, bar.Seen(1), shape.Edge + ": the other one, back again");

        // It can't leave the strip, and slides home when it is let go.
        bar.DragBy(-500);
        Close(0, bar.Seen(0), shape.Edge + ": the button past the start");
        bar.DragBy(0.4 * length);
        bar.Drop();
        Close(0.4 * length, bar.Seen(0), shape.Edge + ": the button as it is let go");
        way = bar.Watch(0);
        Assert.True(way.Any(at => at > 0.02 * length && at < 0.38 * length), shape.Edge + ": the button jumps into its place.");
        Close(0, bar.Seen(0), shape.Edge + ": the button in its place");
        Assert.All(bar.Buttons, button => Assert.True(button.RenderTransform?.Value.IsIdentity != false &&Panel.GetZIndex(button) == 0));

        // Taken up again at once, it stays in the hand while the end of the last drag comes and goes.
        bar.Press(0);
        bar.DragBy(0.4 * length);
        bar.Drop();
        double seen = bar.Seen(0);
        bar.Press(0);
        bar.DragBy(20);
        Pump(400);
        Assert.InRange(bar.Seen(0), 20 + 0.0, 20 + seen + 0.5);
        Assert.NotEqual(0, Panel.GetZIndex(bar.Buttons[0]));
        bar.Drop();
    }

    private static void PassesSeveralAtOnce()
    {
        var bar = new Bar(new BarShape(BarEdge.Bottom, 40), windows: 4, pins: 0);
        double length = bar.Slot(1) - bar.Slot(0);
        bar.Press(0);
        bar.DragBy(2.7 * length);   // one quick move
        Assert.Equal("2341", bar.Order);
        Close(2.7 * length, bar.Seen(0), "the button after a quick move");
        foreach (int other in new[] { 1, 2, 3 }) Close(other * length, bar.Seen(other), "one it passed");
        bar.Drop();
        Pump(400);
        Close(3 * length, bar.Seen(0), "the button in its place");
    }

    private static void PinsAreShorter()
    {
        var bar = new Bar(new BarShape(BarEdge.Bottom, 40), windows: 2, pins: 1);   // 1 is the pin
        double pin = bar.Slot(1);
        Assert.True(pin < 60);
        bar.Press(1);
        double moved = -(pin / 2 + 2);
        for (int again = 0; again < 3; again++)
        {
            bar.DragBy(moved);
            Assert.Equal("213", bar.Order);
            Close(pin + moved, bar.Seen(1), "a long button over a short one");
        }
        bar.Drop();
    }

    private static void GoesToAnotherRow()
    {
        var bar = new Bar(new BarShape(BarEdge.Bottom, 40), windows: 12, pins: 0, rows: 2, along: 960);
        var from = bar.Middle(0);
        int below = bar.Buttons.FindIndex(button => bar.Middle(bar.Buttons.IndexOf(button)).Y > from.Y);
        Assert.InRange(below, 1, 11);
        bar.Strip.Press(bar.Buttons[0], from);
        var to = bar.Middle(below);
        bar.Strip.DragTo(to);
        Assert.NotEqual(0, bar.Strip.Children.IndexOf(bar.Buttons[0]));
        bar.Host.UpdateLayout();
        var box = new Rect(bar.Buttons[0].TranslatePoint(new Point(), bar.Strip), bar.Buttons[0].RenderSize);
        Assert.True(box.Contains(to), $"The button is at {box} and the pointer at {to}.");
        bar.Drop();
    }

    private static void AWindowOpensMeanwhile()
    {
        var bar = new Bar(new BarShape(BarEdge.Bottom, 40), windows: 3, pins: 0, along: 420);
        bar.Press(1);
        bar.DragBy(15);
        double seen = bar.Seen(1);
        bar.OpenAnother();   // the buttons get shorter, and the one in the hand stays there
        Close(seen, bar.Seen(1), "the button while a window opens");
        bar.Drop();
    }

    private static void Motionless(bool enabled, double travel)
    {
        Anim.Enabled = enabled;
        Anim.Travel = travel;
        var bar = new Bar(new BarShape(BarEdge.Bottom, 40), windows: 3, pins: 0);
        double length = bar.Slot(1) - bar.Slot(0);
        bar.Press(0);
        bar.DragBy(0.6 * length);
        Close(0.6 * length, bar.Seen(0), "without motion, the button");
        Close(0, bar.Seen(1), "without motion, the other one");
        bar.Drop();
        Close(length, bar.Seen(0), "without motion, the button let go");
        Anim.Enabled = true;
        Anim.Travel = 1;
    }

    private static void Draw(Theme theme)
    {
        ThemeManager.Apply(theme);
        ThemeManager.LoadDict(theme, Accent.Blue);
        var bar = new Bar(new BarShape(BarEdge.Bottom, 40), windows: 4, pins: 0);
        double length = bar.Slot(1) - bar.Slot(0);
        bar.Press(1);
        bar.DragBy(0.35 * length);
        Views.Save(bar.Host, "task-drag-1-" + theme, 2);
        bar.DragBy(0.6 * length);
        Pump(40);
        Views.Save(bar.Host, "task-drag-2-" + theme, 2);
        bar.Drop();
        Pump(400);
        Views.Save(bar.Host, "task-drag-3-" + theme, 2);
    }

    private static void Close(double expected, double seen, string what)
        => Assert.True(Math.Abs(expected - seen) < 1, $"{what} is at {seen:0.0} instead of {expected:0.0}.");

    internal static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    /// <summary>A strip that keeps its order as the taskbar does (Bars.Move).</summary>
    private sealed class Bar
    {
        private readonly BarShape _shape;
        private readonly int _pins;
        private int _windows;
        private IReadOnlyList<string> _order = [];
        private Point _from;

        internal TaskStrip Strip { get; }
        internal Border Host { get; }

        /// <summary>The buttons as they were at first.</summary>
        internal List<TaskButton> Buttons { get; }

        internal Bar(BarShape shape, int windows, int pins, int rows = 1, double along = 900)
        {
            _shape = shape;
            _windows = windows;
            _pins = pins;
            Strip = new TaskStrip(new WindowIcons(), Move) { Shape = shape, Rows = rows };
            double across = shape.Size * rows;
            Host = new Border { Child = Strip, Width = shape.Upright ? across : along, Height = shape.Upright ? along : across, UseLayoutRounding = true };
            Host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/KillerShell;component/Desktop/BarStyles.xaml") });
            Host.SetResourceReference(Border.BackgroundProperty, "FooterBackgroundBrush");
            Show();
            Host.Measure(new Size(Host.Width, Host.Height));
            Host.Arrange(new Rect(0, 0, Host.Width, Host.Height));
            Host.UpdateLayout();
            Buttons = [.. Strip.Children.Cast<TaskButton>()];
        }

        internal string Order => string.Concat(Strip.Children.Cast<TaskButton>().Select(button => Buttons.IndexOf(button) + 1));

        internal double Slot(int button) => Along(LayoutSlot(button).TopLeft);

        /// <summary>Where the button is drawn now, from the start of the strip.</summary>
        internal double Seen(int button)
        {
            var part = Buttons[button];
            Host.UpdateLayout();   // as before every frame
            return Along(part.TranslatePoint(new Point(-part.Margin.Left, -part.Margin.Top), Strip));
        }

        internal Point Middle(int button)
        {
            var slot = LayoutSlot(button);
            return new Point(slot.X + slot.Width / 2, slot.Y + slot.Height / 2);
        }

        internal void Press(int button)
        {
            _from = Middle(button);
            Strip.Press(Buttons[button], _from);
        }

        internal void DragBy(double along) => Strip.DragTo(_shape.Upright ? new Point(_from.X, _from.Y + along) : new Point(_from.X + along, _from.Y));

        internal void Drop() => Strip.EndDrag();

        internal void OpenAnother()
        {
            _windows++;
            Show();
            Host.UpdateLayout();
        }

        /// <summary>Where the button is drawn, frame after frame, until every slide is over.</summary>
        internal List<double> Watch(int button)
        {
            var seen = new List<double>();
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 400)
            {
                seen.Add(Seen(button));
                Pump(8);
            }
            return seen;
        }

        private double Along(Point at) => _shape.Upright ? at.Y : at.X;

        private Rect LayoutSlot(int button) => System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(Buttons[button]);

        private IReadOnlyList<TaskGroup> Groups() => TaskGroups.Of(
            [.. Enumerable.Range(1, _windows).Select(i => new OpenWindow(new IntPtr(i), "Window " + i, IntPtr.Zero, false, new TaskApp("app" + i, "App " + i, "")))],
            grouped: false, [.. Enumerable.Range(1, _pins).Select(i => new TaskApp("pin" + i, "Pin " + i, ""))]);

        private void Show() => Strip.Show(TaskOrder.Apply(Groups(), _order), new IntPtr(1));

        private void Move(TaskGroup moved, TaskGroup beside, bool after)
        {
            _order = TaskOrder.Move(_order, TaskOrder.Apply(Groups(), _order), moved.Key, beside.Key, after);
            Show();
        }
    }
}
