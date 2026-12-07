using System;
using System.Security;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    // Sets a process-wide variable, so it runs alone.
    [Collection("Process restart")]
    public class ElevatedRelaunchTests
    {
        [Fact]
        public void Info_RefusesWhenTheEnvironmentLoadsAProfiler()
        {
            Environment.SetEnvironmentVariable("COR_ENABLE_PROFILING", "1");
            try
            {
                var ex = Assert.Throws<SecurityException>(() => ElevatedRelaunch.Info(@"C:\x\KillerShell.exe", ""));
                Assert.Contains("COR_ENABLE_PROFILING", ex.Message);
            }
            finally
            {
                Environment.SetEnvironmentVariable("COR_ENABLE_PROFILING", null);
            }
        }

        [Fact]
        public void Info_BuildsARunasStartInACleanEnvironment()
        {
            var psi = ElevatedRelaunch.Info(@"C:\x\KillerShell.exe", "--a");
            Assert.Equal("runas", psi.Verb);
            Assert.Equal("--a", psi.Arguments);
        }

        [Fact]
        public void InjectedVariables_FindsVersionedProfilerPaths()
        {
            var env = new System.Collections.Hashtable
            {
                ["COR_PROFILER_PATH_64"] = @"C:\evil.dll",
                ["DOTNET_ROOT_X64"] = "",
                ["PATH"] = @"C:\Windows",
            };
            Assert.Equal(new[] { "COR_PROFILER_PATH_64" }, ElevatedStart.InjectedVariables(env));
        }

        [Fact]
        public void InjectedVariables_FindsTheFrameworkRuntimeKnobs()
        {
            var env = new System.Collections.Hashtable
            {
                ["APPDOMAIN_MANAGER_ASM"] = "Evil, Version=1.0.0.0",
                ["APPDOMAIN_MANAGER_TYPE"] = "Evil.Manager",
                ["COMPlus_InstallRoot"] = @"C:\Users\x\clr",
                ["COMPLUS_Version"] = "v4.0.30319",
                ["COMPlus_Empty"] = "",
                ["PATH"] = @"C:\Windows",
            };
            Assert.Equal(new[] { "APPDOMAIN_MANAGER_ASM", "APPDOMAIN_MANAGER_TYPE", "COMPlus_InstallRoot", "COMPLUS_Version" },
                         ElevatedStart.InjectedVariables(env));
        }

        [Fact]
        public void InjectedVariables_IgnoresFrameworkKnobsThatLoadNoCode()
        {
            // Tracing and tuning knobs a test or monitoring machine may set; a silent install there must not be refused.
            var env = new System.Collections.Hashtable
            {
                ["COMPlus_ETWEnabled"] = "1",
                ["COMPlus_gcServer"] = "1",
                ["COMPlus_EnableEventLog"] = "1",
                ["COMPlus_AltJit"] = "*",
                ["COMPlus_AltJitName"] = @"C:\Users\x\jit.dll",
            };
            Assert.Equal(new[] { "COMPlus_AltJit", "COMPlus_AltJitName" }, ElevatedStart.InjectedVariables(env));
        }
    }
}
