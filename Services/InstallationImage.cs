using System;
using System.IO;

namespace KillerShell.Services
{
    internal static class InstallationImage
    {
        /// <summary>
        /// Publishes <paramref name="source"/> over <paramref name="target"/> and retires the
        /// recovery images left behind. A failure to publish throws and leaves the previous image
        /// in place. A failure to retire them does NOT: by then the new image is installed, and
        /// the usual cause is the previous copy still running - a winget upgrade or an Install
        /// from a portable copy while the installed one is open - whose image Windows will not
        /// delete. Throwing there made the caller abandon the version keys, the Uninstall entry,
        /// PATH, shortcuts and associations with the new exe already on disk. The ownership
        /// receipt stays, so the next start (DeleteSetAside) or the next publish retires the
        /// backup once it is no longer running. Returns the cleanup failure text, or null.
        /// </summary>
        internal static string? Publish(string source, string target, Action<string>? deleteBackup = null)
            => Publish(File.ReadAllBytes(source), target, deleteBackup);

        /// <summary>The elevated silent install: the bytes come from the running image, held open
        /// against writers while its signer is checked against the pinned publisher key, so the file
        /// at the start path cannot be swapped between the check and the read.</summary>
        internal static string? PublishRunningImage(string target)
            => PublishHeldImage(ExecutableDeployment.OpenRunningImage(), target, IsReleasePublisher);

        private static bool IsReleasePublisher((bool valid, string subject, string thumb, string key) signer)
            => signer.valid && CodeSignature.SamePublisher(signer.subject, ReleaseIdentity.PublisherCommonName)
               && ReleaseIdentity.IsPublisherKey(signer.key);

        /// <summary>The silent install's publish step for an image already held open. Production
        /// always passes <see cref="IsReleasePublisher"/>; the readiness test passes another signed
        /// program's publisher so the whole step runs on a really signed file opened from a handle.</summary>
        internal static string? PublishHeldImage(FileStream heldImage, string target,
            Func<(bool valid, string subject, string thumb, string key), bool> trustedSigner)
        {
            byte[] image;
            using (var held = heldImage)
            {
                if (!trustedSigner(CodeSignature.GetVerifiedSigner(SignaturePath(held))))
                    throw new System.Security.SecurityException("The running copy is not signed by the publisher.");
                using var memory = new MemoryStream();
                held.CopyTo(memory);
                image = memory.ToArray();
            }
            return Publish(image, target, null);
        }

        /// <summary>The path the signature check reads for <paramref name="held"/>: the held handle's
        /// own final path, never <see cref="FileStream.Name"/>, which is "[Unknown]" for a stream
        /// opened from a handle on .NET Framework.</summary>
        internal static string SignaturePath(FileStream held) => ExecutableDeployment.HeldPath(held);

        private static string? Publish(byte[] image, string target, Action<string>? deleteBackup)
        {
            string? backup = VerifiedFile.ReplaceImage(target, image);
            try
            {
                if (backup != null && deleteBackup != null) deleteBackup(backup);
                RecoveryImages.Cleanup(target, includeUnpublished: true);
                return null;
            }
            catch (Exception error)
            {
                return "Installation image was published, but backup cleanup failed. Target: "
                    + target + ". Recovery image: " + backup + ". " + error.Message;
            }
        }
    }
}
