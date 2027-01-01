using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using KillerShell.Controls;
using Xunit;

namespace KillerShell.Tests.Controls;

/// <summary>
/// Tabs glide to their new places (Controls/TabGlide.cs). The strip lives in a never-shown HwndSource: it is laid
/// out and counts as visible to WPF, and nothing appears on screen.
/// </summary>
[Trait("Category", "Window")]
public sealed class TabGlideTests
{
    [Fact]
    public void ATabThatAlreadyGlidedGlidesAgain()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { GlideTwice(); }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void GlideTwice()
    {
        bool enabled = Anim.Enabled;
        double travel = Anim.Travel;
        Anim.Enabled = true;
        Anim.Travel = 1;
        var source = new HwndSource(new HwndSourceParameters("TabGlideTests") { Width = 400, Height = 40, WindowStyle = 0 });
        try
        {
            var strip = new ItemsControl { ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(StackPanel), "row")) };
            strip.ItemsPanel.VisualTree.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            var tabs = Enumerable.Range(0, 3).Select(_ => new Border { Width = 60, Height = 20 }).ToArray();
            foreach (var tab in tabs) strip.Items.Add(tab);
            source.RootVisual = strip;
            strip.UpdateLayout();
            Assert.True(strip.IsVisible);
            TabGlide.Follow(strip);

            strip.Items.Remove(tabs[0]);
            strip.UpdateLayout();
            Assert.IsType<TransformGroup>(tabs[1].RenderTransform);

            // Changes before the next frame are one glide, and this is about a second one.
            var frame = new System.Windows.Threading.DispatcherFrame();
            void Drawn(object? sender, EventArgs e) { CompositionTarget.Rendering -= Drawn; frame.Continue = false; }
            CompositionTarget.Rendering += Drawn;
            System.Windows.Threading.Dispatcher.PushFrame(frame);

            // A glide that has finished takes its transform off again (Anim.EndSlide), the way a drag does too.
            tabs[1].RenderTransform = null;
            tabs[2].RenderTransform = null;
            strip.UpdateLayout();
            strip.Items.Insert(0, tabs[0]);
            strip.UpdateLayout();
            Assert.IsType<TransformGroup>(tabs[1].RenderTransform);
        }
        finally
        {
            source.Dispose();
            Anim.Enabled = enabled;
            Anim.Travel = travel;
        }
    }
}
