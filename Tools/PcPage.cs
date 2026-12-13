using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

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

        internal virtual void Shutdown() { }

        protected static string Loc(string key) => Shell.MainWindow.LocStatic(key);

        protected static TextBlock Heading(string key)
        {
            var heading = new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 4) };
            heading.SetResourceReference(TextBlock.TextProperty, key);
            heading.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            return heading;
        }

        protected static TextBlock Note(string key)
        {
            var note = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            note.SetResourceReference(TextBlock.TextProperty, key);
            note.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            return note;
        }

        /// <summary>A setting's name with its control beside it, the controls lined up down the page.</summary>
        protected static Grid Row(string key, FrameworkElement control)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            var label = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            label.SetResourceReference(TextBlock.TextProperty, key);
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            AutomationProperties.SetLabeledBy(control, label);
            Grid.SetColumn(control, 1);
            row.Children.Add(label);
            row.Children.Add(control);
            return row;
        }
    }
}
