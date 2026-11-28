using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace KillerShell.Tests
{
    // Each dialog has one default (accent) button, the action Enter presses; the rest are the secondary style, and
    // Esc backs out. A destructive answer that Enter does not press takes the danger red.
    public sealed class DialogButtonRoleTests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        // The Replace prompt moved Enter onto Cancel but left the accent on Replace; the accent follows Enter, and
        // the destructive answer takes the danger red.
        [Fact]
        public void ReplacePromptPutsTheAccentOnCancel()
        {
            string source = Read("Controls", "ConfirmDialog.xaml.cs");
            Match method = Regex.Match(source, @"public void DefaultToCancel\(\)\s*\{.*?\n        \}", RegexOptions.Singleline);
            Assert.True(method.Success, "DefaultToCancel was not found.");
            Assert.Contains("CancelButton.Style = (Style)FindResource(\"OutlineButton\");", method.Value);
            Assert.Contains("PaintDanger(OkButton);", method.Value);
            Match paint = Regex.Match(source, @"private static void PaintDanger\(.*?\n        \}", RegexOptions.Singleline);
            Assert.True(paint.Success, "PaintDanger was not found.");
            foreach (string key in new[] { "OutlineRestBrush", "OutlineTextBrush", "OutlineHoverBrush", "OutlineHoverTextBrush" })
                Assert.Contains($"button.Resources[\"{key}\"]", paint.Value);
        }

        // Checkbox and radio wells are a dark see-through fill on every ordinary theme, and the rows carry no grain.
        [Fact]
        public void CheckAndRadioWellsAreDarkWithoutGrain()
        {
            string theme = Read("Services", "ThemeManager.cs");
            Assert.DoesNotContain("SetIfAbsent(\"RadioWellBrush\", Transparent);", theme);
            Assert.Contains("combined[\"RadioWellBrush\"] = well;", theme);
            Assert.Contains("SetIfAbsent(\"CheckBoxBackgroundBrush\", combined[\"RadioWellBrush\"]);", theme);
            Assert.DoesNotContain("SetIfAbsent(\"CheckBoxBackgroundBrush\", combined[\"SurfaceBrush\"]);", theme);
            foreach (string file in new[] { Read("Controls", "Controls.xaml"), Read("Shell", "MainWindow.xaml") })
            {
                Assert.DoesNotContain("CheckGrain", file);
                Assert.DoesNotContain("RadioGrain", file);
            }
        }

        // App Settings' Close is the default button Enter and Esc both press, and Clear all Data, the window's one
        // destructive action, is a red button rather than a dim link.
        [Fact]
        public void AppSettingsCloseIsDefaultAndClearAllDataIsRed()
        {
            XDocument dialog = XDocument.Load(Path.Combine(Root(), "Controls", "AppSettingsDialog.xaml"));
            XElement close = dialog.Descendants().Single(e => e.Name.LocalName == "Button"
                && (string?)e.Attribute("Content") == "{DynamicResource Str_Btn_Close}");
            Assert.Equal("True", (string?)close.Attribute("IsDefault"));
            Assert.Equal("True", (string?)close.Attribute("IsCancel"));
            Assert.Equal("{StaticResource OutlineButton}", (string?)close.Attribute("Style"));

            XElement clear = dialog.Descendants().Single(e => (string?)e.Attribute(X + "Name") == "ClearDataButton");
            Assert.Equal("Button", clear.Name.LocalName);
            Assert.Equal("{StaticResource OutlineButton}", (string?)clear.Attribute("Style"));
            Assert.Equal("False", (string?)clear.Attribute("IsDefault") ?? "False");
            Assert.DoesNotContain(dialog.Descendants(), e => e.Name.LocalName == "Hyperlink");

            string code = Read("Controls", "AppSettingsDialog.xaml.cs");
            Assert.Contains("PaintDanger(ClearDataButton);", code);
            Assert.Contains("dlg.ClearDataButton.Click += ClearData_Click;", Read("Shell", "AppSettings.cs"));
        }

        private static string Read(params string[] parts) =>
            File.ReadAllText(Path.Combine(new[] { Root() }.Concat(parts).ToArray()));

        private static string Root()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "KillerShell.csproj"))) return dir.FullName;
            throw new InvalidOperationException("KillerShell.csproj was not found above the test output.");
        }
    }
}
