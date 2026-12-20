using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>What this PC is. <paramref name="NextName"/> is the name it takes at the next restart, the same one when nobody changed it.</summary>
    internal sealed record PcInfo(string Name, string NextName, string Windows, string Processor, string Memory, string Graphics)
    {
        internal static PcInfo Read()
        {
            var hardware = PerformanceHardwareService.Gather(CancellationToken.None);
            using var version = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            string Said(string name) => Convert.ToString(version?.GetValue(name), CultureInfo.InvariantCulture) ?? "";
            int.TryParse(Said("CurrentBuildNumber"), out int build);
            string windows = string.Join(" ", new[] { Edition(Said("ProductName"), build), Said("DisplayVersion"), $"({build}.{Said("UBR")})" }.Where(part => part.Length > 0));
            return new(NameIn("ActiveComputerName"), NameIn("ComputerName"), windows, hardware.Cpu, Amount(hardware.TotalRamGb, hardware.Ram),
                hardware.Gpus.Count > 0 ? string.Join(", ", hardware.Gpus) : hardware.Gpu);
        }

        /// <summary>The memory's amount, then its kind where that is known. Windows keeps a little back, so 31.9 GB is a 32 GB PC.</summary>
        internal static string Amount(double gigabytes, string kind)
            => gigabytes <= 0 ? kind : kind is "" or "-" ? $"{Math.Round(gigabytes):N0} GB" : $"{Math.Round(gigabytes):N0} GB {kind}";

        private static string NameIn(string key)
        {
            using var name = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\ComputerName\" + key);
            return name?.GetValue("ComputerName") as string ?? Environment.MachineName;
        }

        /// <summary>Windows 11 still calls itself Windows 10 here, so its build number decides.</summary>
        internal static string Edition(string product, int build)
            => build >= 22000 && product.StartsWith("Windows 10", StringComparison.Ordinal) ? "Windows 11" + product.Substring(10) : product;

        /// <summary>A name Windows takes: up to 15 letters, digits and hyphens, not all digits, with no hyphen at either end.</summary>
        internal static bool IsName(string name) => Regex.IsMatch(name, @"\A(?!\d+\z)[A-Za-z0-9]([A-Za-z0-9-]{0,13}[A-Za-z0-9])?\z");

        /// <summary>Gives the PC a name, from its next restart. Waits for the administrator question.</summary>
        internal static bool Rename(string name) => IsName(name) && AdminTask.Run("Rename-Computer -NewName " + PowerShellText.Literal(name) + " -Force");
    }
}
