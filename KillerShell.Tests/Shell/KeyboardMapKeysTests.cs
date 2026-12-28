using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The F1 card's picture of a keyboard, used without a mouse.</summary>
public sealed class KeyboardMapKeysTests
{
    [Fact]
    public Task ALitKeyTakesTheFocusAndSaysWhatItDoes() => RuntimeComponentProcess.Run(nameof(KeyboardMapKeysScenario), 120000);
}

/// <summary>Tab moving through the real window's board, which needs a window.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class KeyboardMapTabTests
{
    [Fact]
    public Task TabStopsOnTheLitKeysOfTheLayerThatWasPicked() => RuntimeComponentProcess.Run(nameof(KeyboardMapTabScenario), 120000);
}

internal sealed class KeyboardMap(MainWindow window)
{
    internal ModifierKeys Held;

    internal void Open()
    {
        window.KbModifiers = () => Held;
        ((UIElement)window.FindName("ShortcutsOverlay")).Visibility = Visibility.Visible;
        Call("ApplyShortcutView", true, false);
    }

    internal void Call(string name, params object[] values)
        => typeof(MainWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, values);

    internal void Hold(ModifierKeys keys)
    {
        Held = keys;
        Call("KbSyncLayerFromModifiers");
    }

    internal string Line => ((TextBlock)GpuAttributionScenario.Field(window, "_kbDetail")).Text.Trim();
    internal string Layer => GpuAttributionScenario.Field(window, "_kbLayer").ToString()!;
    internal ICollection<string> Lit => ((IDictionary)GpuAttributionScenario.Field(window, "_kbLit")).Keys.Cast<string>().ToList();

    internal Dictionary<string, Border> Caps
    {
        get
        {
            var caps = new Dictionary<string, Border>();
            foreach (DictionaryEntry entry in (IDictionary)GpuAttributionScenario.Field(window, "_kbKeys"))
                caps[(string)entry.Key] = (Border)entry.Value!.GetType().GetField("Item1")!.GetValue(entry.Value)!;
            return caps;
        }
    }

    internal Button LayerButton(string caption)
        => ((IDictionary)GpuAttributionScenario.Field(window, "_kbLayerBtns")).Values.Cast<Button>().Single(button => Equals(button.Content, caption));

    /// <summary>Every lit key can take the focus and has a name, and no other can or has.</summary>
    internal void Check()
    {
        var lit = Lit;
        Assert.NotEmpty(lit);
        foreach (var cap in Caps)
        {
            string name = UIElementAutomationPeer.CreatePeerForElement(cap.Value)?.GetName() ?? "";
            Assert.True(lit.Contains(cap.Key) == cap.Value.Focusable, Layer + ": " + cap.Key);
            Assert.True(lit.Contains(cap.Key) == name.Length > 0, Layer + ": " + cap.Key + " is called \"" + name + "\"");
        }
    }
}

public static class KeyboardMapKeysScenario
{
    public static void Run()
    {
        using var rail = new RailWindow([]) { Last = true };
        var map = new KeyboardMap(rail.Window);
        map.Open();
        rail.Settle(200);
        map.Check();
        Assert.Equal("F1", Name("F1").Substring(0, 2));   // the shortcut first, then what it does
        Assert.True(Name("F1").Length > 5, Name("F1"));

        Focus("F1", true);
        string line = map.Line;
        Assert.EndsWith(Name("F1").Substring(Name("F1").IndexOf(' ')).Trim(), line);
        Focus("F1", false);
        Assert.Equal("", map.Line);

        // The mouse passing over another key gives the line back to the key that has the focus.
        Focus("F1", true);
        Mouse("F5", true);
        Assert.NotEqual(line, map.Line);
        Mouse("F5", false);
        Assert.Equal(line, map.Line);

        // Shift goes down for Shift+Tab. The board stays, so there is a key to go back to.
        map.Hold(ModifierKeys.Shift);
        Assert.Equal("Base", map.Layer);
        map.Hold(ModifierKeys.None);

        // Another layer: the key keeps the focus and the line says what it does there, or nothing.
        map.Hold(ModifierKeys.Control);
        Assert.Equal("Ctrl", map.Layer);
        Assert.NotEqual(line, map.Line);
        Assert.True(map.Caps["F1"].Focusable);
        map.Hold(ModifierKeys.None);
        Assert.Equal(line, map.Line);
        map.Hold(ModifierKeys.Control);
        Focus("F1", false);
        map.Check();
        map.Hold(ModifierKeys.None);
        Assert.Equal("Base", map.Layer);

        // Without the focus on the board, Shift shows its layer as before.
        map.Hold(ModifierKeys.Shift);
        Assert.Equal("Shift", map.Layer);
        map.Hold(ModifierKeys.None);

        // A layer that was picked stays while other keys are pressed.
        foreach (string layer in new[] { "CTRL", "CTRL+SHIFT", "ALT", "BASE", "CTRL" })
        {
            map.LayerButton(layer).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            map.Hold(ModifierKeys.None);
            Assert.Equal(layer.Replace("+", ""), map.Layer, ignoreCase: true);
            map.Check();
        }

        string Name(string key) => UIElementAutomationPeer.CreatePeerForElement(map.Caps[key])?.GetName() ?? "";
        void Focus(string key, bool got) => map.Caps[key].RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, null, map.Caps[key])
        { RoutedEvent = got ? Keyboard.GotKeyboardFocusEvent : Keyboard.LostKeyboardFocusEvent });
        void Mouse(string key, bool over) => map.Caps[key].RaiseEvent(new MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0)
        { RoutedEvent = over ? UIElement.MouseEnterEvent : UIElement.MouseLeaveEvent });
    }
}

public static class KeyboardMapTabScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var map = new KeyboardMap(fixture.Window);
        map.Open();
        map.LayerButton("CTRL").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        fixture.Window.UpdateLayout();
        var last = map.LayerButton("CTRL+ALT+SHIFT");
        ShellWindowFixture.PumpUntil(() => last.IsVisible && last.Focus() && last.IsKeyboardFocused);

        var stops = new List<string>();
        for (int i = 0; i < map.Lit.Count; i++)
        {
            ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            var cap = map.Caps.Single(one => one.Value.IsKeyboardFocused);
            Assert.Contains(cap.Key, map.Lit);
            Assert.NotEqual("", map.Line);
            stops.Add(cap.Key);
        }
        Assert.Equal(map.Lit.Count, stops.Distinct().Count());
    }
}
