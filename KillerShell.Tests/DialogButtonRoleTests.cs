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
            Assert.Contains("CancelButton.Style = (Style)FindResource(\"PrimaryButton\");", method.Value);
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

        // Settings' Close is the default button Enter and Esc both press, and Clear all Data, the window's one
        // destructive action, is a red button rather than a dim link.
        [Fact]
        public void AppSettingsCloseIsDefaultAndClearAllDataIsRed()
        {
            XDocument dialog = XDocument.Load(Path.Combine(Root(), "Controls", "AppSettingsDialog.xaml"));
            XElement close = dialog.Descendants().Single(e => e.Name.LocalName == "Button"
                && (string?)e.Attribute("Content") == "{DynamicResource Str_Btn_Close}");
            Assert.Equal("True", (string?)close.Attribute("IsDefault"));
            Assert.Equal("True", (string?)close.Attribute("IsCancel"));
            Assert.Equal("{StaticResource PrimaryButton}", (string?)close.Attribute("Style"));

            XElement clear = dialog.Descendants().Single(e => (string?)e.Attribute(X + "Name") == "ClearDataButton");
            Assert.Equal("Button", clear.Name.LocalName);
            Assert.Equal("{StaticResource OutlineButton}", (string?)clear.Attribute("Style"));
            Assert.Equal("False", (string?)clear.Attribute("IsDefault") ?? "False");
            Assert.DoesNotContain(dialog.Descendants(), e => e.Name.LocalName == "Hyperlink");

            string code = Read("Controls", "AppSettingsDialog.xaml.cs");
            Assert.Contains("DangerPaint.Apply(ClearDataButton);", code);
            Assert.Contains("dlg.ClearDataButton.Click += ClearData_Click;", Read("Shell", "AppSettings.cs"));
        }

        // Dialogs whose OK is not IsDefault because their text box already takes Enter and presses OK itself.
        // The Run box also reads Ctrl+Shift+Enter there, which IsDefault would swallow.
        private static readonly string[] EnterInTheBox = { "RegistryInputDialog.xaml:OkBtn", "RenameDialog.xaml:OkButton", "RunDialog.xaml:OkButton" };

        // Every question whose yes deletes, discards, clears or ends something has a red yes: the method it is asked in, by file.
        [Fact]
        public void AQuestionThatDestroysSomethingHasARedYes()
        {
            var wrong = new System.Collections.Generic.List<string>();
            foreach (var (file, text) in new[]
            {
                ("App.xaml.cs", "Str_Btn_Uninstall"), ("Desktop/DeskCommands.cs", "Text(confirm)"), ("Shell/AppSettings.cs", "Str_Dlg_ClearDataMsg"),
                ("Shell/ArchiveEdit.cs", "Str_Dlg_ArchiveDeleteMsg"), ("Shell/DeviceView.cs", "Str_Dlg_DeleteMsg"), ("Shell/EditorTabs.cs", "Str_Ed_ChangedOnDisk\""),
                ("Shell/EditorTabs.cs", "Str_Dlg_DiscardMsg"), ("Shell/FileCommands.cs", "ConfirmDialog(fmsg"), ("Shell/FileCommands.cs", "ConfirmDialog(msg"),
                ("Shell/RecycleBinView.cs", "ConfirmDialog("), ("Shell/NetworkView.cs", "Str_Net_InUse"), ("Terminal/PromptScript.cs", "Str_Dlg_ResetPromptMsg"),
                ("Tools/PcPage.cs", "ConfirmDialog(question"), ("Tools/ProcessListControl.cs", "Str_Menu_ProcKill\")) { Owner"),
                ("Tools/ProcessListControl.cs", "Str_Menu_ProcRunAsAdmin\" : \"Str_Menu_ProcRestart"), ("Tools/RegistryEditorControl.cs", "ConfirmDialog(msg"),
            })
            {
                string code = Read(file.Split('/'));
                int at = code.IndexOf(text, StringComparison.Ordinal);
                Assert.True(at >= 0, $"{file} doesn't have {text}.");
                for (; at >= 0; at = code.IndexOf(text, at + 1, StringComparison.Ordinal))
                {
                    int shown = code.IndexOf("ShowDialog()", at, StringComparison.Ordinal);
                    if (shown < 0 || !Regex.IsMatch(code.Substring(at, shown - at), @"\.(Destructive|DefaultToCancel)\(\)")) wrong.Add($"{file}: {text}");
                }
            }
            Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
        }

        // Enter answers a red yes only where it can be taken back: a folder in the Recycle Bin is restored, and an uninstalled
        // app is installed again. Every other question that destroys something answers Enter with Cancel.
        [Fact]
        public void EnterNeverAnswersAYesWithNoWayBack()
        {
            var may = new[] { ("App.xaml.cs", "Str_Dlg_UninstallConfirm"), ("FileCommands.cs", "ConfirmDialog(fmsg"), ("DeskCommands.cs", "Text(confirm)") };
            var wrong = new System.Collections.Generic.List<string>();
            foreach (string folder in new[] { "", "Shell", "Controls", "Tools", "Desktop", "Terminal", "Services", "Features" })
            {
                var deep = folder.Length == 0 ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories;
                foreach (string path in Directory.GetFiles(Path.Combine(Root(), folder), "*.cs", deep))
                {
                    string code = File.ReadAllText(path), file = Path.GetFileName(path);
                    foreach (Match call in Regex.Matches(code, @"\w+\.Destructive\(\)"))
                    {
                        string question = code.Substring(0, call.Index);
                        question = question.Substring(question.LastIndexOf("new ConfirmDialog(", StringComparison.Ordinal));
                        if (!may.Any(one => one.Item1 == file && question.Contains(one.Item2))) wrong.Add(file + ": " + question.Split('\n')[0].Trim());
                    }
                }
            }
            // The desktop asks both kinds through one method, and what goes for good says so.
            Match forGood = Regex.Match(Read("Desktop", "DeskCommands.cs"), @"Agreed\(desk, Text\(""Str_Dlg_DeleteMsg""\)[^;]*;");
            Assert.True(forGood.Success);
            if (!forGood.Value.Contains("careful: true")) wrong.Add("DeskCommands.cs: deleting for good");
            Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
        }

        // The accent fills one button of a dialog, the one Enter presses. A destructive action beside it is an outline in red,
        // and anything else is the gray SurfaceButton. The X-chip DangerButton is for tab and filter chips, never a dialog answer.
        [Fact]
        public void EveryDialogAccentIsTheEnterButtonOrRed()
        {
            var wrong = new System.Collections.Generic.List<string>();
            foreach (string path in Directory.GetFiles(Path.Combine(Root(), "Controls"), "*Dialog.xaml"))
            {
                string file = Path.GetFileName(path);
                string code = File.Exists(path + ".cs") ? File.ReadAllText(path + ".cs") : "";
                foreach (XElement button in XDocument.Load(path).Descendants().Where(e => e.Name.LocalName == "Button"))
                {
                    string style = (string?)button.Attribute("Style") ?? "";
                    string name = (string?)button.Attribute(X + "Name") ?? "";
                    string label = $"{file}:{name}";
                    string content = (string?)button.Attribute("Content") ?? "";
                    if (style == "{StaticResource DangerButton}") wrong.Add($"{label} {content} uses the X-chip DangerButton");
                    bool isDefault = (string?)button.Attribute("IsDefault") == "True";
                    if (style is not ("{StaticResource OutlineButton}" or "{StaticResource PrimaryButton}"))
                    {
                        if (isDefault && !style.StartsWith("{StaticResource Picker", StringComparison.Ordinal)) wrong.Add($"{label} {content} is what Enter presses and isn't filled");
                        continue;
                    }
                    // DangerPaint.Apply paints a button red for good. ConfirmDialog's PaintDanger runs only when DefaultToCancel
                    // moves Enter off that button, which ReplacePromptPutsTheAccentOnCancel covers.
                    bool painted = name.Length > 0 && code.Contains($"DangerPaint.Apply({name});");
                    bool red = painted || (name.Length > 0 && code.Contains($"PaintDanger({name});"));
                    bool enterInBox = EnterInTheBox.Contains(label);
                    if (!isDefault && !red && !enterInBox) wrong.Add($"{label} {content} has the accent but Enter does not press it");
                    if (isDefault && painted) wrong.Add($"{label} {content} is red and also the Enter button");
                    if (style == "{StaticResource OutlineButton}" && !red) wrong.Add($"{label} {content} is an outline in the accent, where a main button is filled");
                }
            }
            Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
        }

        // The file conflict prompt backs out on Esc like every other dialog.
        [Fact]
        public void FileConflictPromptCancelsOnEscape()
        {
            string code = Read("Controls", "FileOpDialog.xaml.cs");
            Assert.Matches(@"PreviewKeyDown \+= \(_, e\) =>\s*\{\s*if \(e.Key != Key.Escape\) return;", code);
        }

        // The app's own dialogs sit 8 px from the window's sides and bottom, as KillerPDF's do. The two pickers keep
        // the kit picker's layout, and the confirm dialog takes the kit's ConfirmBodyMargin.
        [Fact]
        public void AppDialogsSitEightFromTheSides()
        {
            var wrong = new System.Collections.Generic.List<string>();
            foreach (string path in Directory.GetFiles(Path.Combine(Root(), "Controls"), "*Dialog.xaml"))
            {
                string file = Path.GetFileName(path);
                if (file is "FileDialog.xaml" or "FolderPickerDialog.xaml") continue;
                foreach (XElement row in XDocument.Load(path).Descendants().Where(e => e.Attribute("Grid.Row") != null))
                {
                    // Rows inside a box within the window's own border (a settings page in its pane) are the page's
                    // layout, not the dialog's sides and body.
                    if (row.Ancestors().Count(a => a.Name.LocalName == "PickerBorder") > 1) continue;
                    string[] m = ((string?)row.Attribute("Margin") ?? "").Split(',');
                    if (m.Length == 4 && m[0] == m[2] && double.TryParse(m[0], out double side) && side > 8)
                        wrong.Add($"{file}: a row sits {side} px from the sides");
                    // The body sits 8 px under the title bar and 8 px above the buttons.
                    bool body = m.Length == 4 && (string?)row.Attribute("Grid.Row") == "1" && m[0] == m[2];
                    if (body && ((double.TryParse(m[1], out double top) && top > 8) || (double.TryParse(m[3], out double bottom) && bottom > 8)))
                        wrong.Add($"{file}: the body sits {m[1]} px under the title bar and {m[3]} px above the buttons");
                }
            }
            Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
        }

        // The folder picker backs out on Esc, and Enter in its path box goes to the typed path instead of pressing
        // Select, the default button, because the box handles Enter.
        [Fact]
        public void FolderPickerEscCancelsAndPathBoxKeepsEnter()
        {
            string code = Read("Controls", "FolderPickerDialog.xaml.cs");
            Assert.Contains("PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };", code);
            Match box = Regex.Match(code, @"private void PathBox_KeyDown\(.*?\n        \}", RegexOptions.Singleline);
            Assert.True(box.Success, "PathBox_KeyDown was not found.");
            Assert.EndsWith("e.Handled = true;", box.Value.TrimEnd().TrimEnd('}').TrimEnd());
            Assert.DoesNotContain("return;", box.Value.Substring(box.Value.IndexOf("NavigateTo", StringComparison.Ordinal)));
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
