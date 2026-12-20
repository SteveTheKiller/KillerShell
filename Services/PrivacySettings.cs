using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>Something an app has to be let use.</summary>
    internal enum PrivatePart { Camera, Microphone, Location }

    /// <summary>The answer for everyone on the PC, for this account's apps, and for its desktop apps, which Windows counts apart from the Store's.</summary>
    internal sealed record PrivacyState(bool Pc, bool Apps, bool DesktopApps, bool Locked);

    internal interface IPrivacyStore
    {
        PrivacyState Read(PrivatePart part);
    }

    /// <summary>The consent Windows keeps for each of them. One nobody has answered isn't there, and is allowed.
    /// It is only read here: Windows goes on as before when anything but its own Settings writes it.</summary>
    internal sealed class WindowsPrivacy : IPrivacyStore
    {
        private const string Consent = @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";

        public PrivacyState Read(PrivatePart part)
        {
            string path = Consent + part switch { PrivatePart.Camera => "webcam", PrivatePart.Microphone => "microphone", _ => "location" };
            using var policy = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy");
            return new(Allowed(Registry.LocalMachine, path), Allowed(Registry.CurrentUser, path), Allowed(Registry.CurrentUser, path + @"\NonPackaged"),
                policy?.GetValue("LetAppsAccess" + part) is 1 or 2);
        }

        private static bool Allowed(RegistryKey root, string path)
        {
            using var key = root.OpenSubKey(path);
            return key?.GetValue("Value") as string != "Deny";
        }
    }
}
