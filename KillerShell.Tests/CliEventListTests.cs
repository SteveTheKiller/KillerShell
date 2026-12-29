using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Security.Principal;
using Xunit;

namespace KillerShell.Tests;

/// <summary>The command line's event list over made-up entries, some of them from programs that are gone.</summary>
public sealed class CliEventListTests
{
    [Theory]
    [InlineData(1, "Critical")]
    [InlineData(2, "Error")]
    [InlineData(3, "Warning")]
    [InlineData(4, "Information")]
    [InlineData(5, "Verbose")]
    [InlineData(0, "Information")]
    [InlineData(9, "9")]
    public void AnUninstalledProgramsEntryHasTheNameOfItsLevel(int level, string name)
    {
        string list = List(null, 10, new Entry(1, "Kept", "Error"), new Entry(2, "Gone", null, (byte)level), new Entry(3, "Kept too", "Error"));
        Assert.Contains("\"id\":2,\"level\":\"" + name + "\",\"provider\":\"Gone\"", list, StringComparison.Ordinal);
        Assert.Contains("\"provider\":\"Kept too\"", list, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEntryThatCannotBeReadAtAllDoesNotStopTheList()
    {
        string list = List(null, 10, new Entry(1, "Kept", "Error"), new Unreadable(), new Entry(3, "Kept too", "Error"));
        Assert.Contains("\"provider\":\"Kept\"", list, StringComparison.Ordinal);
        Assert.Contains("{\"id\":0,\"level\":\"\",\"provider\":\"\",\"timeUtc\":null,\"message\":\"\"}", list, StringComparison.Ordinal);
        Assert.Contains("\"provider\":\"Kept too\"", list, StringComparison.Ordinal);
    }

    [Fact]
    public void AFilterLooksPastEntriesThatCannotBeRead()
    {
        string list = List("Wanted", 10, new Unreadable(), new Entry(2, "Gone", null), new Entry(3, "Wanted", "Error"));
        Assert.Contains("\"events\":[{\"id\":3,", list, StringComparison.Ordinal);
        Assert.DoesNotContain("Gone", list, StringComparison.Ordinal);
    }

    private static string List(string? filter, int limit, params EventRecord[] entries)
    {
        var left = new Queue<EventRecord>(entries);
        return KillerShell.Cli.Program.EventList("Application", () => left.Count > 0 ? left.Dequeue() : null, filter, limit);
    }

    // What Windows says of an entry whose program is gone.
    private static Exception Gone() => new EventLogNotFoundException("The system cannot find the file specified");

    /// <summary>An entry of a program that is there when <paramref name="levelName"/> is, and else of one that is gone.</summary>
    private class Entry(int id, string provider, string? levelName, byte level = 2) : EventRecord
    {
        public override int Id => id;
        public override string ProviderName => provider;
        public override byte? Level => level;
        public override string LevelDisplayName => levelName ?? throw Gone();
        public override DateTime? TimeCreated => new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        public override string FormatDescription() => levelName == null ? throw Gone() : "text";
        public override string FormatDescription(IEnumerable<object> values) => FormatDescription();
        public override byte? Version => null;
        public override int? Task => null;
        public override short? Opcode => null;
        public override long? Keywords => null;
        public override long? RecordId => null;
        public override Guid? ProviderId => null;
        public override string LogName => "Application";
        public override int? ProcessId => null;
        public override int? ThreadId => null;
        public override string MachineName => "";
        public override SecurityIdentifier UserId => null!;
        public override Guid? ActivityId => null;
        public override Guid? RelatedActivityId => null;
        public override int? Qualifiers => null;
        public override string OpcodeDisplayName => "";
        public override string TaskDisplayName => "";
        public override IEnumerable<string> KeywordsDisplayNames => [];
        public override EventBookmark Bookmark => null!;
        public override IList<EventProperty> Properties => [];
        public override string ToXml() => "";
    }

    private sealed class Unreadable() : Entry(0, "", null)
    {
        public override int Id => throw Gone();
        public override string ProviderName => throw Gone();
        public override byte? Level => throw Gone();
        public override DateTime? TimeCreated => throw Gone();
    }
}
