using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerShell.Tests
{
    // Dialog title shadows cover the wordmark only, never the title words after it, and Light's shadow is barely
    // there so its dark title text stays clean (KillerUI 1782997 and 34de539).
    public sealed class DialogTitleShadowTests
    {
        [Fact]
        public void ChromeShadowCopyLeavesTheTitleWordsOut()
        {
            string chrome = File.ReadAllText(Path.Combine(Root(), "Controls", "DialogChrome.cs"));
            Assert.Contains("sub.Foreground = Brushes.Transparent;", chrome);
            Assert.DoesNotContain("sub.Foreground = flat;", chrome);
        }

        [Fact]
        public void PickerShadowCopyHoldsTheWordmarkOnly()
        {
            var xaml = XDocument.Load(Path.Combine(Root(), "Controls", "FileDialog.xaml"));
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            XElement lead = xaml.Descendants().Single(e => (string?)e.Attribute(x + "Name") == "WordLead0");
            var runs = lead.Parent!.Elements().Where(e => e.Name.LocalName == "Run").ToList();
            Assert.Equal(new[] { "WordLead0", "WordAccent0" }, runs.Select(r => (string?)r.Attribute(x + "Name")));
        }

        [Fact]
        public void LightWordmarkShadowIsFaint()
        {
            var xaml = XDocument.Load(Path.Combine(Root(), "Themes", "Light.xaml"));
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            XElement opacity = xaml.Descendants().Single(e => (string?)e.Attribute(x + "Key") == "WordmarkShadowOpacity");
            Assert.Equal("0.12", opacity.Value.Trim());
        }

        private static string Root()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "KillerShell.csproj"))) return dir.FullName;
            throw new InvalidOperationException("KillerShell.csproj was not found above the test output.");
        }
    }
}
