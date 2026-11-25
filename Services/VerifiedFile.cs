using System;
using System.IO;
using System.Security.Cryptography;

namespace KillerShell.Services
{
    /// <summary>
    /// Writes for the elevated helpers. A file staged in the user's temp folder can be swapped
    /// by anything running as that user between the unelevated check and the elevated write, so
    /// the elevated side reads the staged file ONCE into memory, checks that copy against the
    /// hash it was launched with, and writes exactly those bytes. A swap after launch fails the
    /// check; a swap after the check changes nothing, because the file is never read again.
    /// </summary>
    /// <summary>An update image is not signed by the publisher of the copy it would replace.</summary>
    internal sealed class PublisherMismatchException : Exception
    {
        internal PublisherMismatchException()
            : base("The update is not signed by the publisher of the installed copy. Nothing was changed.") { }
    }

    internal static class VerifiedFile
    {
        /// <summary>Marker on the previous image, set aside while it may still be running.</summary>
        internal const string OldMark = ".old-";

        internal static string Sha256(byte[] data)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        /// <summary>The staged bytes, or null when they do not match <paramref name="expectedSha256"/>.</summary>
        internal static byte[]? ReadVerified(string stagedPath, string expectedSha256)
        {
            try
            {
                byte[] data = File.ReadAllBytes(stagedPath);
                return string.Equals(Sha256(data), expectedSha256, StringComparison.OrdinalIgnoreCase) ? data : null;
            }
            catch { return null; }
        }

        /// <summary>Copies a staged file over <paramref name="target"/> only if it still hashes to
        /// <paramref name="expectedSha256"/>. The target is untouched on any refusal or failed
        /// write (<see cref="SafeFileWrite"/>).</summary>
        internal static bool TryCopy(string stagedPath, string expectedSha256, string target)
            => TryCopy(stagedPath, expectedSha256, target, out _);

        internal static bool TryCopy(string stagedPath, string expectedSha256, string target, out string error)
            => TryCopy(stagedPath, expectedSha256, target, null, out error, out _);

        /// <summary>Exit code of the elevated save helper when the target changed on disk.</summary>
        internal const int ChangedOnDiskExit = 2;

        /// <param name="expectedDiskSha256">What the target must still hash to, or null for no check
        /// (<see cref="SafeFileWrite.Write(string, byte[], string?)"/>).</param>
        /// <param name="plannedFolder">The target folder's final path when the save was asked for
        /// (<see cref="PinnedDirectory.FinalPathOf"/>). The folder is held open and must still
        /// resolve there, so a folder swapped for a junction while UAC was up is refused.</param>
        internal static bool TryCopy(string stagedPath, string expectedSha256, string target,
                                     string? expectedDiskSha256, out string error, out bool changedOnDisk,
                                     string? plannedFolder = null)
        {
            error = string.Empty;
            changedOnDisk = false;
            byte[]? data = ReadVerified(stagedPath, expectedSha256);
            if (data == null) return false;
            try
            {
                using var pin = PinnedDirectory.Open(Path.GetDirectoryName(Path.GetFullPath(target))!, plannedFolder);
                SafeFileWrite.Write(target, data, expectedDiskSha256);
                return true;
            }
            catch (DiskChangedException ex) { changedOnDisk = true; error = ex.Message; return false; }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        /// <summary>
        /// Replaces an exe that may be running. A running image cannot be overwritten but can be
        /// renamed. Flush and verify a unique sibling before replacing with a backup. Failed
        /// publication retains recovery images and reports their paths.
        /// </summary>
        /// <returns>The exact retained backup created by this publication, or null for a new image.</returns>
        /// <param name="accept">
        /// Checked against the written replacement, beside the target and before anything is
        /// swapped. Refusal removes the replacement and throws <see cref="PublisherMismatchException"/>
        /// with the target unchanged.
        /// </param>
        internal static string? ReplaceImage(string target, byte[] data, Func<string, bool>? accept = null)
        {
            RecoveryImages.RejectLinks(target);
            string fresh = target + ".new-" + Guid.NewGuid().ToString("N");
            string aside = target + OldMark + Guid.NewGuid().ToString("N");
            RecoveryImages.CreatedImage? staging = null;
            bool recorded = false;

            try
            {
                staging = RecoveryImages.WriteStaging(fresh, data);
                if (accept != null && !accept(fresh))
                    throw new PublisherMismatchException();
                RecoveryImages.Record(target, fresh, fresh, backup: false, staging);
                recorded = true;
                if (File.Exists(target))
                {
                    RecoveryImages.Record(target, aside, target, backup: true);
                    File.Replace(fresh, target, aside);
                    return aside;
                }
                File.Move(fresh, target);
                return null;
            }
            catch (Exception ex)
            {
                Exception? cleanup = null;
                if (!recorded && staging != null)
                    try { staging.Remove(); } catch (Exception cleanupError) { cleanup = cleanupError; }
                if (ex is PublisherMismatchException && cleanup == null) throw;
                Exception? rollback = null;
                if (!File.Exists(target) && File.Exists(aside))
                    try { File.Copy(aside, target); } catch (Exception restoreError) { rollback = restoreError; }
                throw new IOException($"Image publication failed. Target: {target}. Replacement: {fresh}. Backup: {aside}. "
                    + ex.Message + (cleanup == null ? "" : " Staging cleanup failed: " + cleanup.Message)
                    + (rollback == null ? "" : " Recovery failed: " + rollback.Message),
                    cleanup == null ? ex : new AggregateException(ex, cleanup));
            }
        }

        /// <summary>Removes images set aside by an earlier <see cref="ReplaceImage"/>.</summary>
        internal static void DeleteSetAside(string exePath)
        {
            try { RecoveryImages.Cleanup(exePath, includeUnpublished: false); }
            catch { }
        }
    }
}
