using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

// The Performance Monitor's motion between samples: the third part of PerformanceMonitorControl,
// beside the counters (PerformanceMonitorControl.cs) and the dashboard (PerformanceMonitorLayout.cs).
//
// The counters are still read once a second. What this adds is the second in between: every
// readout counts from what it shows to its new sample, and every graph slides one step left as
// its newest point comes in past the right edge, so the tab moves continuously instead of ticking
// like a clock. The arithmetic is Services/MetricMotion.cs.
//
// Driven by a timer of its own. A Timeline animation is suppressed outright over a remote session,
// and this tab is often watched over one. CompositionTarget.Rendering makes WPF draw at the
// screen's full refresh rate for as long as anybody listens to it, for a graph that moves about ten
// pixels a second. The timer runs only for the second after a sample, only while the tab is on
// screen and only while things may slide (Services/Motion.cs) on a PC with a graphics card.
// Otherwise each new reading is written straight in, with nothing in between.
namespace KillerShell.Tools
{
    internal sealed partial class PerformanceMonitorControl
    {
        private readonly Services.SampleCadence _cadence = new(RefreshInterval.TotalSeconds);

        // Every counted readout, keyed by the element it writes to: a TextBlock for a number, a
        // logical processor's fill for its load, a memory bar column for its share.
        private sealed class Readout
        {
            internal readonly Services.BlendedValue Value = new();
            internal Action<double> Show = null!;
            internal bool Settled;
        }

        private readonly Dictionary<object, Readout> _readouts = [];

        /// <summary>About 21 steps a second, each three ticks of Windows' clock so they come evenly. A graph moves half a
        /// pixel to a pixel in one, and every repaint costs the same however little moved.</summary>
        private static readonly TimeSpan StepTime = TimeSpan.FromMilliseconds(45);
        // A new digit or a new share of the memory bar lays the page out again, which costs more than sliding every graph
        // does, so those take every third step.
        private const int StepsPerLayout = 3;
        private readonly DispatcherTimer _motion = new(DispatcherPriority.Render) { Interval = StepTime };
        private int _step;

        private static double MotionNow() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

        /// <summary>Without a graphics card the processor draws every frame, and the slide alone keeps it
        /// almost fully busy. A test can stand in for either kind of PC.</summary>
        internal static bool GraphicsCard { get; set; } = Desktop.GraphicsHardware.Present;

        /// <summary>False while nobody can see the window: other windows cover it, the PC is locked or the screen is off
        /// (Services/WindowSight.cs). A test can stand in for it.</summary>
        internal static Func<IntPtr, bool> CanBeSeen { get => Services.SeenWatch.CanBeSeen; set => Services.SeenWatch.CanBeSeen = value; }

        // Asked once for each sample, because Windows has to look at every window in front for it.
        private readonly Services.SeenWatch _sight;
        private bool _seen = true;

        // The readings taken while nobody could see the window, as many as a graph shows. They are drawn together once
        // somebody can, so the graphs have no gap.
        private readonly Queue<Services.PerformanceReading> _unseen = new();

        private void KeepUnseen(Services.PerformanceReading reading)
        {
            _unseen.Enqueue(reading);
            if (_unseen.Count > HistorySamples + 1) _unseen.Dequeue();
        }

        private void DrawUnseen()
        {
            _seen = true;
            if (_unseen.Count == 0 || _lifetimeCts.IsCancellationRequested) return;
            while (_unseen.Count > 0) DrawReading(_unseen.Dequeue());
            BeginMotion();
        }

        /// <summary>On screen and worth moving: the PC has a graphics card, the Animations setting lets things
        /// slide, and the tab is loaded, visible, in a window that can be seen and is not minimized, and not shut down.</summary>
        private bool CanAnimate => _seen && GraphicsCard &&Controls.Anim.Enabled && Controls.Anim.Travel > 0 && IsLoaded && IsVisible && !_lifetimeCts.IsCancellationRequested
            && Window.GetWindow(this) is { WindowState: not WindowState.Minimized };

        /// <summary>Counts a number readout toward its new sample.</summary>
        private void CountTo(TextBlock block, double value, Func<double, string> format)
            => Blend(block, value, shown =>
            {
                string text = format(shown);
                if (block.Text != text) block.Text = text;   // an unchanged string costs no layout
            });

        private void CountField(MetricTile tile, int index, double value, Func<double, string> format)
        {
            if (index < tile.FieldValueBlocks.Length) CountTo(tile.FieldValueBlocks[index], value, format);
        }

        private void BlendColumn(ColumnDefinition column, double share)
            => Blend(column, share, shown => column.Width = new GridLength(shown, GridUnitType.Star));

        private void Blend(object target, double value, Action<double> show)
        {
            if (!_readouts.TryGetValue(target, out var readout)) _readouts[target] = readout = new Readout();
            readout.Value.Retarget(value, _cadence.LastSample, _cadence.Period);
            readout.Show = show;
            readout.Settled = false;
            // Off screen there is nothing to count through, so the reading lands at once.
            show(CanAnimate ? readout.Value.At(_cadence.LastSample) : value);
        }

        /// <summary>A readout with no number right now. Its count is forgotten, so a reading that
        /// comes back later lands as is instead of counting up from a stale one.</summary>
        private void ShowDash(TextBlock block)
        {
            _readouts.Remove(block);
            block.Text = "-";
        }

        private void ForgetReadouts(MetricTile tile)
        {
            if (tile.TileSummaryText != null) _readouts.Remove(tile.TileSummaryText);
            foreach (var block in tile.LegendValueBlocks) _readouts.Remove(block);
            foreach (var block in tile.FieldValueBlocks) _readouts.Remove(block);
        }

        /// <summary>After every panel has its new sample: move toward it over the next second if
        /// the tab is on screen, otherwise land on it now.</summary>
        private void BeginMotion()
        {
            if (CanAnimate) _motion.Start();
            else SettleMotion();
        }

        private void MoveOneStep()
        {
            double now = MotionNow();
            // Everything started on the latest sample and lasts one period, and the next sample starts the timer again.
            // Minimized, hidden or closed partway through finishes on the new readings at once.
            if (!CanAnimate || now >= _cadence.LastSample + _cadence.Period) SettleMotion();
            else AdvanceMotion(now, layout: ++_step % StepsPerLayout == 0);
        }

        private void SettleMotion()
        {
            _motion.Stop();
            AdvanceMotion(double.PositiveInfinity, layout: true);
        }

        private void AdvanceMotion(double now, bool layout)
        {
            foreach (var pair in _readouts)
            {
                var readout = pair.Value;
                // A processor's fill only changes how strong it is, which moves nothing around it.
                if (readout.Settled || (!layout && pair.Key is not Border)) continue;
                readout.Show(readout.Value.At(now));
                readout.Settled = readout.Value.IsSettled(now);
            }

            foreach (var tile in _tiles)
            {
                if (tile.State is CpuState cs) cs.AggregateGraph.Advance(now);
                foreach (var graph in tile.BigGraphs) graph.Advance(now);
            }
            _sumCpu?.Trace.Advance(now);
            _sumRam?.Trace.Advance(now);
            _sumDisk?.Trace.Advance(now);
            _sumNet?.Trace.Advance(now);
            _sumGpu?.Trace.Advance(now);
        }
    }
}
