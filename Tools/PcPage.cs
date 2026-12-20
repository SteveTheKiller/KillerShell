using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>One page of the PC Settings tab: cards of labeled settings down a single column, or one table.</summary>
    internal abstract class PcPage : Grid
    {
        /// <summary>Names the page on the command line, as in --pcsettings:power.</summary>
        internal abstract string Id { get; }
        internal abstract string NameKey { get; }
        internal abstract int Glyph { get; }
        /// <summary>The ms-settings: page that has what this one leaves to Windows.</summary>
        internal abstract string WindowsPage { get; }

        /// <summary>True for a page that takes the whole room and scrolls by itself, as a table does.</summary>
        internal virtual bool Fills => false;

        /// <summary>Puts a message on the status line, by its resource key.</summary>
        internal Action<string> Report { get; set; } = _ => { };

        /// <summary>Opens a folder in a tab of its own.</summary>
        internal Action<string> OpenFolder { get; set; } = _ => { };

        /// <summary>Reads Windows again. The page is asked each time it comes into view, since Windows' own settings
        /// and other programs change the same things.</summary>
        internal abstract void Refresh();

        internal virtual void Shutdown() => Closed = true;

        protected volatile bool Closed;

        // Windows' services answer these, so they stay off the window's own thread and in the order they were made.
        private Task _work = Task.CompletedTask;
        private bool _filling, _refused;
        private int _latest;

        /// <summary>Makes a change, reads everything again, and shows it. A refusal goes on the status line until something works.</summary>
        protected void Run<T>(Func<bool> change, Func<T> read, Action<T> show)
        {
            int turn = ++_latest;
            _work = _work.ContinueWith(_ =>
            {
                bool done; T state;
                try { done = change(); state = read(); }
                catch (Exception ex)
                {
                    // A service that throws is a refusal, not a reason to take the shell down with it.
                    // The crash log still gets the details.
                    App.WriteCrashLog("pc settings", ex);
                    Dispatcher.BeginInvoke(new Action(() => { if (!Closed) Told(false); }));
                    return;
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Closed) return;
                    Told(done);
                    if (turn != _latest) return;   // a later change is still on its way
                    _filling = true;
                    try { show(state); }
                    finally { _filling = false; }
                }));
            }, TaskScheduler.Default);
        }

        /// <summary>Says on the status line that Windows refused, and takes it back once something works.</summary>
        protected void Told(bool done)
        {
            if (!done || _refused) Report(done ? "Str_Status_Ready" : "Str_Assoc_Failed");
            _refused = !done;
        }

        /// <summary>Fills boxes outside of <see cref="Run"/> without it counting as the user's choice.</summary>
        protected void Quietly(Action fill)
        {
            bool before = _filling;
            _filling = true;
            try { fill(); }
            finally { _filling = before; }
        }

        /// <summary>A box whose choices carry a value. <paramref name="chosen"/> hears of the user's choices only.</summary>
        protected ComboBox Box<T>(string id, Action<T> chosen)
        {
            var box = new ComboBox();
            AutomationProperties.SetAutomationId(box, id);
            box.SelectionChanged += (_, _) => { if (!_filling && (box.SelectedItem as ComboBoxItem)?.Tag is T value) chosen(value); };
            return box;
        }

        protected static void Fill(ComboBox box, IEnumerable<(string Name, object Value)> choices, object? current)
        {
            box.Items.Clear();
            foreach (var (name, value) in choices)
            {
                var item = new ComboBoxItem { Content = name, Tag = value };
                box.Items.Add(item);
                if (value.Equals(current)) box.SelectedItem = item;
            }
            Fit(box);
        }

        /// <summary>Makes a box as wide as its longest choice, so none is cut short when chosen and choosing one moves
        /// nothing: in a row, the control column grows past its usual width for it; on its own, the box takes that width.</summary>
        private static void Fit(ComboBox box)
        {
            if (!box.IsLoaded)
            {
                box.Loaded -= FitWhenLoaded;
                box.Loaded += FitWhenLoaded;
                return;
            }
            // What the box keeps for its padding, border and arrow, read off the laid-out box: the arrow's size is the theme's.
            box.UpdateLayout();
            var shown = Descendants(box).OfType<ContentPresenter>().FirstOrDefault(presenter => presenter.TemplatedParent == box);
            if (shown == null || shown.ActualWidth <= 0) return;
            double frame = box.ActualWidth - shown.ActualWidth;
            // Measured as the box draws it: the window's Display text mode snaps glyphs to whole pixels.
            var probe = new TextBlock
            {
                FontFamily = box.FontFamily, FontSize = box.FontSize, FontStyle = box.FontStyle, FontWeight = box.FontWeight,
                FontStretch = box.FontStretch, FlowDirection = box.FlowDirection,
            };
            TextOptions.SetTextFormattingMode(probe, TextOptions.GetTextFormattingMode(box));
            double longest = box.Items.OfType<ComboBoxItem>().Select(item => item.Content as string).Where(text => !string.IsNullOrEmpty(text))
                .Select(text =>
                {
                    probe.Text = text;
                    probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    return probe.DesiredSize.Width;
                })
                .DefaultIfEmpty(0).Max();
            double need = Math.Ceiling(longest + frame + 1);
            if (box.Parent is Grid row && row.ColumnDefinitions.Count > GetColumn(box))
            {
                var column = row.ColumnDefinitions[GetColumn(box)];
                column.MaxWidth = Math.Max(ControlMaxWidth, need);
                // Room for the longest choice when the row has it, but never so much that the setting's name is pushed out.
                column.MinWidth = Math.Max(ControlMinWidth, Math.Min(need, ControlMaxWidth));
            }
            else
            {
                box.Width = Math.Max(ControlMaxWidth, need);
                // A choice wider than the page still stops at the page's edge, where the box trims it.
                if (box.Parent is FrameworkElement holder)
                    box.SetBinding(MaxWidthProperty, new System.Windows.Data.Binding(nameof(ActualWidth)) { Source = holder });
            }
        }

        protected PcPage()
        {
            // A theme's drop button has its own width, so a theme chosen while the page is open fits the boxes again.
            Loaded += (_, _) => { ThemeManager.ThemeChanged -= FitAgain; ThemeManager.ThemeChanged += FitAgain; };
            Unloaded += (_, _) => ThemeManager.ThemeChanged -= FitAgain;
        }

        private void FitAgain() => Dispatcher.BeginInvoke(new Action(() =>
        {
            foreach (var box in Descendants(this).OfType<ComboBox>()) Fit(box);
        }), System.Windows.Threading.DispatcherPriority.Loaded);

        private static void FitWhenLoaded(object sender, RoutedEventArgs e)
        {
            var box = (ComboBox)sender;
            box.Loaded -= FitWhenLoaded;
            Fit(box);
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                yield return child;
                foreach (var below in Descendants(child)) yield return below;
            }
        }

        protected static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

        protected static string Loc(string key) => Shell.MainWindow.LocStatic(key);

        /// <summary>Related settings on one card, under a heading when they need one.</summary>
        protected static StackPanel Section(string? key, params UIElement[] rows) => Section(key == null ? null : Heading(key), rows);

        /// <summary>The same, for something that has a name of its own, such as a connection.</summary>
        protected static StackPanel NamedSection(string name, params UIElement[] rows) => Section(NamedHeading(name), rows);

        private static StackPanel Section(TextBlock? heading, UIElement[] rows)
        {
            var body = new StackPanel();
            foreach (var row in rows) body.Children.Add(row);
            var section = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            if (heading != null) section.Children.Add(heading);
            var card = ToolTabChrome.Card(body, new Thickness(14, 8, 14, 8));
            ReadableOn98(card);
            section.Children.Add(card);
            return section;
        }

        /// <summary>98SE's cell color is the Performance graphs' black, which its black labels disappear into,
        /// so there a settings card takes the pane's face.</summary>
        private static void ReadableOn98(Border card)
        {
            var style = new Style(typeof(Border));
            style.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("MonitorCellBrush")));
            var retro = new Trigger { Property = TagProperty, Value = Visibility.Visible };
            retro.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("ContentPaneBrush")));
            style.Triggers.Add(retro);
            card.ClearValue(Border.BackgroundProperty);
            card.SetResourceReference(TagProperty, "RetroTabJoinVisibility");   // visible on 98SE alone
            card.Style = style;
        }

        protected static TextBlock Heading(string key)
        {
            var heading = NamedHeading("");
            heading.SetResourceReference(TextBlock.TextProperty, key);
            return heading;
        }

        private static TextBlock NamedHeading(string name)
        {
            var heading = new TextBlock { Text = BidiText.Isolate(name), FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1, 4, 0, 6) };
            heading.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            return heading;
        }

        /// <summary>Something to read that can be selected and copied, such as an address.</summary>
        protected static TextBox Value(string text)
        {
            var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            host.SetValue(FocusableProperty, false);
            var value = new TextBox
            {
                Style = new Style(typeof(TextBox)), Template = new ControlTemplate(typeof(TextBox)) { VisualTree = host },
                Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(-2, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
                FlowDirection = FlowDirection.LeftToRight,   // an address reads left to right in every language
                ContextMenu = (ContextMenu)Application.Current.FindResource("TextInputContextMenu"),
            };
            value.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            value.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.SelectionBrushProperty, "PrimaryBrush");
            return value;
        }

        /// <summary>Something to type in, such as an address.</summary>
        protected static TextBox Field(string id)
        {
            var field = new TextBox { Height = 26, FontSize = 13, Padding = new Thickness(2, 0, 2, 0), VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetAutomationId(field, id);
            return field;
        }

        private static readonly DataTemplate Wrapped = WrappedText();

        private static DataTemplate WrappedText()
        {
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding());
            text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            var template = new DataTemplate { VisualTree = text };
            template.Seal();
            return template;
        }

        /// <param name="chosen">Hears which way the user wants it. The page checks the box once Windows agrees.</param>
        protected static CheckBox Check(string id, string key, Action<bool> chosen)
        {
            var check = new Controls.SwitchBox { Style = (Style)Application.Current.FindResource("ThemeCheck"), FontSize = 13, Margin = new Thickness(4, 4, 0, 4), HorizontalAlignment = HorizontalAlignment.Left };
            check.SetResourceReference(ContentControl.ContentProperty, key);
            // Long words in a narrow window go on a second line, and the box stays on the first.
            check.ContentTemplate = Wrapped;
            check.VerticalContentAlignment = VerticalAlignment.Top;
            AutomationProperties.SetAutomationId(check, id);
            check.AddHandler(Controls.SwitchBox.AskedEvent, new RoutedEventHandler((_, _) => chosen(check.IsChecked != true)));
            return check;
        }

        /// <summary>A slider of whole steps. <paramref name="chosen"/> hears the user's choice once, when a drag ends,
        /// since each change Windows hears about is announced to every window.</summary>
        protected Slider Scale(string id, int min, int max, Action<int> chosen)
        {
            var scale = new Slider { Minimum = min, Maximum = max, SmallChange = 1, LargeChange = Math.Max(1, (max - min) / 5), IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
            scale.SetResourceReference(StyleProperty, "ThinSlider");
            AutomationProperties.SetAutomationId(scale, id);
            bool dragging = false;
            scale.AddHandler(System.Windows.Controls.Primitives.Thumb.DragStartedEvent, new RoutedEventHandler((_, _) => dragging = true));
            scale.AddHandler(System.Windows.Controls.Primitives.Thumb.DragCompletedEvent, new RoutedEventHandler((_, _) => { dragging = false; chosen((int)scale.Value); }));
            scale.ValueChanged += (_, _) => { if (!_filling && !dragging) chosen((int)scale.Value); };
            return scale;
        }

        /// <summary>Shows a value on a slider without it counting as a choice, and leaves one being dragged alone.</summary>
        protected void Put(Slider scale, int value)
        {
            if (scale.IsMouseCaptureWithin) return;
            Quietly(() => scale.Value = value);
        }

        /// <summary>Shows a switch's state without it counting as a choice.</summary>
        protected void Put(CheckBox check, bool on) => Quietly(() => check.IsChecked = on);

        protected static TextBlock Note(string key)
        {
            var note = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            note.SetResourceReference(TextBlock.TextProperty, key);
            note.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            return note;
        }

        protected static Button Action(string id, string key, Action click)
        {
            var button = new Button { Style = (Style)Application.Current.FindResource("OutlineButton"), MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Left };
            button.SetResourceReference(ContentControl.ContentProperty, key);
            AutomationProperties.SetAutomationId(button, id);
            button.Click += (_, _) => click();
            return button;
        }

        /// <summary>Opens a page of Windows Settings, for what KillerShell leaves to it. Tests put their own here.</summary>
        internal static Action<string> OpenWindows { get; set; } = page => ShellOpen.Open("ms-settings:" + page);

        /// <summary>A button to a page of Windows Settings.</summary>
        protected static Button WindowsButton(string id, string key, string page) => Action(id, key, () => OpenWindows(page));

        /// <summary>Asks before something that can't be taken back. Tests put their own here.</summary>
        internal static Func<Window?, string, string, bool> Confirm { get; set; } = (owner, question, button) =>
        {
            var dialog = new Controls.ConfirmDialog(question, "", button) { Owner = owner };
            dialog.DefaultToCancel();
            dialog.ShowDialog();
            return dialog.Confirmed;
        };

        protected bool Agreed(string question, string buttonKey) => Confirm(Window.GetWindow(this), question, Loc(buttonKey));

        /// <summary>Buttons side by side. Ones that don't fit, as in a language with longer words, go on a line of their own.</summary>
        protected static WrapPanel Buttons(params Button[] buttons)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
            foreach (var button in buttons)
            {
                button.Margin = new Thickness(0, 2, 8, 2);
                row.Children.Add(button);
            }
            return row;
        }

        /// <summary>A setting's name with its control beside it, the controls lined up down the page.</summary>
        protected static Grid Row(string key, FrameworkElement control)
        {
            var row = NamedRow("", control);
            var label = (TextBlock)row.Children[0];
            label.SetResourceReference(TextBlock.TextProperty, key);
            // LabeledBy gives no name until something has asked about the label, so a control reached first would have none.
            control.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(TextBlock.Text)) { Source = label });
            return row;
        }

        /// <summary>The widest a control in a row gets (Steve 2026-12-16: a dropdown holding "1:05 PM" ran 460 wide), unless a
        /// dropdown's longest choice needs more (<see cref="Fit"/>).</summary>
        internal const double ControlMaxWidth = 300;
        private const double ControlMinWidth = 200;

        /// <summary>A setting's name over its control, for choices too long to sit beside it.</summary>
        protected static Grid Stacked(string key, FrameworkElement control)
        {
            var row = Row(key, control);
            row.ColumnDefinitions.Clear();
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ((TextBlock)row.Children[0]).Margin = new Thickness(0, 0, 0, 4);
            SetColumn(control, 0);
            SetRow(control, 1);
            // A long choice such as a time zone gets the room it needs (Fit), not the whole page.
            control.HorizontalAlignment = HorizontalAlignment.Left;
            return row;
        }

        /// <summary>A row for something that has a name of its own, such as a program.</summary>
        protected static Grid NamedRow(string name, FrameworkElement control)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4), MinHeight = 26 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            // The control is as wide as a control needs and no wider, at the row's right end; the name takes the rest.
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star), MinWidth = ControlMinWidth, MaxWidth = ControlMaxWidth });
            var label = new TextBlock { Text = BidiText.Isolate(name), FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            AutomationProperties.SetName(control, name);
            SetColumn(control, 1);
            row.Children.Add(label);
            row.Children.Add(control);
            return row;
        }
    }
}
