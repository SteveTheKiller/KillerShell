using System;
using KillerShell.Models;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    /// <summary>The plain-text export lines its columns up and keeps every result on one line.</summary>
    public sealed class TxtExportTests
    {
        [Fact]
        public void ColumnsLineUp_AndSizesAlignRight()
        {
            string txt = TxtExport.Build(new[]
            {
                new SearchResult { FileName = "a.txt", Directory = @"C:\Data", SizeBytes = 5 },
                new SearchResult { FileName = "longer-name.log", Directory = @"C:\", SizeBytes = 123456 },
            });
            string[] lines = txt.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(4, lines.Length);
            Assert.StartsWith("Name             Folder   Size (bytes)", lines[0]);
            Assert.StartsWith("---------------  -------  ------------", lines[1]);
            Assert.StartsWith(@"a.txt            C:\Data             5", lines[2]);
            Assert.StartsWith(@"longer-name.log  C:\            123456", lines[3]);
            foreach (string line in lines) Assert.Equal(line.TrimEnd(), line);
        }

        [Fact]
        public void LineBreaksInACell_StayOnOneLine()
        {
            string txt = TxtExport.Build(new[] { new SearchResult { FileName = "a\nb.txt", Directory = @"C:\Data" } });
            Assert.Equal(3, txt.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).Length);
        }
    }
}
