using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Tests.Safety;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Every text box's right-click card: Cut, Copy and Paste over Undo, Redo and Select all.</summary>
[Collection(NativeAccessibilityCollection.Name)]
public sealed class TextBoxCardWindowTests
{
    [Fact]
    [Trait("Category", "Window")]
    public Task EveryTextBoxOpensTheSixTileCard() => RuntimeComponentProcess.Run(nameof(TextBoxCardScenario), 90000);

    /// <summary>The taskbar and the desktop are a process of their own, and the menu there has a search box.</summary>
    [Theory]
    [InlineData("App.xaml.cs")]
    [InlineData("Desktop/Bars.cs")]
    public void BothProcessesGiveTheirTextBoxesTheCard(string file)
        => Assert.Contains(File.ReadLines(Path.Combine(Root(), file)), line => line.TrimStart().StartsWith("Controls.TextInputMenu.Register();"));

    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}

public static class TextBoxCardScenario
{
    private static readonly string[] Names = ["Cut", "Copy", "Paste", "Undo", "Redo", "Select all"];

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.Dark);
        TextInputMenu.Register();
        Clipboard.Clear();

        var page = new AboutPage();   // its facts are read-only boxes, and the PC's name is one to type in
        var plain = new TextBox { Text = "one two", Width = 200 };
        var password = new PasswordBox { Password = "secret", Width = 200 };
        var all = new StackPanel();
        all.Children.Add(plain);
        all.Children.Add(password);
        all.Children.Add(page);
        var window = new Window { Content = all, Width = 700, Height = 600, ShowInTaskbar = false };
        window.SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
        window.Show();
        window.Activate();
        BarTrayScenario.Pump(500);
        try
        {
            // Nothing selected and nothing typed yet.
            WithCard(plain, card =>
            {
                BarTrayScenario.Save(BarTrayScenario.Root(card), "text-box-card");
                Assert.Equal(["Select all"], Lit(card));
                Press(card, "Select all");
            });
            Assert.Equal("one two", plain.SelectedText);
            WithCard(plain, card =>
            {
                Assert.Equal(["Cut", "Copy", "Select all"], Lit(card));
                Press(card, "Cut");
            });
            Assert.Equal(("", "one two"), (plain.Text, Clipboard.GetText()));
            WithCard(plain, card =>
            {
                Assert.Contains("Undo", Lit(card));
                Assert.Contains("Paste", Lit(card));
                Press(card, "Undo");
            });
            Assert.Equal("one two", plain.Text);

            // A password never goes to the clipboard.
            password.SelectAll();
            WithCard(password, card => Assert.DoesNotContain(Lit(card), name => name is "Cut" or "Copy"));

            // A fact on a settings page can be copied and not changed.
            var fact = Inside<TextBox>(page).First(box => box.IsReadOnly);
            fact.Text = "A fact";
            fact.SelectAll();
            WithCard(fact, card => Assert.Equal(["Copy", "Select all"], Lit(card)));
        }
        finally { window.Close(); }
    }

    /// <summary>Opens the box's card with Shift+F10, as Windows does it.</summary>
    private static void WithCard(Control box, Action<ContextMenu> check)
    {
        const byte shift = 0x10, f10 = 0x79;
        box.Focus();
        BarTrayScenario.Pump(100);
        keybd_event(shift, 0, 0, UIntPtr.Zero);
        keybd_event(f10, 0, 0, UIntPtr.Zero);
        keybd_event(f10, 0, 2, UIntPtr.Zero);
        keybd_event(shift, 0, 2, UIntPtr.Zero);
        BarTrayScenario.Pump(500);
        var card = PresentationSource.CurrentSources.OfType<PresentationSource>().Select(s => s.RootVisual).OfType<DependencyObject>()
            .SelectMany(Inside<ContextMenu>).Single(menu => menu.IsOpen);
        try
        {
            Assert.Equal(Names, Inside<Button>(card).Select(AutomationProperties.GetName));
            check(card);
        }
        finally
        {
            card.IsOpen = false;
            BarTrayScenario.Pump(300);
        }
    }

    private static string[] Lit(ContextMenu card) => [.. Inside<Button>(card).Where(tile => tile.IsEnabled).Select(AutomationProperties.GetName)];

    private static void Press(ContextMenu card, string name)
    {
        Inside<Button>(card).Single(tile => AutomationProperties.GetName(tile) == name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        BarTrayScenario.Pump(200);
    }

    private static IEnumerable<T> Inside<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T found) yield return found;
            foreach (var deeper in Inside<T>(child)) yield return deeper;
        }
    }

    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
}
