using System.Collections;
using System.Linq;
using System.Resources;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests
{
    // Chinese, Japanese and Korean characters draw at 90% in the title and heading stacks, through the kit's
    // composite fonts, and a theme's single face (98SE) hands CJK to the language's own face (KillerPDF #490).
    public sealed class CjkFontStackTests
    {
        private static readonly string[] Composites =
        {
            "killersans-cjk", "killersans-jp", "killersans-kr", "killersans-sc",
            "killersansui-cjk", "killersansui-jp", "killersansui-kr", "killersansui-sc",
        };

        [Fact]
        public void TitleAndHeadingStacksLeadWithTheLanguageComposite()
        {
            Assert.StartsWith("./Fonts/#Killer Sans JP, ./Fonts/#Killer Sans, Segoe UI, Yu Gothic UI", UiFontStack.ScaledTitle("ja-JP"));
            Assert.StartsWith("./Fonts/#Killer Sans KR, ", UiFontStack.ScaledTitle("ko-KR"));
            Assert.StartsWith("./Fonts/#Killer Sans SC, ", UiFontStack.ScaledTitle("zh-CN"));
            Assert.StartsWith("./Fonts/#Killer Sans CJK, ", UiFontStack.ScaledTitle("zh-TW"));
            Assert.StartsWith("./Fonts/#Killer Sans CJK, ", UiFontStack.ScaledTitle("en-US"));
            Assert.StartsWith("./Fonts/#Lacquer, ./Fonts/#Killer Sans UI SC, ./Fonts/#Killer Sans UI, ", UiFontStack.ScaledHeading("zh-CN"));
        }

        [Fact]
        public void SingleFaceThemesFallBackToTheLanguageFace()
        {
            Assert.Equal("Microsoft Sans Serif, Segoe UI, Microsoft YaHei UI, Microsoft JhengHei UI, Nirmala UI",
                UiFontStack.WithFallbacks("Microsoft Sans Serif", "zh-CN"));
            Assert.Equal("Consolas, Courier New", UiFontStack.WithFallbacks("Consolas, Courier New", "ja-JP"));
        }

        [Fact]
        public void TheAppCarriesEveryCompositeFont()
        {
            using var stream = typeof(ThemeManager).Assembly.GetManifestResourceStream("KillerShell.g.resources");
            Assert.NotNull(stream);
            using var reader = new ResourceReader(stream!);
            var names = reader.Cast<DictionaryEntry>().Select(e => (string)e.Key).ToList();
            foreach (string font in Composites)
                Assert.Contains($"fonts/{font}.compositefont", names);
        }
    }
}
