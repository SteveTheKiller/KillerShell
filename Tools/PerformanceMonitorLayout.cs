using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Shapes;

// The Performance Monitor's dashboard: what goes where, and how much room it gets. The rest of
// PerformanceMonitorControl owns the counters, the sampling and the Sparkline
// (PerformanceMonitorControl.cs), moving and minimizing the cards (PerformanceMonitorCards.cs)
// and the motion between samples (PerformanceMonitorMotion.cs); nothing here reads a counter.
//
// The designed arrangement, which the user can drag into another order:
//
//   summary strip   one box per kind of hardware: its name, headline number, icon and a bare trace
//   left column     CPU (three fifths of the width), then disks, then every other GPU
//   right column    memory (two fifths), then network adapters, then the remaining GPUs
//
// The two columns flow on their own, so a card sits right under the one above it in its column
// whatever the height of the card beside it. Inside the disk and network panels there is ONE ROW
// PER DEVICE.
//
// Designed as a whole rather than a card per device. A machine with four disks and five network
// adapters used to get nine identical full-size cells, most of them flat lines; here a device
// that is doing nothing is one line of text, and the space goes to whatever is busy.
//
// All of its text is the app face, Killer Sans UI (MonoFont), which 98SE and a font chosen in
// Fonts replace like everywhere else in the app.
namespace KillerShell.Tools
{
    internal sealed partial class PerformanceMonitorControl
    {
        private FillRowsPanel _summaryStrip = null!;
        private StackPanel _panels = null!;
        private ScrollViewer _panelsScroller = null!;

        // The summary strip's tiles. Null for hardware this machine does not have (a server
        // with no GPU counters, a VM with no physical disk), which simply gets no tile.
        private sealed class SummaryTile
        {
            internal TextBlock Value = null!;
            internal SummaryHeader Header = null!;
            internal Sparkline Trace = null!;
        }

        private SummaryTile? _sumCpu, _sumRam, _sumDisk, _sumNet, _sumGpu;
        private SummaryIconGroup _summaryIcons = new();

        /// <summary>
        /// The summary icons show together or not at all. SummaryFit keeps each icon at full size and
        /// shrinks the number beside it, so a box only drops its icon in a very narrow strip, and then
        /// every box drops it rather than one box standing out.
        /// A box's own size never depends on the shared one, so the smallest settles in one pass.
        /// The numbers share the same way: every box shows the smallest size any box needs, so the
        /// strip's numbers are one size. Network's came out smaller than the rest before.
        /// </summary>
        private sealed class SummaryIconGroup
        {
            private readonly List<SummaryHeader> _headers = [];
            private double _shown = Services.SummaryFit.IconLargest;
            private double _shownValue = Services.SummaryFit.ValueLargest;

            internal void Add(SummaryHeader header) => _headers.Add(header);

            /// <summary>The number size every box shows. When it changes, the other boxes measure again.</summary>
            internal double SettleValue(SummaryHeader asking)
            {
                double smallest = _headers.Min(h => h.WantedValue);
                if (smallest != _shownValue)
                {
                    _shownValue = smallest;
                    foreach (var other in _headers)
                        if (!ReferenceEquals(other, asking)) other.InvalidateMeasure();
                }
                return _shownValue;
            }

            /// <summary>The size every box shows. When it changes, the other boxes measure again.</summary>
            internal double Settle(SummaryHeader asking)
            {
                double smallest = _headers.Min(h => h.WantedIcon);
                if (smallest != _shown)
                {
                    _shown = smallest;
                    foreach (var other in _headers)
                        if (!ReferenceEquals(other, asking)) other.InvalidateMeasure();
                }
                return _shown;
            }
        }

        private MetricTile? _cpuTile, _ramTile;
        private readonly List<MetricTile> _diskTiles = [];
        private readonly List<MetricTile> _netTiles = [];

        // ═══════════════════════════════════════════════════════════
        //  SHELLS  -  built with the control, filled once the hardware is known
        // ═══════════════════════════════════════════════════════════
        // The cards' gaps, the same on every theme 98SE included: 2 around each card, so
        // 4 between neighbors, and 6 more inside the page so 8 at its edges. They are this page's own, so
        // they live here instead of in the shared theme files, whose 98SE cells elsewhere stay flush.
        internal static readonly Thickness CardMargin = new(2);
        private static readonly Thickness StripInset = new(6, 6, 6, 0);
        private static readonly Thickness PanelsInset = new(6, 0, 6, 6);

        private FillRowsPanel BuildSummaryStrip()
        {
            // Same side inset as the panels below, so the strip's first and last tiles line up
            // with the panels' outer edges: 8 from the pane with each card's CardMargin.
            _summaryStrip = new FillRowsPanel { Margin = StripInset };
            return _summaryStrip;
        }

