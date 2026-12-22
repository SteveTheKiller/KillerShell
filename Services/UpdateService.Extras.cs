namespace KillerShell.Services
{
    /// <summary>APP-OWNED: how KillerShell updates on the shared update stack (Services/UpdateService.cs).</summary>
    internal static partial class UpdateService
    {
        static partial void ChooseUpdateTarget(UpdateTarget target) => target.FinishesItself = true;
    }
}
