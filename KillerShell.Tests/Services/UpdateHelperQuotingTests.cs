using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

[Collection("UpdateRelaunchArgument")]
public sealed class UpdateHelperQuotingTests
{
    private static string Download(string folderName)
    {
        string download = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", "quoting", folderName + Guid.NewGuid().ToString("N"), "update.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(download)!);
        File.WriteAllText(download, "release bytes");
        string hash;
        using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(download))).Replace("-", "");
        UpdateImagePublication.RememberVerified(download, hash, new string('A', 40));
        return download;
    }

    private static void Clean(string download)
    {
        try { Directory.Delete(Path.GetDirectoryName(download)!, true); } catch { }
    }

    [Theory]
    [InlineData("O'Neil")]
    [InlineData("O\u2018Neil")]
    [InlineData("O\u2019Neil")]
    [InlineData("O\u201AExample")]
    [InlineData("O\u201BExample")]
    public void TheNotClosedReportCommandParsesAndNamesTheReport(string folder)
    {
        string report = @"C:\Users\" + folder + @"\update.exe.recovery.txt";
        string text = UpdateService.NotClosed(report);

        var parsed = PowerShellParse.Parse(text);

        Assert.Null(parsed.Error);
        // The path travels as data, so it is never a literal the quote characters could end.
        Assert.DoesNotContain(folder, text, StringComparison.Ordinal);
        string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(report));
        Assert.Contains(encoded, parsed.Strings);
    }

    [Theory]
    [InlineData("O\u2019Neil")]
    public void TheLauncherHelperParsesWhenTheDownloadFolderHoldsAQuote(string folder)
    {
        string download = Download(folder);
        try
        {
            var target = new UpdateService.UpdateTarget { Replace = Path.Combine(Path.GetDirectoryName(download)!, "Launcher.exe") };
            // The helper records the installed copy's hash, so the stand-in has to exist.
            File.WriteAllText(target.Replace!, "installed bytes");
            string script = UpdateService.PackageHelperScript(download, target.Replace!, target, elevate: false, 1, 1);

            Assert.Null(PowerShellParse.Parse(script).Error);
        }
        finally { Clean(download); }
    }
}