        private ScrollViewer BuildPanelsScroller()
        {
            _panels = new StackPanel { Orientation = Orientation.Vertical };

            var scroller = new ScrollViewer
            {
                Content = _panels,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            // ShadowScrollViewer draws the edge shadows under the scrollbar (Controls.xaml).
            scroller.SetResourceReference(FrameworkElement.StyleProperty, "ShadowScrollViewer");
            // PanelsInset: 6 a side so the cards' own 2px CardMargin lands their edges at 8. It is
            // the panel stack's Margin, so it scrolls with the cards. As the scroller's Padding it
            // was a fixed inset (the template puts Padding on the ScrollContentPresenter's Margin),
            // which cut the cards off 4px above the page's foot and left a strip of bare page there.
            _panels.Margin = PanelsInset;
            _panelsScroller = scroller;
            scroller.Loaded += (_, _) => PlaceScrollBar();
            SetResourceReference(ScrollGutterProperty, "MonitorScrollGutter");
            return scroller;
        }

        /// <summary>True while the page's tab is below it. The tab is the page's color and the cards have another one, so the page
        /// then shows under the last cards as it does over the first ones, 8 high, and the tab joins that.</summary>
        internal bool TabBelow
        {
            get => _panelsScroller.Margin.Bottom > 0;
            set { if (value != TabBelow) _panelsScroller.Margin = new Thickness(0, 0, 0, value ? PanelsInset.Bottom + CardMargin.Bottom : 0); }
        }

        /// <summary>The theme's MonitorScrollGutter: the panels' scrollbar lies over the cards' 8px right gutter.</summary>
        private static readonly DependencyProperty ScrollGutterProperty = DependencyProperty.Register(
            "ScrollGutter", typeof(bool), typeof(PerformanceMonitorControl),
            new PropertyMetadata(false, (d, _) => ((PerformanceMonitorControl)d).PlaceScrollBar()));

        /// <summary>
        /// In its own column the bar pushed the cards 12px in from the strip's tiles above. Over the gutter it is
        /// 8 wide, so its thumb is 4 at rest (2 a side) and fills all 8 on hover, and the cards keep their edge.
        /// </summary>
        internal void PlaceScrollBar()
        {
            if (_panelsScroller?.Template?.FindName("PART_VerticalScrollBar", _panelsScroller) is not ScrollBar bar) return;
            if ((bool)GetValue(ScrollGutterProperty))
            {
                Grid.SetColumn(bar, 0);
                bar.HorizontalAlignment = HorizontalAlignment.Right;
                bar.Resources["ScrollBarThickness"] = 8.0;
                bar.Resources["ScrollThumbMargin"] = new Thickness(2, 0, 2, 0);
                bar.Resources["ScrollThumbHoverMargin"] = new Thickness(0);
            }
            else
            {
                Grid.SetColumn(bar, 1);
                bar.HorizontalAlignment = HorizontalAlignment.Stretch;
                bar.Resources.Remove("ScrollBarThickness");
                bar.Resources.Remove("ScrollThumbMargin");
                bar.Resources.Remove("ScrollThumbHoverMargin");
            }
        }

        // ═══════════════════════════════════════════════════════════
        //  DASHBOARD
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// Builds a card for every tile BuildTiles just made, in the designed order, and lays them
        /// out in the order the user left them (PerformanceMonitorCards.cs). Runs once per control:
        /// the hardware list is gathered once, and the finished cards are only ever moved, never
        /// rebuilt, so every graph keeps its history for the life of the tab.
        /// </summary>
        private void BuildDashboard()
        {
            ClearCards();   // PerformanceMonitorCards.cs
            _sumCpu = _sumRam = _sumDisk = _sumNet = _sumGpu = null;
            _summaryIcons = new SummaryIconGroup();

            _cpuTile = _tiles.FirstOrDefault(t => t.Kind == MetricKind.Cpu);
            _ramTile = _tiles.FirstOrDefault(t => t.Kind == MetricKind.Ram);
            _diskTiles.Clear();
            _diskTiles.AddRange(_tiles.Where(t => t.Kind == MetricKind.Disk));
            _netTiles.Clear();
            _netTiles.AddRange(_tiles.Where(t => t.Kind == MetricKind.Network));

            // ── Summary strip ────────────────────────────────────
            // Each tile takes its panel's color, so the eye can go from a number up here to the
            // panel it came from without reading a label.
            if (_cpuTile != null) _sumCpu = AddSummaryTile("cpu", MetricKind.Cpu, "Str_Perf_Cpu", PerformanceGraphBrushes.Cpu, 100);
            if (_ramTile != null) _sumRam = AddSummaryTile("ram", MetricKind.Ram, "Str_Perf_Ram", PerformanceGraphBrushes.Ram, 100);
            if (_diskTiles.Count > 0) _sumDisk = AddSummaryTile("disk", MetricKind.Disk, "Str_Perf_Disk", PerformanceGraphBrushes.DiskRead, 100);
            if (_netTiles.Count > 0) _sumNet = AddSummaryTile("network", MetricKind.Network, "Str_Perf_Network", PerformanceGraphBrushes.NetSend, 0);
            if (_gpuTiles.Count > 0 || _gpuEngineAvailable) _sumGpu = AddSummaryTile("gpu", MetricKind.Gpu, "Str_Perf_Gpu", PerformanceGraphBrushes.Gpu, 100);

            // ── Panels, taking turns down two columns ────────────
            // CPU beside memory, disks beside network adapters, then the GPUs. A card keeps one
            // column unless the user sets it to two (PerformanceMonitorCards.cs).
            if (_cpuTile != null) AddPanelCard(BuildCpuPanel(_cpuTile));
            if (_ramTile != null) AddPanelCard(BuildRamPanel(_ramTile));
            if (_diskTiles.Count > 0) AddPanelCard(BuildDevicePanel("disks", _diskTiles));
            if (_netTiles.Count > 0) AddPanelCard(BuildDevicePanel("network", _netTiles));

            // An adapter is named by its model, so a saved layout finds it again after a restart
            // (its LUID changes every boot).
            foreach (var gpu in _gpuTiles) AddPanelCard(BuildGpuPanel(gpu, UniquePanelId("gpu:" + gpu.Description)));

            ArrangeCards();   // PerformanceMonitorCards.cs
        }

        // ═══════════════════════════════════════════════════════════
        //  SUMMARY STRIP
        // ═══════════════════════════════════════════════════════════
        /// <summary>One box of the strip: the hardware's name small and muted, its headline number
        /// large in its panel's color under it, and a bare trace across the bottom, with the
        /// hardware's large icon in the room the number leaves at the top right. In a narrow box
        /// the icon and then the number shrink (SummaryHeader). The whole box is the handle it is
        /// dragged by; minimized, it keeps its name, number and icon.</summary>
        private SummaryTile AddSummaryTile(string id, MetricKind kind, string labelKey, string brushKey, double fixedScaleMax)
        {
            var label = new TextBlock { FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis };
            label.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            label.SetResourceReference(TextBlock.ForegroundProperty, "MonitorMutedBrush");
            label.SetResourceReference(TextBlock.TextProperty, labelKey);

            var value = new TextBlock
            {
                FontSize = Services.SummaryFit.ValueLargest,
                FontWeight = FontWeights.Bold,
                Text = "-",
                Margin = new Thickness(0, 1, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,   // only past the smallest size
            };
            value.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            value.SetResourceReference(TextBlock.ForegroundProperty, brushKey);

            // The same large icon the panels below carry beside their model names.
            var icon = BuildMetricIcon(kind, Shell.MainWindow.LocStatic(labelKey), Services.SummaryFit.IconLargest);

            // Sized for the widest reading the box can show rather than the one on screen.
            string widest = kind == MetricKind.Network ? FormatThroughput(999.9 * 1024 * 1024) : FormatPercent(100);
            // The disk's own graph below shows bytes, so this one says that it shows time.
            TextBlock? note = null;
            if (kind == MetricKind.Disk)
            {
                note = new TextBlock { FontSize = label.FontSize };
                note.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
                note.SetResourceReference(TextBlock.ForegroundProperty, "MonitorMutedBrush");
                var what = new System.Windows.Documents.Run();
                what.SetResourceReference(System.Windows.Documents.Run.TextProperty, "Str_Perf_ActiveTime");
                note.Inlines.Add(new System.Windows.Documents.Run(" · "));
                note.Inlines.Add(what);
            }
            var header = new SummaryHeader(label, note, value, icon, widest, _summaryIcons);

            var trace = new Sparkline(_cadence, HistorySamples, fixedScaleMax, brushKey);
            trace.MakeBare();
            trace.Host.Height = 26;

            // The strip's boxes share the tallest one's height, so the trace is docked to the box's
            // bottom edge: a box shorter than its row would otherwise leave a gap under its trace.
            var body = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(trace.Host, Dock.Bottom);
            trace.Host.VerticalAlignment = VerticalAlignment.Bottom;
            header.VerticalAlignment = VerticalAlignment.Top;
            body.Children.Add(trace.Host);
            body.Children.Add(header);

            var frame = BuildCard(body);
            trace.Host.Margin = new Thickness(0, 4, 0, 0);
            // In a straight box the trace runs to the left, right and bottom edges, and the name sits 4px from the top-left
            // corner, which gives the number room to be larger. The icon keeps its old spot (SummaryHeader.IconInset).
            // A cut box's edges slant within its outer 8, so there everything keeps clear of those.
            // Set after BuildCard, which gives every other card its 14,10,14,8 inset.
            (frame as CutCard)?.WhenCut(isCut =>
            {
                body.Margin = new Thickness(isCut ? 8 : 0);
                header.Margin = isCut ? new Thickness(0) : new Thickness(4, 4, 4, 0);
            });
            AddStripCard(new DashboardCard(Services.DashboardLayout.Strip, id, frame, [frame], trace.Host));
            return new SummaryTile { Value = value, Header = header, Trace = trace };
        }

        /// <summary>
        /// One tick's worth of headline numbers, after every panel has sampled. Several disks or
        /// GPUs report their BUSIEST one, because the question the strip answers is "is anything
        /// pinned", and an average of one saturated disk and three idle ones says no. Network
        /// adapters add up, because traffic is traffic whichever adapter carried it.
        /// </summary>
        private void UpdateSummary()
        {
            if (_sumCpu != null && _cpuTile != null) SetSummaryPercent(_sumCpu, _cpuTile.Primary);
            if (_sumRam != null && _ramTile != null) SetSummaryPercent(_sumRam, _ramTile.Primary);
            if (_sumDisk != null) SetSummaryPercent(_sumDisk, _diskTiles.Max(t => t.Primary));
            if (_sumGpu != null)
            {
                if (_gpuCounterTiles.Count > 0) SetSummaryPercent(_sumGpu, _gpuCounterTiles.Values.Max(t => t.Primary));
                else
                {
                    _readouts.Remove(_sumGpu.Value);
                    _sumGpu.Header.Show("-");
                }
            }
            if (_sumNet != null)
            {
                double total = _netTiles.Sum(t => t.Primary);
                CountSummary(_sumNet, total, FormatThroughput);
                _sumNet.Trace.Push(total);
            }
        }

        private void SetSummaryPercent(SummaryTile tile, double percent)
        {
            CountSummary(tile, percent, FormatPercent);
            tile.Trace.Push(percent);
        }

        /// <summary>CountTo for a strip box, whose number and unit are drawn as two sizes.</summary>
        private void CountSummary(SummaryTile tile, double value, Func<double, string> format)
            => Blend(tile.Value, value, shown => tile.Header.Show(format(shown)));

        /// <summary>
        /// A summary box's top line: the name and the reading on the left, the icon at the right,
        /// fitted to the box by Services.SummaryFit. The sizes come from the widest reading the
        /// box can show ("100 %", "999.9 MB/s"), not the one on screen, so nothing pulses as the
        /// number counts. Measured from the live fonts, so a theme or Fonts change refits it.
        /// </summary>
        private sealed class SummaryHeader : Panel
        {
            private readonly TextBlock _label, _value;
            private readonly TextBlock? _note;   // what the reading is, beside the name while there is room for all of it
            // The number at the box's size and its unit smaller beside it.
            private readonly System.Windows.Documents.Run _number = new("-"), _unit = new();
            private readonly System.Windows.Documents.InlineUIContainer _gap = new(new Border { UseLayoutRounding = false });
            private readonly StackPanel _reading = new();
            private readonly FrameworkElement _icon;
            private readonly string _widest;
            // How wide each letter of the number is, in the font and the size it has now.
            private readonly Dictionary<char, double> _letters = [];
            private string? _lettersFor;
            private string? _measuredFor;
            private double _readingWidth;
            private string? _shown;

            private readonly SummaryIconGroup _group;

            /// <summary>The icon size this box could fit on its own, before the strip shares the smallest.</summary>
            internal double WantedIcon { get; private set; } = Services.SummaryFit.IconLargest;

            /// <summary>The number size this box could fit on its own, before the strip shares the smallest.</summary>
            internal double WantedValue { get; private set; } = Services.SummaryFit.ValueLargest;

            internal SummaryHeader(TextBlock label, TextBlock? note, TextBlock value, FrameworkElement icon, string widest, SummaryIconGroup group)
            {
                _label = label;
                _note = note;
                _value = value;
                _icon = icon;
                _widest = widest;
                _group = group;
                group.Add(this);
                EvenDigits(value);
                value.Inlines.Clear();
                value.Inlines.Add(_number);
                value.Inlines.Add(_unit);
                _unit.FontSize = value.FontSize * Services.SummaryFit.UnitScale;
                _reading.Children.Add(label);
                _reading.Children.Add(value);
                Children.Add(_reading);
                if (note != null) Children.Add(note);
                Children.Add(icon);
            }

            protected override Size MeasureOverride(Size availableSize)
            {
                var (icon, size) = double.IsInfinity(availableSize.Width)
                    ? (Services.SummaryFit.IconLargest, Services.SummaryFit.ValueLargest)
                    : Services.SummaryFit.Choose(availableSize.Width - IconInset.Width, ReadingWidth());
                WantedIcon = icon;
                WantedValue = size;
                icon = _group.Settle(this);
                size = _group.SettleValue(this);

                // Changed only when they differ: each change costs another layout pass.
                if (_value.FontSize != size)
                {
                    _value.FontSize = size;
                    _unit.FontSize = size * Services.SummaryFit.UnitScale;
                    _reading.InvalidateMeasure();
                }
                HoldNumber();
                var shown = icon > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (_icon.Visibility != shown) _icon.Visibility = shown;
                if (icon > 0 && _icon.Width != icon) _icon.Width = _icon.Height = icon;

                double room = icon > 0 ? icon + Services.SummaryFit.IconGap + IconInset.Width : 0;
                _icon.Measure(new Size(icon, icon));
                _reading.Measure(new Size(Math.Max(0, availableSize.Width - room), availableSize.Height));
                if (_note != null)
                {
                    _note.Measure(new Size(double.PositiveInfinity, availableSize.Height));
                    var fits = _label.DesiredSize.Width + _note.DesiredSize.Width <= availableSize.Width - room ? Visibility.Visible : Visibility.Hidden;
                    if (_note.Visibility != fits) _note.Visibility = fits;
                }
                double width = double.IsInfinity(availableSize.Width) ? _reading.DesiredSize.Width + room : availableSize.Width;
                // The height is the full-size reading's, so a box whose number shrinks to fit (network's
                // "999.9 MB/s") stays as tall as the rest of the strip.
                double full = _label.DesiredSize.Height + _value.Margin.Top + _value.Margin.Bottom + _valueHeight;
                return new Size(width, Math.Max(Math.Max(_reading.DesiredSize.Height, full), icon > 0 ? icon + IconInset.Height : 0));
            }

            /// <summary>The icon's offset from the header's top-right corner. The name moved to 4px from the box's
            /// corner, but the icon stays 14px from the right and 12px from the top, where it sat before.</summary>
            private static readonly Size IconInset = new(10, 8);

            protected override Size ArrangeOverride(Size finalSize)
            {
                double icon = _icon.Visibility == Visibility.Visible ? _icon.Width : 0;
                double room = icon > 0 ? icon + Services.SummaryFit.IconGap + IconInset.Width : 0;
                _reading.Arrange(new Rect(0, 0, Math.Max(0, finalSize.Width - room), finalSize.Height));
                _note?.Arrange(new Rect(_label.DesiredSize.Width, 0, _note.DesiredSize.Width, _note.DesiredSize.Height));
                if (icon > 0) _icon.Arrange(new Rect(finalSize.Width - icon - IconInset.Width, IconInset.Height, icon, icon));
                return finalSize;
            }

            /// <summary>The wider of the name and the widest reading at full size, remeasured
            /// only when the name, a font or the screen's scale changes.</summary>
            private double ReadingWidth()
            {
                double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                string key = _label.Text + "|" + _label.FontFamily.Source + "|" + _value.FontFamily.Source + "|" + dip;
                if (key == _measuredFor) return _readingWidth;
                _measuredFor = key;
                var (number, unit) = Services.SummaryFit.Split(_widest);
                var widest = Text(_value, number, Services.SummaryFit.ValueLargest, dip);
                var widestUnit = Text(_value, unit, Services.SummaryFit.ValueLargest * Services.SummaryFit.UnitScale, dip);
                _valueHeight = widest.Height;
                return _readingWidth = Math.Max(Text(_label, _label.Text, _label.FontSize, dip).WidthIncludingTrailingWhitespace,
                    Services.SummaryFit.Width(number, each => Measured(each, Services.SummaryFit.ValueLargest), room: true) + widestUnit.WidthIncludingTrailingWhitespace);
            }

            /// <summary>Puts the number at the end of the room its widest reading takes, so the decimal point and the unit stay
            /// where they are as digits come and go.</summary>
            private void HoldNumber()
            {
                string key = _value.FontFamily.Source + "|" + _value.FontSize + "|" + TextOptions.GetTextFormattingMode(_value) + "|" + VisualTreeHelper.GetDpi(this).PixelsPerDip;
                if (key != _lettersFor)
                {
                    _lettersFor = key;
                    _letters.Clear();
                }
                double Letter(char each) => _letters.TryGetValue(each, out double known) ? known : _letters[each] = Measured(each, _value.FontSize);
                double before = Math.Max(0, Services.SummaryFit.Width(Services.SummaryFit.Split(_widest).Number, Letter, room: true)
                    - Services.SummaryFit.Width(_number.Text, Letter));
                // In a right-to-left language the unit stands at the number's left, where the digits come and go, so the free
                // room is between the two.
                bool between = _value.FlowDirection == FlowDirection.RightToLeft;
                if (between != (_gap.Parent != null))
                {
                    if (between) _value.Inlines.InsertAfter(_number, _gap);
                    else _value.Inlines.Remove(_gap);
                }
                if (between) ((Border)_gap.Child).Width = before;
                double first = between ? 0 : before;
                if (_value.Padding.Left != first) _value.Padding = new Thickness(first, 0, 0, 0);
            }

            // Digits of one width, where the font has them, and no letter drawn nearer to its neighbor. So a number is as wide
            // as its letters together.
            private static void EvenDigits(TextBlock block)
            {
                System.Windows.Documents.Typography.SetNumeralAlignment(block, FontNumeralAlignment.Tabular);
                System.Windows.Documents.Typography.SetKerning(block, false);
            }

            private double Measured(char each, double size)
            {
                var one = new TextBlock { Text = each.ToString(), FontFamily = _value.FontFamily, FontSize = size, FontWeight = _value.FontWeight, UseLayoutRounding = false };
                EvenDigits(one);
                TextOptions.SetTextFormattingMode(one, TextOptions.GetTextFormattingMode(_value));
                VisualTreeHelper.SetRootDpi(one, VisualTreeHelper.GetDpi(this));
                one.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return one.DesiredSize.Width;
            }

            /// <summary>Shows a reading ("3.9 KB/s", "39 %", "-"): the number at the box's size, the unit smaller.</summary>
            internal void Show(string reading)
            {
                if (reading == _shown) return;   // an unchanged reading costs no layout
                _shown = reading;
                var (number, unit) = Services.SummaryFit.Split(reading);
                if (_number.Text != number) _number.Text = number;
                if (_unit.Text != unit) _unit.Text = unit;
                HoldNumber();
            }

            private double _valueHeight;

            private static FormattedText Text(TextBlock block, string text, double size, double dip)
                => new(text ?? string.Empty, CultureInfo.CurrentUICulture, block.FlowDirection,
                    new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch),
                    size, Brushes.Black, null, TextOptions.GetTextFormattingMode(block), dip);
        }

        // ═══════════════════════════════════════════════════════════
        //  PANEL PIECES
        // ═══════════════════════════════════════════════════════════
        private static FrameworkElement BuildMetricIcon(MetricKind kind, string label, double size)
        {
            string outline = kind switch
            {
                MetricKind.Cpu => "M4,4 H12 V12 H4 Z M6,1 V4 M10,1 V4 M6,12 V15 M10,12 V15 M1,6 H4 M1,10 H4 M12,6 H15 M12,10 H15 M6,6 H10 V10 H6 Z",
                MetricKind.Ram => "M1,4 H15 V11 H1 Z M3,6 H6 V9 H3 Z M9,6 H12 V9 H9 Z M3,11 V14 M5,11 V14 M7,11 V14 M10,11 V14 M12,11 V14 M14,11 V14",
                MetricKind.Disk => "M3,1 H13 V15 H3 Z M11,7 A3,3 0 1 1 5,7 A3,3 0 1 1 11,7 M8,7 L12,11 M5,13 H7 M10,13 H11",
                MetricKind.Network => "M6,1 H10 V5 H6 Z M8,5 V8 M3,8 H13 M3,8 V11 M13,8 V11 M1,11 H5 V15 H1 Z M11,11 H15 V15 H11 Z",
                _ => "M1,2 V14 M1,4 H15 V12 H1 M11,8 A3,3 0 1 1 5,8 A3,3 0 1 1 11,8 M8,5 V11 M5,8 H11 M4,12 V14 H12 V12",
            };
            var path = new Path
            {
                Data = Geometry.Parse(outline), StrokeThickness = 1,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
            path.SetResourceReference(Shape.StrokeProperty, "MonitorTextBrush");
            var canvas = new Canvas { Width = 16, Height = 16 };
            canvas.Children.Add(path);
            var icon = new Viewbox
            {
                Width = size, Height = size, Child = canvas, ToolTip = label,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(icon, label);
            return icon;
        }

        private static FrameworkElement BuildMetricTitle(MetricTile tile, double size)
        {
            var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
            var icon = BuildMetricIcon(tile.Kind, tile.Label, size);
            title.Children.Add(icon);
            var label = new TextBlock
            {
                Text = tile.Label, FontSize = size, FontWeight = FontWeights.Bold,
                Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            };
            label.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            label.SetResourceReference(TextBlock.ForegroundProperty, "MonitorTextBrush");
            title.Children.Add(label);
            return title;
        }

        /// <summary>
        /// A panel's one header line: a large icon in the corner, the hardware's own name beside
        /// it (it says more than "CPU" would, and the icon already says that), and the live
        /// headline on the right. The headline block becomes the tile's TileSummaryText, which is
        /// what the sampling code writes to. It is also the handle the card is dragged by, and
        /// all of the card that is left when it is minimized.
        /// </summary>
        private static Grid BuildPanelHeader(MetricTile tile, double valueSize, string name)
        {
            var icon = BuildMetricIcon(tile.Kind, tile.Label, 28);

            var title = new TextBlock
            {
                FontSize = 14,
                // Non-breaking hyphens keep a part number like DDR4-3200 whole when the name wraps.
                Text = name.Replace('-', '‑'),
                ToolTip = tile.Description,
                // A long hardware name wraps onto a second line rather than losing its end.
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(10, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            title.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            title.SetResourceReference(TextBlock.ForegroundProperty, "MonitorTextBrush");

            var value = new TextBlock
            {
                FontSize = valueSize,
                FontWeight = FontWeights.Bold,
                Text = "-",
                // As wide as its text, also under the name, because KeepNameWordsWhole goes by that width.
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
            };
            value.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            value.SetResourceReference(TextBlock.ForegroundProperty, tile.SummaryBrushKey);
            tile.TileSummaryText = value;

            // One height for every panel header, whatever size its headline is set in, so the
            // titles of the two panels at the top of each pair of columns sit on the same line.
            var header = new Grid { MinHeight = 32, Background = Brushes.Transparent };   // hit-testable across its width
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            SetColumn(title, 1);
            SetColumn(value, 2);
            header.Children.Add(icon);
            header.Children.Add(title);
            header.Children.Add(value);
            KeepNameWordsWhole(header, title, value);
            return header;
        }

        // The name wraps between words, but a word wider than the room beside the headline would be
        // cut in two (DDR4-3200 beside a long memory figure). Then the headline drops under the name
        // instead, and goes back beside it once the panel is wide enough again.
        private static void KeepNameWordsWhole(Grid header, TextBlock title, TextBlock value)
        {
            void Place()
            {
                if (header.ActualWidth <= 0) return;
                double pixels = VisualTreeHelper.GetDpi(title).PixelsPerDip;
                var face = new Typeface(title.FontFamily, title.FontStyle, title.FontWeight, title.FontStretch);
                double word = (title.Text ?? "").Split(' ').Select(w => new FormattedText(w, CultureInfo.CurrentCulture,
                    title.FlowDirection, face, title.FontSize, Brushes.Black, pixels).WidthIncludingTrailingWhitespace).DefaultIfEmpty(0).Max();
                double room = header.ActualWidth - header.ColumnDefinitions[0].ActualWidth - title.Margin.Left - title.Margin.Right;
                bool under = word > room - value.ActualWidth;
                if ((Grid.GetRow(value) == 1) == under) return;
                Grid.SetRow(value, under ? 1 : 0);
                SetColumn(value, under ? 1 : 2);
                value.Margin = under ? new Thickness(title.Margin.Left, 0, 0, 2) : new Thickness(0);
            }
            header.SizeChanged += (_, _) => Place();
            value.SizeChanged += (_, _) => Place();
        }

        // A device row's model, muted beside its title: what tells two disks or two network
        // adapters apart. A long model wraps onto more lines rather than losing its end.
        private static TextBlock BuildDescription(string text)
        {
            var description = new TextBlock
            {
                FontSize = 11,
                Text = text,
                ToolTip = text,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0),
            };
            description.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            description.SetResourceReference(TextBlock.ForegroundProperty, "MonitorMutedBrush");
            return description;
        }

        // A fixed-column strip, not a WrapPanel: equal columns always fit, whatever the panel's
        // width, so the strip's height never changes as the window is resized.
        private static UniformGrid BuildFields(MetricTile tile, int columns)
        {
            var fields = new UniformGrid { Columns = columns, Margin = new Thickness(0, 8, 0, 0) };
            tile.FieldValueBlocks = new TextBlock[tile.FieldLabelKeys.Length];
            for (int i = 0; i < tile.FieldLabelKeys.Length; i++)
            {
                string brushKey = i < tile.FieldBrushKeys.Length ? tile.FieldBrushKeys[i] : "MonitorTextBrush";
                var field = BuildField(tile.FieldLabelKeys[i], brushKey, out var valueBlock);
                field.Margin = new Thickness(0, 0, 12, 4);
                fields.Children.Add(field);
                tile.FieldValueBlocks[i] = valueBlock;
            }
            RefreshDetailFieldValues(tile);
            return fields;
        }

        // ═══════════════════════════════════════════════════════════
        //  CPU
        // ═══════════════════════════════════════════════════════════
        private static DashboardCard BuildCpuPanel(MetricTile tile)
        {
            var cs = (CpuState)tile.State!;

            var body = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            var header = BuildPanelHeader(tile, valueSize: 24, tile.Description);
            body.Children.Add(header);

            var details = new StackPanel();   // everything under the header line, which minimizing folds away
            GraphHeight(cs.AggregateGraph.Host, 132);
            cs.AggregateGraph.Host.Margin = new Thickness(0, 8, 0, 0);
            details.Children.Add(cs.AggregateGraph.Host);

            // The per-processor strip. Hidden until its counters exist (BuildCoreCells): a
            // machine that cannot enumerate them gets the panel without the strip, not an empty
            // caption over nothing.
            cs.CoreStrip = new UniformGrid();
            var coreBlock = new StackPanel { Visibility = Visibility.Collapsed };
            coreBlock.Children.Add(BuildGraphCaption("Str_Perf_LogicalProcessors"));
            coreBlock.Children.Add(cs.CoreStrip);
            details.Children.Add(coreBlock);

            details.Children.Add(BuildFields(tile, columns: 3));
            body.Children.Add(details);
            return new DashboardCard(Services.DashboardLayout.Panels, "cpu", BuildCard(body), [header], details) { Weight = 3 };
        }

        /// <summary>
        /// One square per logical processor, called with the first reading, which names them
        /// (NameCores). Thirty-two to a row at most, so a 64- or 128-thread
        /// machine wraps into rows of readable squares instead of a row of slivers.
        /// </summary>
        private static void BuildCoreCells(CpuState cs)
        {
            int n = cs.CoreNames.Length;
            if (n == 0 || cs.CoreStrip == null) return;

            int rows = (n + 31) / 32;
            cs.CoreStrip.Rows = rows;
            cs.CoreStrip.Columns = (n + rows - 1) / rows;
            cs.CoreStrip.Children.Clear();

            var radius = new CornerRadius(KillerShell.Services.ThemeManager.Radius("SmallCornerRadius", 3));
            cs.CoreFills = new Border[n];
            cs.CoreCells = new FrameworkElement[n];
            for (int i = 0; i < n; i++)
            {
                // The fill is a separate element so its opacity can carry the load without
                // fading the square's outline along with it.
                var fill = new Border { CornerRadius = radius, Opacity = 0.10 };
                fill.SetResourceReference(Border.BackgroundProperty, PerformanceGraphBrushes.Cpu);

                var cell = new Border
                {
                    Height = 20,
                    Margin = new Thickness(1),
                    CornerRadius = radius,
                    BorderThickness = new Thickness(1),
                    Child = fill,
                };
                cell.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");

                cs.CoreFills[i] = fill;
                cs.CoreCells[i] = cell;
                cs.CoreStrip.Children.Add(cell);
            }

            if (cs.CoreStrip.Parent is FrameworkElement block) block.Visibility = Visibility.Visible;
        }

        // ═══════════════════════════════════════════════════════════
        //  MEMORY
        // ═══════════════════════════════════════════════════════════
        private static DashboardCard BuildRamPanel(MetricTile tile)
        {
            var rs = (RamState)tile.State!;

            var body = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            // Smaller than the CPU's headline: this one is "12.4/31.9 GB (39%)", not two digits.
            var header = BuildPanelHeader(tile, valueSize: 14, tile.Description);
            body.Children.Add(header);

            var details = new StackPanel();   // everything under the header line, which minimizing folds away
            var graph = tile.BigGraphs[0];
            GraphHeight(graph.Host, 132);
            graph.Host.Margin = new Thickness(0, 8, 0, 0);
            details.Children.Add(graph.Host);

            // What the total is made of, as one bar: in use, cached, free. Star widths, so the
            // three sizes ARE the three numbers and SampleRamTile only has to set them.
            var bar = new Grid { Height = 12 };
            string[] segmentBrushes = [PerformanceGraphBrushes.Ram, PerformanceGraphBrushes.RamCached, "MonitorMutedBrush"];
            rs.BarColumns = new ColumnDefinition[segmentBrushes.Length];
            for (int i = 0; i < segmentBrushes.Length; i++)
            {
                // Equal thirds until the first sample lands, rather than three zero-width stars.
                rs.BarColumns[i] = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
                bar.ColumnDefinitions.Add(rs.BarColumns[i]);

                var segment = new Border { Opacity = i == 2 ? 0.35 : 1.0 };   // free reads as empty
                segment.SetResourceReference(Border.BackgroundProperty, segmentBrushes[i]);
                SetColumn(segment, i);
                bar.Children.Add(segment);
            }
            var barFrame = new Border
            {
                BorderThickness = new Thickness(1),
                Padding = new Thickness(1),
                Margin = new Thickness(0, 10, 0, 0),
                CornerRadius = new CornerRadius(KillerShell.Services.ThemeManager.Radius("SmallCornerRadius", 3)),
                Child = bar,
            };
            barFrame.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
            details.Children.Add(barFrame);

            details.Children.Add(BuildLegend(out tile.LegendValueBlocks,
                (PerformanceGraphBrushes.Ram, "Str_Perf_InUse"), (PerformanceGraphBrushes.RamCached, "Str_Perf_Cached"),
                ("MonitorMutedBrush", "Str_Perf_Free")));

            details.Children.Add(BuildFields(tile, columns: 2));
            body.Children.Add(details);
            return new DashboardCard(Services.DashboardLayout.Panels, "ram", BuildCard(body), [header], details);
        }

        // ═══════════════════════════════════════════════════════════
        //  DISKS AND NETWORK ADAPTERS  -  one panel per kind, one row per device
        // ═══════════════════════════════════════════════════════════
        /// <summary>Bytes per second below which a device counts as doing nothing. A kilobyte: a
        /// connected adapter chatters a few hundred bytes of broadcast traffic forever, and that
        /// is not activity anyone opened this tab to see.</summary>
        private const double RowActivityBytes = 1024;

        /// <summary>A full history window. Folding any sooner would hide a graph that still has
        /// the burst that opened it on screen.</summary>
        private const int RowIdleTicksToFold = HistorySamples;

        /// <summary>One card for every disk, or every network adapter: a row per device. Any row's
        /// header line picks the card up, and minimizing it holds every row on that line.</summary>
        private static DashboardCard BuildDevicePanel(string id, List<MetricTile> devices)
        {
            var body = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            var handles = new List<FrameworkElement>(devices.Count);

            for (int i = 0; i < devices.Count; i++)
            {
                // Separate devices while keeping the first row close to the panel's edge.
                if (i > 0)
                {
                    var rule = new Border { Height = 1, Opacity = 0.6, Margin = new Thickness(0, 8, 0, 0) };
                    rule.SetResourceReference(Border.BackgroundProperty, "PaneBorderBrush");
                    body.Children.Add(rule);
                }
                body.Children.Add(BuildDeviceRow(devices[i], out var header));
                // 8 under the line. The first row has none above it, and its small icon begins level with the large one
                // on the memory card.
                header.Margin = new Thickness(0, i > 0 ? 8 : 3.5, 0, 0);
                handles.Add(header);
            }
            return new DashboardCard(Services.DashboardLayout.Panels, id, BuildCard(body), [.. handles], details: null, devices);
        }

        /// <summary>
        /// A device's row: its name, model and headline number on one line, and under that its
        /// mirrored graph and the two rates. The part under the line starts folded away and
        /// opens the first time the device does anything (UpdateRowActivity).
        /// </summary>
        private static StackPanel BuildDeviceRow(MetricTile tile, out Grid header)
        {
            // The whole line is top-aligned, the smaller text dropped a little to share the title's
            // baseline, so a model that wraps grows downward and the rest stays on its first line.
            var label = BuildMetricTitle(tile, 12.5);
            label.VerticalAlignment = VerticalAlignment.Top;

            var model = BuildDescription(tile.Description);
            model.Margin = new Thickness(10, 2, 10, 0);
            model.VerticalAlignment = VerticalAlignment.Top;

            var idle = new TextBlock { FontSize = 10.5, Margin = new Thickness(0, 3, 10, 0), VerticalAlignment = VerticalAlignment.Top };
            idle.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            idle.SetResourceReference(TextBlock.ForegroundProperty, "MonitorMutedBrush");
            idle.SetResourceReference(TextBlock.TextProperty, "Str_Perf_Idle");
            tile.RowIdleText = idle;

            var value = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.Bold, Text = "-", VerticalAlignment = VerticalAlignment.Top };
            value.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            value.SetResourceReference(TextBlock.ForegroundProperty, tile.SummaryBrushKey);
            tile.TileSummaryText = value;

            header = new Grid { Background = Brushes.Transparent };   // hit-testable across its width
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            SetColumn(model, 1);
            SetColumn(idle, 2);
            SetColumn(value, 3);
            header.Children.Add(label);
            header.Children.Add(model);
            header.Children.Add(idle);
            header.Children.Add(value);

            var graph = tile.BigGraphs[0];
            GraphHeight(graph.Host, 56);
            graph.Host.Margin = new Thickness(0, 6, 0, 0);

            var detail = new StackPanel { Visibility = Visibility.Collapsed };
            detail.Children.Add(graph.Host);
            detail.Children.Add(tile.Kind == MetricKind.Network
                ? BuildLegend(out tile.LegendValueBlocks,
                    (PerformanceGraphBrushes.NetSend, "Str_Perf_Send"), (PerformanceGraphBrushes.NetReceive, "Str_Perf_Receive"))
                : BuildLegend(out tile.LegendValueBlocks,
                    (PerformanceGraphBrushes.DiskRead, "Str_Perf_ReadSpeed"), (PerformanceGraphBrushes.DiskWrite, "Str_Perf_WriteSpeed")));
            tile.RowGraph = detail;

            var row = new StackPanel();
            row.Children.Add(header);
            row.Children.Add(detail);
            return row;
        }

        /// <summary>
        /// Opens a row the moment its device does something, and folds it again only after a
        /// whole history window of nothing. Asymmetric on purpose: opening late would miss the
        /// start of the activity being looked for, and folding early would flap on a device
        /// that works in bursts.
        /// </summary>
        private static void UpdateRowActivity(MetricTile tile, bool active)
        {
            if (tile.RowGraph == null) return;

            if (active)
            {
                tile.IdleTicks = 0;
                if (!tile.RowExpanded) SetRowExpanded(tile, true);
            }
            else if (tile.RowExpanded && ++tile.IdleTicks >= RowIdleTicksToFold)
            {
                SetRowExpanded(tile, false);
            }
        }

        private static void SetRowExpanded(MetricTile tile, bool expanded)
        {
            tile.RowExpanded = expanded;
            tile.IdleTicks = 0;
            ApplyRowVisibility(tile);
        }

        /// <summary>A minimized card keeps every row on its header line, busy or not; the idle
        /// mark still says which devices are doing nothing.</summary>
        private static void ApplyRowVisibility(MetricTile tile)
        {
            tile.RowGraph?.Visibility = tile.RowExpanded && !tile.Folded ? Visibility.Visible : Visibility.Collapsed;
            tile.RowIdleText?.Visibility = tile.RowExpanded ? Visibility.Collapsed : Visibility.Visible;
        }

        // ═══════════════════════════════════════════════════════════
        //  GPU
        // ═══════════════════════════════════════════════════════════
        /// <summary>Like the CPU and memory cards, named by the adapter's model. Counters that no
        /// adapter claimed have no model to show, so that card is named by what it is and keeps
        /// its LUID for the hover.</summary>
        private static DashboardCard BuildGpuPanel(MetricTile tile, string id)
        {
            var gs = (GpuState)tile.State!;
            var body = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            var header = BuildPanelHeader(tile, valueSize: 24, gs.Unassigned ? tile.Label : tile.Description);
            body.Children.Add(header);

            var details = new StackPanel();   // everything under the header line, which minimizing folds away
            body.Children.Add(details);
            var card = new DashboardCard(Services.DashboardLayout.Panels, id, BuildCard(body), [header], details);
            gs.Card = card;
            if (tile.BigGraphs.Length == 0) return card;
            var util = tile.BigGraphs[0];
            GraphHeight(util.Host, 84);

            if (tile.BigGraphs.Length < 2)
            {
                details.Children.Add(BuildGraphCaption("Str_Perf_Utilization"));
                details.Children.Add(util.Host);
                return card;
            }

            // Utilization beside memory rather than stacked: the card is full width, and two
            // wide shallow graphs over each other spend height the panels above want.
            var memory = tile.BigGraphs[1];
            GraphHeight(memory.Host, 84);

            var graphs = new Grid();
            graphs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            graphs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            graphs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            graphs.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            graphs.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var utilCaption = BuildGraphCaption("Str_Perf_Utilization");
            // The memory graph's caption IS its legend: it names both series and carries their
            // live values, so a second caption would only repeat it.
            var memoryLegend = BuildLegend(out tile.LegendValueBlocks,
                (PerformanceGraphBrushes.Gpu, "Str_Perf_DedicatedMemory"), (PerformanceGraphBrushes.GpuShared, "Str_Perf_SharedMemory"));
            memoryLegend.VerticalAlignment = VerticalAlignment.Bottom;

            graphs.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            graphs.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            graphs.Children.Add(utilCaption);
            graphs.Children.Add(memoryLegend);
            graphs.Children.Add(util.Host);
            graphs.Children.Add(memory.Host);
            PlaceGpuGraphs(graphs, utilCaption, util.Host, memoryLegend, memory.Host, stacked: false);

            // Side by side until a legend item, measured as it reads now, is wider than the
            // memory column: then memory goes under utilization and the legend gets the card's
            // whole width. Measured each time the card or a reading changes width, never a
            // fixed page width. The column's width does not depend on the arrangement, so the
            // switch cannot flip back and forth on its own.
            bool stacked = false;
            void Fit()
            {
                if (graphs.ActualWidth <= 0) return;
                double column = (graphs.ActualWidth - 12) / 2;
                bool stack = memoryLegend.Children.OfType<FrameworkElement>().Any(item => LegendItemWidth(item) > column);
                if (stack == stacked) return;
                stacked = stack;
                PlaceGpuGraphs(graphs, utilCaption, util.Host, memoryLegend, memory.Host, stacked);
            }
            graphs.SizeChanged += (_, _) => Fit();
            foreach (var item in memoryLegend.Children.OfType<FrameworkElement>()) item.SizeChanged += (_, _) => Fit();

            details.Children.Add(graphs);
            return card;
        }

        /// <summary>A legend item's full width on one line: each part is measured at its own
        /// width by the item's horizontal StackPanel, whatever room the legend has.</summary>
        private static double LegendItemWidth(FrameworkElement item)
        {
            double width = item.Margin.Left + item.Margin.Right;
            if (item is Panel panel)
                foreach (var part in panel.Children.OfType<FrameworkElement>())
                    width += part.DesiredSize.Width;
            return width;
        }

        private static void PlaceGpuGraphs(Grid graphs, FrameworkElement utilCaption, FrameworkElement util,
            FrameworkElement legend, FrameworkElement memory, bool stacked)
        {
            // Side by side: captions on row 0, graphs on row 1, memory in column 2. Stacked: one
            // column across the whole card, utilization over memory.
            int span = stacked ? 3 : 1;
            foreach (var part in new[] { utilCaption, util, legend, memory }) Grid.SetColumnSpan(part, span);
            SetColumn(utilCaption, 0);
            SetRow(utilCaption, 0);
            SetColumn(util, 0);
            SetRow(util, 1);
            SetColumn(legend, stacked ? 0 : 2);
            SetRow(legend, stacked ? 2 : 0);
            SetColumn(memory, stacked ? 0 : 2);
            SetRow(memory, stacked ? 3 : 1);
        }
    }
}
