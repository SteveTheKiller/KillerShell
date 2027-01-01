using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml.Linq;
using Xunit;

namespace KillerShell.Tests
{
    /// <summary>
    /// The checked radio dot must sit in the exact middle of its ring. An odd dot size in the
    /// even 16px indicator box lands on a half pixel and gets rounded up and to the left, which
    /// is the lopsided dot this guards against. Reads the shipped ThemeRadio template from
    /// source and measures the laid-out ring and dot at every app size.
    /// </summary>
    public sealed class RadioDotCenterTests
    {
        private const string TemplateFile = @"Controls\Controls.xaml";

        [Theory]
        [InlineData(1.0)]
        [InlineData(1.25)]
        [InlineData(1.5)]
        [InlineData(2.0)]
        public void CheckedDotSitsInTheExactMiddleOfTheRing(double scale)
        {
            Exception? failure = null;
            var thread = new System.Threading.Thread(() =>
            {
                try { Check(scale); }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) throw failure;
        }

        private static void Check(double scale)
        {
            var radio = new RadioButton { Content = "Black", IsChecked = true, Style = LoadThemeRadio() };
            var scaled = new Border { LayoutTransform = new ScaleTransform(scale, scale), Child = radio };
            var root = new Border { Width = 240, UseLayoutRounding = true, Child = scaled };
            foreach (string key in new[] { "TextBrush", "DimTextBrush", "PrimaryBrush", "RadioAccent",
                                           "RadioHoverFgBrush", "RadioWellBrush", "RowHoverBrush" })
                root.Resources[key] = Brushes.Gray;
            root.Resources["UiFont"] = new FontFamily("Segoe UI");

            root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            root.Arrange(new Rect(root.DesiredSize));
            root.UpdateLayout();

            var dot = (FrameworkElement)radio.Template.FindName("dot", radio);
            Assert.NotNull(dot);
            Assert.Equal(Visibility.Visible, dot.Visibility);
            Rect d = dot.TransformToAncestor(root).TransformBounds(new Rect(dot.RenderSize));

            // 98SE and the contrast themes show the ring, the cut paper themes the one pixel edge.
            foreach (string name in new[] { "ring", "edge" })
            {
                var ring = (FrameworkElement)radio.Template.FindName(name, radio);
                Assert.NotNull(ring);
                Rect r = ring.TransformToAncestor(root).TransformBounds(new Rect(ring.RenderSize));
                double dx = (d.X + d.Width / 2) - (r.X + r.Width / 2);
                double dy = (d.Y + d.Height / 2) - (r.Y + r.Height / 2);
                Assert.True(r.Width > 0 && Math.Abs(dx) < 0.01 && Math.Abs(dy) < 0.01,
                    $"Radio dot is off the {name}'s center by x={dx:0.##}px y={dy:0.##}px at {scale * 100}% (dot {dot.Width}px). " +
                    "Keep the dot an even size so it shares the ring's center.");
            }
        }

        /// <summary>The ThemeRadio style exactly as written in the app's XAML, minus the app's own
        /// clr-namespace bindings (the indicator margin), which do not affect the ring or dot.</summary>
        private static Style LoadThemeRadio()
        {
            XNamespace w = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var doc = XDocument.Load(Path.Combine(FindRepoRoot(), TemplateFile));
            var style = new XElement(doc.Descendants(w + "Style")
                .First(s => (string?)s.Attribute(x + "Key") == "ThemeRadio"));
            foreach (var margin in style.Descendants().Where(e => e.Name.LocalName.EndsWith(".Margin", StringComparison.Ordinal)).ToList())
                margin.Remove();
            foreach (var attr in style.DescendantsAndSelf().SelectMany(e => e.Attributes()).Where(a => a.IsNamespaceDeclaration).ToList())
                attr.Remove();
            // With their prefixes, or a part without one would take the default namespace from everything inside it.
            foreach (var named in doc.Root!.Attributes().Where(a => a.IsNamespaceDeclaration && a.Name.LocalName != "xmlns"))
                style.SetAttributeValue(named.Name, named.Value);
            // The app's own parts, such as the cut face, are named without their assembly there.
            return (Style)XamlReader.Parse(System.Text.RegularExpressions.Regex.Replace(
                style.ToString(), "\"(clr-namespace:[^\";]+)\"", "\"$1;assembly=KillerShell\""));
        }

        private static string FindRepoRoot()
        {
            string? dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, TemplateFile))) dir = Path.GetDirectoryName(dir);
            return dir ?? throw new DirectoryNotFoundException(TemplateFile + " not found above the test output.");
        }
    }
}
