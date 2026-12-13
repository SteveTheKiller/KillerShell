using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using KillerShell.Shell;
using KillerShell.Tests.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>KillerSearch is a topmost popup, so a menu opened from the keyboard has to put it away.</summary>
[Trait("Category", "Window")]
public sealed class SearchMenuTests
{
    [Fact]
    public Task AMenuOpenedFromTheKeyboardPutsTheSearchAway() => RuntimeComponentProcess.Run(nameof(SearchMenuScenario), 120000);
}

public static class SearchMenuScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        Directory.CreateDirectory(Path.Combine(fixture.Root, "Work"));
        window.Activate();
        var popup = (Popup)window.FindName("TitleSearchPopup");
        var surface = (FrameworkElement)window.FindName("TitleSearchSurface");

        // The keyboard is in the search's first box, as it is for someone who has just opened it.
        TextBox Open()
        {
            ToolSearchBox.OpenFileSearch(window);
            ShellWindowFixture.PumpUntil(() => Keyboard.FocusedElement is TextBox box && surface.IsAncestorOf(box),
                diagnostic: () => "focus on " + Keyboard.FocusedElement);
            return (TextBox)Keyboard.FocusedElement;
        }

        // Once the menu is gone, the keys go to something on screen and not to the box that was put away.
        void KeyboardIsInTheWindow(string after) => ShellWindowFixture.PumpUntil(
            () => Keyboard.FocusedElement is UIElement { IsVisible: true } focus && !ReferenceEquals(focus, window) && window.IsAncestorOf(focus),
            diagnostic: () => after + ": focus on " + (Keyboard.FocusedElement?.ToString() ?? "nothing"));

        // Alt+Space, the window's own menu.
        Open();
        SendMessage(new WindowInteropHelper(window).Handle, 0x0112 /* WM_SYSCOMMAND */, (IntPtr)0xF100 /* SC_KEYMENU */, (IntPtr)' ');
        var card = OpenMenu();
        ShellWindowFixture.PumpUntil(() => !popup.IsOpen, diagnostic: () => "The search is still over the window's menu.");
        Assert.True(card.IsOpen, "Putting the search away closed the menu too.");
        Assert.Null(((Button)window.FindName("SearchPanelBtn")).Tag);
        card.IsOpen = false;
        KeyboardIsInTheWindow("window menu");

        // Alt+S, the sort list.
        var first = Open();
        Assert.True(PaneKeyboardScenario.Raise(first, Key.S, ModifierKeys.Alt).Handled);
        ShellWindowFixture.PumpUntil(() => window.Pane.SortChoice.IsDropDownOpen && !popup.IsOpen,
            diagnostic: () => "sort open=" + window.Pane.SortChoice.IsDropDownOpen + "; search open=" + popup.IsOpen);
        window.Pane.SortChoice.IsDropDownOpen = false;
        KeyboardIsInTheWindow("sort list");

        // The search's own menus belong to it: the one on its boxes, and the one that says where to look.
        var box = Open();
        InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box), Environment.TickCount, Key.Apps)
            { RoutedEvent = Keyboard.KeyUpEvent });
        Stays(OpenMenu(), "a search box's own menu");
        var scope = (Button)window.FindName("SearchScopeButton");
        scope.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Stays(scope.ContextMenu, "the scope menu");
        window.ToggleSearchPanel();
        ShellWindowFixture.PumpUntil(() => !popup.IsOpen);

        void Stays(ContextMenu menu, string name)
        {
            ShellWindowFixture.PumpUntil(() => menu.IsOpen && menu.IsLoaded);
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Assert.True(menu.IsOpen && popup.IsOpen, name + ": menu open=" + menu.IsOpen + "; search open=" + popup.IsOpen);
            menu.IsOpen = false;
            ShellWindowFixture.PumpUntil(() => !menu.IsOpen);
        }
    }

    private static ContextMenu OpenMenu()
    {
        ContextMenu? Found()
        {
            foreach (PresentationSource source in PresentationSource.CurrentSources)
                if (source.RootVisual is FrameworkElement root)
                    foreach (var menu in SearchFlyoutLayoutProbe.Descendants<ContextMenu>(root))
                        if (menu.IsOpen) return menu;
            return null;
        }
        ShellWindowFixture.PumpUntil(() => Found() != null);
        return Found()!;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wide, IntPtr lowHigh);
}
