using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal
{
    public sealed class TerminalBufferTests
    {
        [Fact]
        public void Print_WrapsOnlyWhenNextCharacterArrives()
        {
            var buffer = new TerminalBuffer(3, 2);
            buffer.Print('a');
            buffer.Print('b');
            buffer.Print('c');

            Assert.Equal(0, buffer.CursorRow);
            Assert.Equal(2, buffer.CursorCol);

            buffer.Print('d');

            Assert.Equal(1, buffer.CursorRow);
            Assert.Equal(1, buffer.CursorCol);
            Assert.Equal('d', buffer.LineAt(1)[0].Ch);
        }

        [Fact]
        public void AlternateScreen_RestoresOriginalContents()
        {
            var buffer = new TerminalBuffer(4, 2);
            buffer.Print('a');
            buffer.CsiDispatch('h', [1049], '?', '\0');
            buffer.Print('x');
            Assert.True(buffer.AltScreen);

            buffer.CsiDispatch('l', [1049], '?', '\0');

            Assert.False(buffer.AltScreen);
            Assert.Equal('a', buffer.LineAt(0)[0].Ch);
        }

        [Fact]
        public void FullScreenScroll_PreservesScrollback()
        {
            var buffer = new TerminalBuffer(2, 2);
            buffer.Print('a');
            buffer.Execute(0x0A);
            buffer.Print('b');
            buffer.Execute(0x0A);

            Assert.Equal(1, buffer.ScrollbackCount);
            Assert.Equal('a', buffer.LineAt(0)[0].Ch);
        }

        // The terminal's top shadow says there is more to scroll up to. Blank rows pushed above the
        // screen (a resize, the shell's startup clear) are nothing to scroll to, so they do not count.
        [Fact]
        public void HasTextAbove_IgnoresBlankScrollback()
        {
            var buffer = new TerminalBuffer(4, 2);
            buffer.Execute(0x0A);
            buffer.Execute(0x0A);
            buffer.Print(' ');
            buffer.Execute(0x0A);
            Assert.True(buffer.ScrollbackCount > 0);
            Assert.False(buffer.HasTextAbove(buffer.ScrollbackCount));

            buffer.Print('a');
            buffer.Execute(0x0A);
            buffer.Execute(0x0A);
            Assert.True(buffer.HasTextAbove(buffer.ScrollbackCount));
            // Scrolled back past the text, nothing is above the first visible row again.
            Assert.False(buffer.HasTextAbove(0));
        }
    }
}
