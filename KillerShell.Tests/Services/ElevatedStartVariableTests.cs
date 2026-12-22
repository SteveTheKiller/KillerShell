using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    // Replaces this process's variables, so it runs alone.
    [Collection("Process restart")]
    public class ElevatedStartVariableTests
    {
        [Fact]
        public void PowerShell_StartsWithACleanListWhenTwoVariablesDifferOnlyByCase()
        {
            string output;
            string[] own = Variables();
            Replace(own.Concat(new[] { "KILLER_CASE=upper", "killer_case=lower" }));
            try
            {
                Assert.Equal(2, Variables().Count(v => v.StartsWith("killer_case=", StringComparison.OrdinalIgnoreCase)));

                ProcessStartInfo start = ElevatedStart.PowerShell("cmd.exe /d /c set");
                start.RedirectStandardOutput = true;
                using var process = Process.Start(start)!;
                output = process.StandardOutput.ReadToEnd();
                Assert.True(process.WaitForExit(30000));
                Assert.Equal(0, process.ExitCode);
            }
            finally { Replace(own); }

            Assert.Equal(own, Variables());
            Assert.Contains("SystemRoot=" + Environment.GetFolderPath(Environment.SpecialFolder.Windows), output, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("killer_case", output, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>This process's variables as Windows has them, in Windows' order, with the hidden ones such as "=C:".</summary>
        private static string[] Variables()
        {
            IntPtr block = GetEnvironmentStrings();
            try
            {
                var found = new List<string>();
                for (IntPtr next = block; Marshal.PtrToStringUni(next) is { Length: > 0 } variable; next += (variable.Length + 1) * 2)
                    found.Add(variable);
                return found.ToArray();
            }
            finally { FreeEnvironmentStrings(block); }
        }

        /// <summary>Replaces them all at once. Setting them one by one can't add a name that differs only by case.</summary>
        private static void Replace(IEnumerable<string> variables)
        {
            IntPtr block = Marshal.StringToHGlobalUni(string.Join("\0", variables) + "\0\0");
            try { if (!SetEnvironmentStrings(block)) throw new Win32Exception(); }
            finally { Marshal.FreeHGlobal(block); }
        }

        [DllImport("kernel32.dll", EntryPoint = "GetEnvironmentStringsW")]
        private static extern IntPtr GetEnvironmentStrings();
        [DllImport("kernel32.dll", EntryPoint = "FreeEnvironmentStringsW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FreeEnvironmentStrings(IntPtr block);
        [DllImport("kernel32.dll", EntryPoint = "SetEnvironmentStringsW", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetEnvironmentStrings(IntPtr block);
    }
}
