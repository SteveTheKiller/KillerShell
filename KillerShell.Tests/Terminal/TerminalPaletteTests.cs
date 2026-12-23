using System.Diagnostics;
using System.Windows.Media;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal
{
    /// <summary>The terminal asks for a readable color at every character of every frame, so a scroll through a full
    /// screen of hard-to-read text has to get the same answer back without the contrast being worked out each time.</summary>
    public sealed class TerminalPaletteTests
    {
        private static readonly Color Pane = Color.FromRgb(0x1B, 0x1B, 0x1B);

        [Fact]
        public void AskingAgainForTheSameColorsCostsNextToNothing()
        {
            var palette = TerminalPalette.For(TerminalSkin.Default);
            var ink = Color.FromRgb(0x20, 0x40, 0xB0);   // too dark for the pane, so it takes several mixes to lift
            var lifted = palette.Readable(ink, Pane);
            Assert.NotEqual(ink, lifted);

            // About seventy frames of a 240 by 65 terminal. Working each one out takes seconds.
            var clock = Stopwatch.StartNew();
            for (int i = 0; i < 1_000_000; i++)
                if (palette.Readable(ink, Pane) != lifted) Assert.Fail("The same colors gave another answer.");
            clock.Stop();

            Assert.True(clock.ElapsedMilliseconds < 500, clock.ElapsedMilliseconds + " ms for a million characters");
        }

        [Fact]
        public void ManyColorsEachKeepTheirOwnAnswer()
        {
            var palette = TerminalPalette.For(TerminalSkin.Default);
            for (int round = 0; round < 2; round++)
                for (int i = 0; i < 6000; i++)
                {
                    var ink = Color.FromRgb((byte)(i * 7), (byte)(i / 16), (byte)(i * 3));
                    var under = i % 2 == 0 ? Pane : Color.FromRgb(0xC8, 0xC8, 0xC8);
                    var first = TerminalPalette.For(TerminalSkin.Default).Readable(ink, under);   // nothing remembered
                    Assert.Equal(first, palette.Readable(ink, under));
                }
        }
    }
}
