using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>One page of the PC Settings tab: labeled settings down a single column.</summary>
    internal abstract class PcPage : StackPanel
    {
        /// <summary>Names the page on the command line, as in --pcsettings:power.</summary>
        internal abstract string Id { get; }
        internal abstract string NameKey { get; }
        internal abstract int Glyph { get; }
        /// <summary>The ms-settings: page that has what this one leaves to Windows.</summary>
        internal abstract string WindowsPage { get; }

        /// <summary>Puts a message on the status line, by its resource key.</summary>
        internal Action<string> Report { get; set; } = _ => { };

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
                bool done = change();
                var state = read();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Closed) return;
                    if (!done || _refused) Report(done ? "Str_Status_Ready" : "Str_Assoc_Failed");
                    _refused = !done;
                    if (turn != _latest) return;   // a later change is still on its way
                    _filling = true;
                    try { show(state); }
                    finally { _filling = false; }
                }));
            }, TaskScheduler.Default);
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
        }

        protected static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

        protected static string Loc(string key) => Shell.MainWindow.LocStatic(key);

        protected static TextBlock Heading(string key)
        {
            var heading = NamedHeading("");
            heading.SetResourceReference(TextBlock.TextProperty, key);
            return heading;
        }

        /// <summary>A heading for something that has a name of its own, such as a connection.</summary>
        protected static TextBlock NamedHeading(string name)
        {
            var heading = new TextBlock { Text = BidiText.Isolate(name), FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 4) };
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
                Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(-2, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
                FlowDirection = FlowDirection.LeftToRight,   // an address reads left to right in every language
                ContextMenu = (ContextMenu)Application.Current.FindResource("TextInputContextMenu"),
            };
            value.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            value.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.SelectionBrushProperty, "PrimaryBrush");
            return value;
        }

        protected static TextBlock Note(string key)
        {
            var note = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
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

        /// <summary>A setting's name over its control, for choices too long to sit beside it.</summary>
        protected static Grid Stacked(string key, FrameworkElement control) => Stack(Row(key, control), control);

        protected static Grid NamedStacked(string name, FrameworkElement control) => Stack(NamedRow(name, control), control);

        private static Grid Stack(Grid row, FrameworkElement control)
        {
            row.ColumnDefinitions.Clear();
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ((TextBlock)row.Children[0]).Margin = new Thickness(0, 0, 0, 4);
            Grid.SetColumn(control, 0);
            Grid.SetRow(control, 1);
            return row;
        }

        /// <summary>A row for something that has a name of its own, such as a program.</summary>
        protected static Grid NamedRow(string name, FrameworkElement control)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            var label = new TextBlock { Text = BidiText.Isolate(name), FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            AutomationProperties.SetName(control, name);
            Grid.SetColumn(control, 1);
            row.Children.Add(label);
            row.Children.Add(control);
            return row;
        }
    }
}
