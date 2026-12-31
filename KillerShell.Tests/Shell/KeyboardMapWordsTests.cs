using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A key with a stroke says what it does, on every layer, in every kind of tab and in every language.</summary>
public sealed class KeyboardMapWordsTests
{
    [Fact]
    public Task NoKeyHasAStrokeWithoutWords() => RuntimeComponentProcess.Run(nameof(KeyboardMapWordsScenario), 300000);
}

public static class KeyboardMapWordsScenario
{
    public static void Run()
    {
        using var rail = new RailWindow([]) { Last = true };
        var map = new KeyboardMap(rail.Window);
        map.Open();
        rail.Settle(200);
        var type = typeof(MainWindow);
        var scope = type.GetField("_kbScope", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var show = type.GetMethod("SetKbLayer", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var layers = Enum.GetValues(show.GetParameters()[0].ParameterType);
        var bare = new SortedSet<string>(StringComparer.Ordinal);
        int seen = 0;
        foreach (Locale language in Enum.GetValues(typeof(Locale)))
        {
            LocaleManager.Apply(language);
            rail.Window.FlowDirection = LayoutDirection.Current;
            foreach (object tab in Enum.GetValues(scope.FieldType))
                foreach (object layer in layers)
                {
                    scope.SetValue(rail.Window, tab);
                    // The keys keep what they show, so each language starts from bare ones.
                    foreach (var cap in map.Caps.Values) cap.GetType().GetField("Shows", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(cap, "?");
                    show.Invoke(rail.Window, [layer]);
                    if (language + " " + tab + " " + layer is "EnUS Files Shift" or "De Files Ctrl" or "De Files Shift" or "RuRU Files CtrlShift")
                        RightToLeftWindowScenario.Capture(rail.Window, "words-" + language + "-" + layer);
                    var lit = (IDictionary)GpuAttributionScenario.Field(rail.Window, "_kbLit");
                    foreach (string id in lit.Keys)
                    {
                        var key = Assert.IsType<PaperKey>(map.Caps[id].Child);
                        var words = Texts(key).ToList();
                        Assert.True(words.Count == 2, tab + " " + layer + " " + id);   // what is printed on the key, and its stroke
                        seen++;
                        if (string.IsNullOrWhiteSpace(words[1].Text))
                            bare.Add(language + ": " + type.GetMethod("KbName", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(rail.Window, [lit[id], id])
                                + " (" + layer + " " + id + ")");
                    }
                }
        }
        Assert.True(seen > 5000, seen + " keys");
        Assert.True(bare.Count == 0, bare.Count + " strokes without words:\n" + string.Join("\n", bare));
    }

    private static IEnumerable<TextBlock> Texts(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is TextBlock text) yield return text;
            else foreach (var deeper in Texts(child)) yield return deeper;
        }
    }
}
