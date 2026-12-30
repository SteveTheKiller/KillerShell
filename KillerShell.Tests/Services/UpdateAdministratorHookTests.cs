using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    /// <summary>The shared updater leaves KillerShell's own guard to three hooks (TrustedUpdate.Extras.cs). An empty hook does
    /// nothing and says nothing, so these tests fail when one isn't filled.</summary>
    // Sets a process-wide variable, so it runs alone.
    [Collection("Process restart")]
    public class UpdateAdministratorHookTests
    {
        private const string Injected = "COR_ENABLE_PROFILING";

        [Fact]
        public void AllUsersUpdate_IsRefusedBeforeThePermissionPrompt()
        {
            bool prompted = false;
            WithInjectedVariable(() =>
            {
                var error = Assert.Throws<SecurityException>(() => TrustedUpdate.Start("missing.exe", "99.0.0",
                    new UpdateService.Platform { Start = _ => { prompted = true; return null; } }));
                Assert.Contains(Injected, error.Message);
            });
            Assert.False(prompted);
        }

        [Fact]
        public void AdministratorsCopy_StopsBeforeItReadsTheRequest()
        {
            TextWriter errors = Console.Error;
            using var said = new StringWriter();
            int code = 0;
            Console.SetError(said);
            try { WithInjectedVariable(() => code = TrustedUpdate.Apply(Array.Empty<string>())); }
            finally { Console.SetError(errors); }
            Assert.NotEqual(0, code);
            Assert.Contains(Injected, said.ToString());
        }

        [Fact]
        public void AdministratorsPowerShell_GetsNoneOfTheUsersVariables()
        {
            const string own = "KILLERSHELL_HOOK_TEST";
            string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "KillerShellHooks-" + Guid.NewGuid().ToString("N"))).FullName;
            Environment.SetEnvironmentVariable(own, "1");
            try
            {
                string staged = Path.Combine(folder, "staged.exe");
                UpdateImagePublication.RememberVerified(staged, new string('a', 64), new string('b', 40));
                ProcessStartInfo start = TrustedUpdate.Publication(staged, Path.Combine(folder, "KillerShell.exe"), "99.0.0",
                    new string('c', 64), 4242, 1, 4243, 1, new string('d', 40));
                Assert.False(start.Environment.ContainsKey(own));
                Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\Modules"),
                    start.Environment["PSModulePath"]);
            }
            finally
            {
                Environment.SetEnvironmentVariable(own, null);
                Directory.Delete(folder, recursive: true);
            }
        }

        private static void WithInjectedVariable(Action run)
        {
            Environment.SetEnvironmentVariable(Injected, "1");
            try { run(); }
            finally { Environment.SetEnvironmentVariable(Injected, null); }
        }
    }
}
