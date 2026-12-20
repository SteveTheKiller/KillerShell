using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace KillerShell.Services
{
    internal sealed record Printer(string Name, bool IsDefault);

    /// <summary><paramref name="Managed"/> is Windows' own habit of making the printer last used the default one.</summary>
    internal sealed record PrinterState(IReadOnlyList<Printer> Printers, bool Managed);

    internal interface IPrinterStore
    {
        PrinterState Read();
        bool SetDefault(string name);
        bool SetManaged(bool on);
        bool Remove(string name);
        void OpenQueue(string name);
        void Add();
    }

    internal sealed class WindowsPrinters : IPrinterStore
    {
        private const string Key = @"Software\Microsoft\Windows NT\CurrentVersion\Windows", Mode = "LegacyDefaultPrinterMode";

        public PrinterState Read()
        {
            var found = new List<Printer>();
            using (var search = new ManagementObjectSearcher("SELECT Name, Default FROM Win32_Printer"))
            using (var all = search.Get())
                foreach (ManagementBaseObject one in all)
                    using (one)
                        found.Add(new((string)one["Name"], one["Default"] is true));
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return new([.. found.OrderBy(printer => printer.Name, StringComparer.CurrentCultureIgnoreCase)], key?.GetValue(Mode) is not 1);
        }

        /// <summary>Choosing one also ends Windows' choosing, or the next print would change it.</summary>
        public bool SetDefault(string name) => SetManaged(false) && SetDefaultPrinter(name);

        public bool SetManaged(bool on)
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            if (key == null) return false;
            key.SetValue(Mode, on ? 0 : 1, RegistryValueKind.DWord);
            return true;
        }

        public bool Remove(string name)
        {
            try
            {
                using var search = new ManagementObjectSearcher("SELECT * FROM Win32_Printer WHERE Name = '" + name.Replace("\\", "\\\\").Replace("'", "\\'") + "'");
                using var all = search.Get();
                bool any = false;
                foreach (ManagementObject one in all)
                    using (one)
                    {
                        one.Delete();
                        any = true;
                    }
                return any;
            }
            catch (ManagementException) { return false; }   // someone else's printer, or one a policy put here
        }

        public void OpenQueue(string name) => Start("/o /n \"" + name.Replace("\"", "") + "\"");
        public void Add() => Start("/il");

        private static void Start(string arguments)
        {
            try
            {
                using var started = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "rundll32.exe"), "printui.dll,PrintUIEntry " + arguments) { UseShellExecute = false });
            }
            catch (Win32Exception) { /* policy blocks it */ }
        }

        [DllImport("winspool.drv", CharSet = CharSet.Unicode, EntryPoint = "SetDefaultPrinterW", SetLastError = true)]
        private static extern bool SetDefaultPrinter(string name);
    }
}
