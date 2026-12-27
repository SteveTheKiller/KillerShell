using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The printers, which one is the default, and what is waiting in each one's queue.</summary>
    internal sealed class PrintersPage : PcPage
    {
        /// <summary>Where the printers come from. Tests put their own here.</summary>
        internal static Func<IPrinterStore> Store { get; set; } = () => new WindowsPrinters();

        private readonly PcRow _none = Named(new PcRow(0xE749, "MutedTextBrush"), "Str_About_None");
        private readonly StackPanel _list = new();
        private readonly CheckBox _managed;
        private IPrinterStore? _store;

        internal PrintersPage()
        {
            _managed = SwitchRow("ManagedPrinter", "Str_Pc_ManagedPrinter", on => Change(store => store.SetManaged(on)));
            _none.Visibility = Visibility.Collapsed;
            Children.Add(Card(_managed, _none, _list, Buttons(Action("AddPrinter", "Str_Pc_AddPrinter", 0xE710, () => (_store ??= Store()).Add(), main: true))));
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
                var buttons = new List<Button>();
                if (!printer.IsDefault) buttons.Add(Action("DefaultPrinter:" + name, "Str_Pc_MakeDefault", 0xE73E, () => Change(store => store.SetDefault(name))));
                buttons.Add(Action("Queue:" + name, "Str_Pc_PrintQueue", 0xE8FD, () => (_store ??= Store()).OpenQueue(name)));
                buttons.Add(Slow("RemovePrinter:" + name, "Str_Pc_Remove", 0xE74D, () =>
                {
                    if (!Agreed(string.Format(Loc("Str_Pc_RemoveAsk"), BidiText.Isolate(name)), "Str_Pc_Remove")) return false;
                    Change(store => store.Remove(name));
                    return true;
                }));
                foreach (var button in buttons) AutomationProperties.SetHelpText(button, name);   // every row has the same ones
                UIElement[] end = printer.IsDefault ? [Standing(0xE73E, "OkBrush", "Str_Fonts_Default")] : [];
                _list.Children.Add(Called(new PcRow(0xE749, "TextBrush", end).Below(Buttons([.. buttons])), name));
            }
        }
    }
}
