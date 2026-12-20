using System;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The printers, which one is the default, and what is waiting in each one's queue.</summary>
    internal sealed class PrintersPage : PcPage
    {
        /// <summary>Where the printers come from. Tests put their own here.</summary>
        internal static Func<IPrinterStore> Store { get; set; } = () => new WindowsPrinters();

        private readonly TextBlock _none = Note("Str_About_None");
        private readonly StackPanel _list = new();
        private readonly CheckBox _managed;
        private IPrinterStore? _store;

        internal PrintersPage()
        {
            _managed = Check("ManagedPrinter", "Str_Pc_ManagedPrinter", on => Change(store => store.SetManaged(on)));
            _none.Visibility = Visibility.Collapsed;
            var all = new StackPanel();
            all.Children.Add(Section(null, _none, _list, Buttons(Action("AddPrinter", "Str_Pc_AddPrinter", () => (_store ??= Store()).Add()))));
            all.Children.Add(Section(null, _managed));
            Children.Add(all);
        }

        internal override string Id => "printers";
        internal override string NameKey => "Str_Pc_Printers";
        internal override int Glyph => 0xE749;
        internal override string WindowsPage => "printers";

        internal override void Refresh() => Change(_ => true);

        private void Change(Func<IPrinterStore, bool> change) => Run(() => change(_store ??= Store()), () => _store!.Read(), Show);

        private void Show(PrinterState state)
        {
            Put(_managed, state.Managed);
            _none.Visibility = Shown(state.Printers.Count == 0);
            _list.Children.Clear();
            foreach (var printer in state.Printers)
            {
                string name = printer.Name;
                var row = new StackPanel();
                var title = new TextBlock { Text = BidiText.Isolate(name), FontSize = 13, TextWrapping = TextWrapping.Wrap };
                title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                row.Children.Add(title);
                var queue = Action("Queue:" + name, "Str_Pc_PrintQueue", () => (_store ??= Store()).OpenQueue(name));
                var remove = Action("RemovePrinter:" + name, "Str_Pc_Remove", () =>
                {
                    if (Agreed(string.Format(Loc("Str_Pc_RemoveAsk"), BidiText.Isolate(name)), "Str_Pc_Remove")) Change(store => store.Remove(name));
                });
                var main = Action("DefaultPrinter:" + name, printer.IsDefault ? "Str_Fonts_Default" : "Str_Pc_MakeDefault", () => Change(store => store.SetDefault(name)));
                main.IsEnabled = !printer.IsDefault;
                row.Children.Add(Buttons(main, queue, remove));
                row.Margin = new Thickness(0, 4, 0, 4);
                _list.Children.Add(row);
            }
        }
    }
}
