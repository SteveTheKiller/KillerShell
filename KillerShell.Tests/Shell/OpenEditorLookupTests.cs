using System.Collections.Generic;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Shell;

// Opening a file that is already in an editor tab goes to that tab, whichever pane it sits in.
// A second tab over the same file is how one save silently overwrites the other.
public sealed class OpenEditorLookupTests
{
    private sealed class Tab(string? path)
    {
        public string? Path { get; } = path;
    }

    private sealed class Pane(List<Tab> tabs)
    {
        public List<Tab> Tabs { get; } = tabs;
    }

    private static readonly Pane Left = new([new Tab(@"C:\a.txt"), new Tab(null)]);
    private static readonly Pane Right = new([new Tab(@"C:\Notes\todo.md")]);

    [Fact]
    public void AFileInAnotherPaneIsFound()
    {
        var hit = OpenEditorLookup.Find(new[] { Left, Right }, p => p.Tabs, t => t.Path, @"c:\notes\TODO.md");
        Assert.NotNull(hit);
        Assert.Same(Right, hit!.Value.Pane);
        Assert.Same(Right.Tabs[0], hit.Value.Tab);
    }

    [Fact]
    public void AFileNotOpenAnywhereIsNotFound()
        => Assert.Null(OpenEditorLookup.Find(new[] { Left, Right }, p => p.Tabs, t => t.Path, @"C:\b.txt"));
}
