using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>One page of the PC Settings tab: groups of labeled settings down a single column, or one table.</summary>
    internal abstract class PcPage : Grid
    {
        /// <summary>Names the page on the command line, as in --pcsettings:power.</summary>
        internal abstract string Id { get; }
        internal abstract string NameKey { get; }
        internal abstract int Glyph { get; }
        /// <summary>The ms-settings: page that has what this one leaves to Windows. Empty for a page about KillerShell alone.</summary>
        internal abstract string WindowsPage { get; }

        /// <summary>True for a page that takes the whole room and scrolls by itself, as a table does.</summary>
        internal virtual bool Fills => false;

        /// <summary>What Windows last said, or null before the first answer: false when the PC has no hardware for this page, which
        /// then isn't shown among an entry's others.</summary>
        internal bool? Present { get; private set; }

        /// <summary>This page has what the PC uses right now, so it goes above the others of its entry.</summary>
        internal bool InUse { get; private set; }

        /// <summary><see cref="Present"/> or <see cref="InUse"/> changed.</summary>
        internal event Action? Moved;

        protected void Stands(bool present, bool inUse)
        {
            if (Present == present && InUse == inUse) return;
            (Present, InUse) = (present, inUse);
            Moved?.Invoke();
        }

        /// <summary>False for a page that has to ask Windows before it knows whether the PC has any of it.</summary>
        internal virtual bool AlwaysThere => true;

        /// <summary>Windows has answered at least once, so what is hidden now is hidden for good reason.</summary>
        internal bool Answered { get; private set; }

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
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (Closed) return;
                        if (turn == _latest) Rest(false);
                        Told(false);
                    }));
                    return;
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Closed) return;
                    if (turn == _latest) Rest(done);
                    Told(done);
                    if (turn != _latest) return;   // a later change is still on its way
                    _filling = true;
                    try { show(state); }
                    finally { _filling = false; }
                    Answered = true;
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
            if (box.ActualWidth <= 0)
            {
                box.SizeChanged -= FitWhenLaidOut;
                box.SizeChanged += FitWhenLaidOut;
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
                column.MaxWidth = Math.Max(PcRow.ControlMost, need);
                // Room for the longest choice when the row has it, but never so much that the setting's name is pushed out.
                column.MinWidth = Math.Max(PcRow.ControlLeast, Math.Min(need, PcRow.ControlMost));
            }
            else
            {
                box.Width = Math.Max(PcRow.ControlMost, need);
                // A choice wider than the page still stops at the page's edge, where the box trims it.
                if (box.Parent is FrameworkElement holder)
                    box.SetBinding(MaxWidthProperty, new System.Windows.Data.Binding(nameof(ActualWidth)) { Source = holder });
            }
        }

        protected PcPage()
        {
            SetIsSharedSizeScope(this, true);   // the names beside what is only to read (PcRow.Fact)
            // A theme's drop button has its own width, so a theme chosen while the page is open fits the boxes again.
            Loaded += (_, _) => { ThemeManager.ThemeChanged -= FitAgain; ThemeManager.ThemeChanged += FitAgain; };
            Unloaded += (_, _) => ThemeManager.ThemeChanged -= FitAgain;
        }

        private void FitAgain() => Dispatcher.BeginInvoke(new Action(() =>
        {
            foreach (var box in Descendants(this).OfType<ComboBox>()) Fit(box);
        }), System.Windows.Threading.DispatcherPriority.Loaded);

        private static void FitWhenLaidOut(object sender, SizeChangedEventArgs e)
        {
            var box = (ComboBox)sender;
            box.SizeChanged -= FitWhenLaidOut;
            box.Dispatcher.BeginInvoke(new Action(() => Fit(box)), System.Windows.Threading.DispatcherPriority.Loaded);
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

        /// <summary>A picture from the icon font. What it says is always there in words too, so a screen reader passes it by.</summary>
        /// <param name="brush">Null for the color of the text it stands in, as in a button.</param>
        internal static TextBlock Icon(int glyph, double size = 16, string? brush = "TextBrush")
        {
            var icon = new KillerFamily.Accessibility.Glyph
            {
                Text = ((char)glyph).ToString(), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size, Width = size + 2,
                TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
            };
            if (brush != null) icon.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return icon;
        }

        /// <summary>Something to read that can be selected and copied, such as an address.</summary>
        protected static TextBox Value(string text)
        {
            var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            host.SetValue(FocusableProperty, false);
            var value = new TextBox
            {
                Style = new Style(typeof(TextBox)), Template = new ControlTemplate(typeof(TextBox)) { VisualTree = host },
                Text = text, IsReadOnly = true, IsUndoEnabled = false /* the page's own changes are not the user's to undo */, TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(-2, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
                FlowDirection = FlowDirection.LeftToRight,   // an address reads left to right in every language
            };
            value.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            // As in the kit's DarkTextBox, whose style it doesn't take.
            value.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.SelectionBrushProperty, "TextSelectionBrush");
            value.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.SelectionTextBrushProperty, "TextSelectionTextBrush");
            value.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.SelectionOpacityProperty, "TextSelectionOpacity");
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

        /// <summary>A button with a glyph before its word, which a ring takes the place of while what was pressed is going on
        /// (<see cref="Busy"/>). A press in that time does nothing.</summary>
        /// <param name="main">What the page or card is there for, which is filled with the accent (<see cref="Fill"/>).</param>
        protected static Button Action(string id, string key, int glyph, Action click, bool main = false)
        {
            var mark = new BusyGlyph(glyph, 12, null) { Margin = new Thickness(0, 0, 6, 0) };
            var word = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            word.SetResourceReference(TextBlock.TextProperty, key);
            var button = new Button
            {
                MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Left,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, word } },
            };
            Fill(button, main);
            AutomationProperties.SetAutomationId(button, id);
            button.SetResourceReference(AutomationProperties.NameProperty, key);
            button.Click += (_, _) => { if (mark.Tag == null) click(); };
            return button;
        }

        /// <summary>Fills a page's main button with the accent. The others are gray, and so is a button that every row of a list has.</summary>
        protected static void Fill(Button button, bool main) => button.SetResourceReference(StyleProperty, main ? "PrimaryButton" : "SurfaceButton");

        /// <summary>One for something that takes a moment: its ring turns, and the status line says to wait, until Windows is done.</summary>
        /// <param name="start">Starts it with <see cref="Run"/>, or returns false when it isn't wanted after all.</param>
        protected Button Slow(string id, string key, int glyph, Func<bool> start, bool main = false)
        {
            Button button = null!;
            button = Action(id, key, glyph, () =>
            {
                if (!start()) return;
                BusyUntilDone(button);
                Report(Wait);
                Say(Loc(Wait));
                _waiting = true;
            }, main);
            return button;
        }

        private const string Wait = "Str_Tray_Connecting";   // "Just a moment..."
        private bool _waiting;

        /// <summary>Shows on a button that what it does is going on, or no longer is.</summary>
        protected static void Busy(Button pressed, bool busy)
        {
            var mark = (BusyGlyph)((Panel)pressed.Content).Children[0];
            mark.Tag = busy ? pressed : null;
            mark.Busy(busy);
        }

        // What was pressed and waits for Windows, until it answers.
        private readonly List<Button> _busy = [];

        /// <summary>The same until the work this starts is done, however that ends.</summary>
        protected void BusyUntilDone(Button pressed)
        {
            Busy(pressed, true);
            _busy.Add(pressed);
        }

        private void Rest(bool done)
        {
            foreach (var button in _busy) Busy(button, false);
            _busy.Clear();
            if (!_waiting) return;
            _waiting = false;
            if (done) Report("Str_Status_Ready");   // Told has the word for a refusal
            Say(Loc(done ? "Str_Status_Ready" : "Str_Assoc_Failed"));
        }

        private readonly TextBlock _said = new() { Width = 0, Height = 0, Opacity = 0, IsHitTestVisible = false };

        /// <summary>Reads something out for a screen reader: that work starts, and how it ended.</summary>
        protected void Say(string words)
        {
            if (_said.Parent == null)
            {
                AutomationProperties.SetLiveSetting(_said, AutomationLiveSetting.Polite);
                Children.Add(_said);
            }
            AutomationProperties.SetName(_said, words);
            (UIElementAutomationPeer.FromElement(_said) ?? UIElementAutomationPeer.CreatePeerForElement(_said))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        /// <summary>What is on a page or a part of one, from top to bottom.</summary>
        protected static StackPanel Stack(params UIElement[] parts)
        {
            var stack = new StackPanel();
            foreach (var part in parts) stack.Children.Add(part);
            return stack;
        }

        /// <summary>A group of rows that stand right under each other (<see cref="PcRow"/>).</summary>
        protected static Border Card(params UIElement[] rows) => Around(Stack(rows));

        /// <summary>The place of a group: straight on the pane with no box, as in the family's other Settings windows, and with
        /// room under it.</summary>
        internal static Border Around(FrameworkElement body) => new() { Margin = new Thickness(9, 0, 9, 12), Child = body };

        /// <summary>A group under a heading that folds it, with the button for all that is in it at the far end.</summary>
        protected static Controls.FoldSection Section(string key, Button? all, params UIElement[] rows) => new(key, Card(rows), end: all);

        protected static Controls.FoldSection Section(string key, params UIElement[] rows) => new(key, Card(rows));

        /// <summary>The same for rows that belong to one thing, with that thing's glyph.</summary>
        protected static Controls.FoldSection Section(int glyph, string key, params UIElement[] rows) => new(key, Card(rows), glyph);

        /// <summary>The title over a group, by a name someone gave it.</summary>
        protected static TextBlock TitleFor(string name)
        {
            var words = new TextBlock
            {
                Text = BidiText.Isolate(name), FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(1, 8, 12, 4),
            };
            words.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            return words;
        }

        /// <summary>The first row of a group whose other rows belong to one thing, with that thing's name.</summary>
        protected static PcRow Head(int glyph, string key, params UIElement[] end)
        {
            var head = Named(new PcRow(glyph, "PrimaryBrush", end), key);
            head.Title.FontWeight = FontWeights.SemiBold;
            return head;
        }

        /// <summary>One line that says there is nothing here, or why, where a group would be.</summary>
        protected static PcRow Line(int glyph, string key)
        {
            var line = Named(new PcRow(glyph, "MutedTextBrush"), key);
            line.Title.FontSize = 12;
            line.Title.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            line.Margin = new Thickness(9, 0, 9, 0);   // under the glyphs and words of the groups
            return line;
        }

        /// <summary>Says that a policy has some of the page's settings. The rows it has show a lock.</summary>
        protected static PcRow PolicyLine() => Line(0xE72E, "Str_Pc_Policy");

        /// <summary>A setting's name with its control at the far end.</summary>
        protected static PcRow Set(int glyph, string key, FrameworkElement control) => Named(PcRow.For(glyph, control), key);

        /// <summary>The same for something that has a name of its own, such as a program.</summary>
        protected static PcRow SetFor(int glyph, string name, FrameworkElement control) => Called(PcRow.For(glyph, control), name);

        /// <summary>Something to read and copy, with its name.</summary>
        protected static PcRow Fact(int glyph, string key, TextBox value) => Named(PcRow.Fact(glyph, value), key);

        /// <summary>The same for a name that is the same in every language, such as DNS.</summary>
        protected static PcRow FactFor(int glyph, string name, TextBox value) => Called(PcRow.Fact(glyph, value), name);

        /// <summary>A setting's name over its control, for choices too wide to stand beside it.</summary>
        protected static PcRow Wide(int glyph, string key, FrameworkElement control)
        {
            control.HorizontalAlignment = HorizontalAlignment.Left;
            return Named(new PcRow(glyph).Below(control), key);
        }

        protected static PcRow Named(PcRow row, string key)
        {
            row.Title.SetResourceReference(TextBlock.TextProperty, key);
            return row;
        }

        protected static PcRow Called(PcRow row, string name)
        {
            row.Title.Text = BidiText.Isolate(name);
            return row;
        }

        /// <summary>A switch as a row of its own, its box where the others have their glyph.</summary>
        protected static CheckBox SwitchRow(string id, string key, Action<bool> chosen)
        {
            var check = Check(id, key, chosen);
            check.MinHeight = PcRow.Low;
            check.VerticalContentAlignment = VerticalAlignment.Center;
            check.Margin = new Thickness(4, 0, 0, 0);   // its words line up with the other rows'
            check.SetResourceReference(Control.ForegroundProperty, "TextBrush");   // ticked too: the accent is lost on Trash Polka's ink
            return check;
        }

        /// <summary>How something stands, as a small mark with its word.</summary>
        protected static StackPanel Standing(int glyph, string brush, string key)
        {
            var word = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            word.SetResourceReference(TextBlock.TextProperty, key);
            word.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            var mark = Icon(glyph, 12, brush);
            mark.Margin = new Thickness(0, 0, 4, 0);
            return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { mark, word } };
        }

        /// <summary>Opens a page of Windows Settings, for what KillerShell leaves to it. Tests put their own here.</summary>
        internal static Action<string> OpenWindows { get; set; } = page => ShellOpen.Open("ms-settings:" + page);

        /// <summary>A button to a page of Windows Settings.</summary>
        protected static Button WindowsButton(string id, string key, int glyph, string page)
        {
            var button = Action(id, key, glyph, () => OpenWindows(page));
            // The word on it is what it opens, and this is where.
            button.SetResourceReference(ToolTipProperty, "Str_Pc_OpenWindows");
            button.SetResourceReference(AutomationProperties.HelpTextProperty, "Str_Pc_OpenWindows");
            return button;
        }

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
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            foreach (var button in buttons)
            {
                button.Margin = new Thickness(0, 0, 8, 4);
                row.Children.Add(button);
            }
            return row;
        }

        /// <summary>Something to type in, with the button that takes what was typed. The field has the name of its row.</summary>
        protected static DockPanel With(FrameworkElement field, Button button)
        {
            var both = new DockPanel();
            button.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(button, Dock.Right);
            both.Children.Add(button);
            both.Children.Add(field);
            field.SetBinding(AutomationProperties.NameProperty, new Binding { Path = new PropertyPath(AutomationProperties.NameProperty), Source = both });
            return both;
        }
    }
}
