using System;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Xunit;

namespace KillerShell.Tests.Editing;

/// <summary>The editor keeps the lines it has laid out. They are fitted to one scale's pixels, so a move to a
/// monitor with another scale has to lay them out again.</summary>
public sealed class EditorScaleChangeTests
{
    [Fact]
    public void TheTextIsLaidOutAgainWhenTheScaleChanges()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var text = new TextView { Document = new TextDocument("one\ntwo\nthree") };
                VisualTreeHelper.SetRootDpi(text, new DpiScale(1, 1));
                text.Measure(new Size(400, 200));
                text.Arrange(new Rect(0, 0, 400, 200));
                text.EnsureVisualLines();
                Assert.Equal(1, text.VisualLines[0].Elements[0].TextRunProperties.PixelsPerDip);

                VisualTreeHelper.SetRootDpi(text, new DpiScale(1.5, 1.5));
                text.EnsureVisualLines();

                Assert.Equal(1.5, text.VisualLines[0].Elements[0].TextRunProperties.PixelsPerDip);
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Xunit.Sdk.XunitException(failure.ToString());
    }
}
