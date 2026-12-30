using System.Diagnostics;

namespace KillerShell.Services
{
    /// <summary>APP-OWNED: KillerShell guards every step of an update that runs as administrator (ElevatedStart.cs).</summary>
    internal static partial class TrustedUpdate
    {
        /// <summary>The administrator's copy inherits this environment, so it has to be clean first.</summary>
        static partial void OnPermissionPrompt() => ElevatedStart.RefuseInjectedEnvironment();

        static partial void OnAdministrator() => ElevatedStart.Enter();

        static partial void OnPowerShell(ProcessStartInfo start) => ElevatedStart.CleanEnvironment(start);
    }
}
