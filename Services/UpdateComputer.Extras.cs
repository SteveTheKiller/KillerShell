namespace KillerShell.Services
{
    /// <summary>APP-OWNED: KillerShell's part of the shared updater's Windows side.</summary>
    internal sealed partial class UpdateComputer
    {
        /// <summary>The administrator's copy inherits this environment, so it has to be clean first.</summary>
        static partial void BeforePermissionPrompt() => ElevatedStart.RefuseInjectedEnvironment();
    }
}
