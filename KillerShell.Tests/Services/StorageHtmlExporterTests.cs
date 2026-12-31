using System;
using System.IO;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Services
{
    public sealed class StorageHtmlExporterTests
    {
        // The page has the tab's map: one heading for folders that hold only the next one, what a file is by color, and the shares below.
        [Fact]
        public void Export_DrawsTheMapAsTheTabDoes()
        {
            string output = Path.Combine(Path.GetTempPath(), "KillerShell.Tests-" + Guid.NewGuid().ToString("N") + ".html");
            try
            {
                StorageReportNode Folder(string name, long size, params StorageReportNode[] children)
                {
                    var folder = new StorageReportNode(name, "C:\\" + name, size, true);
                    folder.Children.AddRange(children);
                    return folder;
                }
                // Smallest first: the command line's tree and a test's needn't be sorted.
                var root = Folder("", 100, Folder("Users", 100, Folder("Demo", 100,
                    new StorageReportNode("song.mp3", "C:\\Users\\Demo\\song.mp3", 25, false), new StorageReportNode("clip.mp4", "C:\\Users\\Demo\\clip.mp4", 75, false))));

                StorageHtmlExporter.Export(output, new StorageReport("C:\\", "C:\\", 100, 0, 0, false, root));
                string html = File.ReadAllText(output);

                Assert.Contains(">Users \\ Demo</text>", html);
                Assert.Contains("class='k3'><title>C:\\Users\\Demo\\clip.mp4 - 75 B - 75.0%</title>", html);
                Assert.Matches("Videos <b>75%</b>.*Music <b>25%</b>", html);

                StorageHtmlExporter.Export(output, new StorageReport("C:\\", "C:\\", 100, 0, 0, true, root));
                Assert.DoesNotContain("<div class='legend'>", File.ReadAllText(output));
            }
            finally
            {
                if (File.Exists(output)) File.Delete(output);
            }
        }

        [Fact]
        public void Export_EncodesPathsAndNames()
        {
            string output = Path.Combine(Path.GetTempPath(), "KillerShell.Tests-" + Guid.NewGuid().ToString("N") + ".html");
            try
            {
                var root = new StorageReportNode("root", "C:\\root&folder", 10, true);
                root.Children.Add(new StorageReportNode("<script>alert(1)</script>",
                    "C:\\root&folder\\<script>alert(1)</script>", 10, false));
                var report = new StorageReport("C:\\root&folder", "C:\\root&folder", 10, 0, 0, false, root);

                StorageHtmlExporter.Export(output, report);
                string html = File.ReadAllText(output);

                Assert.Contains("C:\\root&amp;folder", html);
                Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
                Assert.DoesNotContain("<script>alert(1)</script>", html);
            }
            finally
            {
                if (File.Exists(output)) File.Delete(output);
            }
        }
    }
}
