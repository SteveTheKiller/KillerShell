using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Tests.Terminal;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Tools
{
    /// <summary>One click on a folder's heading goes into it, and the legend says what the folder on the map holds. No window is made.</summary>
    public sealed class StorageMapClickTests
    {
        [Fact]
        public Task AHeadingTakesOneClick_AndTheLegendFollows() => RuntimeComponentProcess.Run(nameof(StorageMapClickScenario));
    }
}

namespace KillerShell.Tests.Terminal
{
    public static class StorageMapClickScenario
    {
        public static void Run()
        {
            var app = RuntimeComponentProcess.StartApplication();
            string root = Path.GetTempPath().TrimEnd('\\'), media = root + "\\media";
            var disk = new Dictionary<string, StorageDirectoryEntry[]>
            {
                [root] = [new("media", 0, true), new("disk.zip", 300, false)],
                [media] = [new("clips", 0, true), new("song.mp3", 100, false)],
                [media + "\\clips"] = [new("one.mp4", 200, false), new("two.mp4", 100, false)],
            };
            var control = new StorageAnalyzerControl(root, (path, _) => new StorageDirectoryReadResult(disk[path], false), _ => false);
            void Settle()
            {
                control.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                control.Measure(new Size(900, 600)); control.Arrange(new Rect(0, 0, 900, 600)); control.UpdateLayout();
            }
            string View() => control.CreateReport()!.ViewRoot;
            string Legend() => string.Join(" ", Inside(control).OfType<WrapPanel>().SelectMany(Inside).OfType<TextBlock>().Select(t => t.Text));

            Settle();
            control.ScanFolder(root);
            for (int i = 0; i < 500 && control.CreateReport()?.TotalSize != 700; i++) { Settle(); Thread.Sleep(10); }
            Settle();
            Assert.Equal("Videos 43% Archives 43% Music 14%", Legend());

            // Four in from the corner the first folder begins, and with it its heading.
            var heading = new Point(24, 16);
            control.ClickMap(heading, 1);
            Settle();
            Assert.Equal(media, View());
            Assert.Equal("Videos 75% Music 25%", Legend());

            // The second click of a double-click lies on the next heading by now, and does nothing.
            control.ClickMap(heading, 2);
            Settle();
            Assert.Equal(media, View());

            // A click on a file only picks it.
            control.ClickMap(new Point(24, 200), 1);
            Settle();
            Assert.Equal(media, View());

            control.Shutdown();
            app.Shutdown();
        }

        private static IEnumerable<DependencyObject> Inside(DependencyObject part)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++)
            {
                var child = VisualTreeHelper.GetChild(part, i);
                yield return child;
                foreach (var deeper in Inside(child)) yield return deeper;
            }
        }
    }
}
